using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System;
using System.Linq;
using UnityEditor;
using VF.Component;
using VF.Injector;
using VF.Menu;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Dynamics.Contact.Components;

namespace VF.Builder.Haptics {
    [VFService]
    internal class SpsUpgrader {
        [VFAutowired] private readonly AvatarCleaner cleaner;
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly TpsDepthAnimationImporter tpsAnimations;

        [VFInit]
        private static void InitHierarchyMenu() {
            MenuUtils.AddAvatarHierarchyCommand(
                "spsUpgrader.upgradeDpsToSps",
                obj => VRCFuryBuildContext.Run(() => Run(obj))
            );
        }

        [MenuItem(MenuItems.upgradeLegacyHaptics, priority = MenuItems.upgradeLegacyHapticsPriority)]
        private static void MenuRun() {
            VRCFuryBuildContext.Run(() => Run(MenuUtils.GetSelectedAvatar()));
        }

        [MenuItem(MenuItems.upgradeLegacyHaptics, true)]
        private static bool MenuCheck() {
            if (Selection.activeGameObject == null) return false;
            return true;
        }

        private static void Run(VFGameObject avatarObject) {
            if (avatarObject == null) return;
            var dialogTitle = Tr("spsUpgrader.dialogTitle");

            var upgrader = VRCFuryInjectorBuilder.CreateForManualEditing(avatarObject).GetService<SpsUpgrader>();
            var messages = upgrader.Apply(avatarObject, true);
            if (string.IsNullOrWhiteSpace(messages)) {
                DialogUtils.DisplayDialog(
                    dialogTitle,
                    Tr("spsUpgrader.vrcfuryFailedToFind"),
                    Tr("common.ok")
                );
                return;
            }
        
            var doIt = DialogUtils.DisplayDialog(
                dialogTitle,
                Tr("spsUpgrader.continue", messages),
                Tr("spsUpgrader.yesDoIt"),
                Tr("common.cancel")
            );
            if (!doIt) return;

            upgrader.Apply(avatarObject, false);
            DialogUtils.DisplayDialog(
                dialogTitle,
                Tr("spsUpgrader.upgradeComplete"),
                Tr("common.ok")
            );

            var sv = EditorWindowFinder.GetWindows<SceneView>().FirstOrDefault();
            if (sv != null) sv.drawGizmos = true;
        }

        public string Apply(VFGameObject avatarObject, bool dryRun) => Apply(avatarObject, dryRun, true, true);
        public string ApplyPlugs(VFGameObject avatarObject, bool dryRun) => Apply(avatarObject, dryRun, true, false);
        public string ApplySockets(VFGameObject avatarObject, bool dryRun) => Apply(avatarObject, dryRun, false, true);

