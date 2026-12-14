using static VF.Localization.VFLocale;
using System.Linq;
using UnityEngine;
using VF.Feature;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    [VFService]
    internal class SpsOptionsService {
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly MenuChangesService menuChanges;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly UniqueParamService uniqueParams;
        [VFAutowired] private readonly MenuService menuService;
        [VFAutowired] private readonly DbtLayerService trees;
        private VFAParam legacyParameter;
        private VFAParam autoParameter;
        private VFClip legacyOnClip;

        public VFAParam GetAutoParameter() {
            var options = GetOptions();
            if (!options.autoModeAvailable) return null;
            if (autoParameter != null) return autoParameter;
            autoParameter = controllers.GetFx().GetOrCreateBool(
                uniqueParams.GetAvatarWideName("SpsAutoMode"),
                def: options.autoModeDefaultOn
            );
            autoParameter.MakeExpressionBool(synced: false, saved: options.autoModeSaved);
            var path = $"{GetMenuPath()}/<b>Auto<\\/b>";
            menuService.GetMenu().NewMenuToggle(path, autoParameter);
            return autoParameter;
        }

        public VFAParam GetLegacyParameter() {
            var options = GetOptions();
            if (!options.NeedsLegacyMode) return null;
            if (legacyParameter != null) return legacyParameter;
            legacyParameter = controllers.GetFx().GetOrCreateBool(
                uniqueParams.GetAvatarWideName("SpsLegacy"),
                def: options.legacyModeEnabledOnAvatarLoad
            );
            legacyParameter.MakeExpressionBool(saved: options.legacyModeSaved);
            legacyOnClip = VFClip.Create("Turn on SPS Legacy compatibility");
            if (BuildTargetUtils.IsDesktop())
                trees.Create("SPS Legacy").Add(BlendtreeMath.GreaterThan(legacyParameter, 0).create(legacyOnClip, null));
            return legacyParameter;
        }

        public void RegisterLegacyObject(VFGameObject obj) {
            BuildScope.Run(Tr("spsOptionsService.legacyContactOn", obj.GetDebugPath()), () => {
                var gate = GameObjects.Create("Legacy Mode", obj.parent);
                obj.SetParent(gate, false);
                gate.active = false;
                GetLegacyParameter();
                legacyOnClip?.SetEnabled(gate, true);
            });
        }

        [FeatureBuilderAction(FeatureOrder.MoveSpsMenus)]
        public void MoveMenus() {
            var mainPath = GetMenuPath();
            // Add this after socket entries, including when only a plug's DPS tip needs it.
            if (legacyParameter != null) {
                var menu = menuService.GetMenu();
                // Menus sort by service ID, whose order is independent of build phase order.
                menu.GetSubmenu(mainPath);
                menu.OverrideSortPosition(
                    int.MaxValue,
                    () => menu.NewMenuToggle($"{mainPath}/<b>Legacy Mode<\\/b>", legacyParameter)
                );
            }

            var builder = GetOptionsBuilder();
            BuildScope.Run(
                builder != null ? globals.DescribeFeature(builder) : Tr("spsOptionsService.defaultSpsMenuSettings"),
                () => QueueMenuChanges(mainPath)
            );
        }

        private void QueueMenuChanges(string mainPath) {
            BuildScope.Run(Tr("spsOptionsService.collectingLegacySpsMenus"), () => {
                menuChanges.AddExtraAction(new MoveMenuItem { fromPath = "Holes", toPath = mainPath });
                menuChanges.AddExtraAction(new MoveMenuItem { fromPath = "Sockets", toPath = mainPath });
            });
            if (mainPath != "SPS") {
                BuildScope.Run(
                    Tr("spsOptionsService.usingTheConfiguredSps"),
                    () => menuChanges.AddExtraAction(new MoveMenuItem { fromPath = "SPS", toPath = mainPath })
                );
            }

            BuildScope.Run(Tr("spsOptionsService.settingTheSpsMenu"), () => {
                var icon = GetOptions().menuIcon?.Get()
                           ?? VRCFuryEditorUtils.GetResource<Texture2D>("sps_icon.png");
                menuChanges.AddExtraAction(new SetIcon { path = mainPath, icon = icon });
            });
        }

        private SpsOptionsBuilder GetOptionsBuilder() => globals.allBuildersInRun.OfType<SpsOptionsBuilder>().FirstOrDefault();

        public SpsOptions GetOptions() {
            return GetOptionsBuilder()?.model ?? new SpsOptions();
        }

        public string GetMenuPath() {
            var path = GetOptions().menuPath;
            if (string.IsNullOrWhiteSpace(path)) {
                path = "SPS";
            }
            return path;
        }

    }
}