        private string Apply(VFGameObject avatarObject, bool dryRun, bool upgradePlugs, bool upgradeSockets) {
            SpsPlugUpgrader plugs = null;
            SpsSocketUpgrader sockets = null;
            var context = new SpsUpgradeContext(avatarObject, dryRun,
                obj => (plugs?.ShouldRemoveObj(obj) ?? false) || (sockets?.ShouldRemoveObj(obj) ?? false));
            if (upgradePlugs) plugs = new SpsPlugUpgrader(context);
            if (upgradeSockets) sockets = new SpsSocketUpgrader(context);

            // Restore old baked/attachment setups before scanning their remaining renderers and lights.
            sockets?.RestoreAttachments();
            plugs?.RestoreBakedComponents();
            sockets?.RestoreBakedComponents();
            plugs?.Discover();
            sockets?.Discover();

            // Markers are fallback recovery: complete renderer/light setups take precedence.
            plugs?.RestoreMarkers();
            sockets?.RestoreMarkers();

            // Both sides finish reading legacy inputs before any source is removed.
            plugs?.Migrate(shouldSaveMasks: globals.useOriginalAssets);
            sockets?.Migrate();

            var recovered = tpsAnimations.Import(avatarObject,
                plugs?.Owners.Where(context.WillSurvive) ?? Array.Empty<VFGameObject>(),
                sockets?.Owners.Where(context.WillSurvive) ?? Array.Empty<VFGameObject>(),
                dryRun);

            bool ShouldRemoveContact(UnityEngine.Component contact, List<string> tags) {
                if (tags.Any(t => t.StartsWith("TPSVF_"))) return true;
                if (!contact.owner().name.StartsWith("OGB_")) return false;
                if (plugs != null && sockets != null) return true;
                var owner = contact.owner().GetSelfAndAllParents()
                    .FirstOrDefault(obj => obj.GetComponent<VRCFuryHapticPlug>() || obj.GetComponent<VRCFuryHapticSocket>()
                        || (plugs?.Owns(obj) ?? false) || (sockets?.Owns(obj) ?? false));
                // Preserve unscoped contacts when their plug/socket ownership is unknown.
                if (owner == null) return false;
                return (plugs?.Owns(owner) ?? false) || (sockets?.Owns(owner) ?? false);
            }

            // Capture report text before cleanup destroys any of the referenced objects.
            var parts = new List<string>();
            var plugAdditions = plugs?.DescribeAdditions();
            var socketAdditions = sockets?.DescribeAdditions();
            if (plugAdditions != null) parts.Add(plugAdditions);
            if (socketAdditions != null) parts.Add(socketAdditions);
            var existing = new HashSet<VFGameObject>();
            if (sockets != null) existing.UnionWith(sockets.Existing);
            if (plugs != null) existing.UnionWith(plugs.Existing);
            var existingPaths = existing.Where(context.WillSurvive).Select(context.GetPath).ToArray();

            var parameterFilters = new[] { plugs?.ParameterFilter, sockets?.GetParameterFilter(includeUnscoped: plugs != null) }
                .Where(filter => filter != null).ToArray();
            var layerFilters = new[] { sockets?.LayerFilter, recovered.layers.Count == 0 ? null : (Func<string, bool>)recovered.layers.Contains }
                .Where(filter => filter != null).ToArray();
            var deletions = cleaner.Cleanup(
                avatarObject,
                perform: !dryRun,
                ShouldRemoveObj: obj => (plugs?.ShouldRemoveObj(obj) ?? false) || (sockets?.ShouldRemoveObj(obj) ?? false),
                ShouldRemoveLayer: layerFilters.Length == 0 ? null : (Func<string, bool>)(layer => layerFilters.Any(filter => filter(layer))),
                ShouldRemoveParam: parameterFilters.Length == 0 && recovered.parameters.Count == 0 ? null
                    : (Func<string, bool>)(param => recovered.parameters.Contains(param) || parameterFilters.Any(filter => filter(param))),
                ShouldRemoveComponent: component => {
                    if (recovered.contacts.Contains(component) || (plugs?.ShouldRemoveComponent(component) ?? false)
                        || (sockets?.ShouldRemoveComponent(component) ?? false)) return true;
                    if (component is VRCContactSender sender) return ShouldRemoveContact(sender, sender.collisionTags);
                    if (component is VRCContactReceiver receiver) return ShouldRemoveContact(receiver, receiver.collisionTags);
                    return false;
                }
            );

            if (!dryRun && globals.useOriginalAssets) {
                foreach (var plug in avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticPlug>()) plug.Dirty();
                foreach (var socket in avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>()) socket.Dirty();
            }

            if (deletions.Count > 0) parts.Add(Tr("spsUpgrader.theseObjectsWillBe", deletions.Join('\n')));
            if (recovered.descriptions.Count > 0) parts.Add(Tr(
                "spsUpgrader.tpsDepthAnimationsWill",
                recovered.descriptions.Join('\n')
            ));
            if (existingPaths.Length > 0)
                parts.Add(Tr("spsUpgrader.spsAlreadyExistsOn", existingPaths.Join('\n')));
            return parts.Join("\n\n");
        }
    }
}
