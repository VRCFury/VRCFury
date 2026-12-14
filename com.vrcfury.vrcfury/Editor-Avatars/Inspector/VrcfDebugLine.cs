using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using VF.Hooks;
using VF.Menu;
using VF.Model;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Inspector {
    internal static class VrcfDebugLine {
        [ReflectionHelperOptional]
        private abstract class NdmfReflection : ReflectionHelper {
            public static readonly Type AvatarProcessor = ReflectionUtils.GetTypeFromAnyAssembly("nadena.dev.ndmf.AvatarProcessor");
        }
        private static readonly bool ndmfPresent = NdmfReflection.AvatarProcessor != null;

        private static IEnumerable<(char code, string label, bool active)> GetFlags(VFGameObject avatarObject, bool? isStillBroken) {
            bool wdBroken;
            if (isStillBroken.HasValue) {
                wdBroken = isStillBroken.Value;
            } else {
                ICollection<VRCFury> vrcfComponents;
                if (avatarObject == null) {
                    vrcfComponents = Resources.FindObjectsOfTypeAll<VRCFury>();
                } else {
                    vrcfComponents = avatarObject.GetComponentsInSelfAndChildren<VRCFury>();
                }

                wdBroken = vrcfComponents
                    .SelectMany(c => c.GetAllFeatures())
                    .OfType<FixWriteDefaults>()
                    .Any(fwd => fwd.mode == FixWriteDefaults.FixWriteDefaultsMode.Disabled);
            }

            yield return ('W', Tr("vrcfDebugLine.writeDefaultsStillInconsistent"), wdBroken);
            yield return ('D', Tr("vrcfDebugLine.d4rkavataroptimizerEnabled"), avatarObject != null && MaterialLocker.UsesD4rk(avatarObject, false));
            yield return ('E', Tr("vrcfDebugLine.dexprotectInstalled"), DexProtectUtils.IsDexProtectPresent());
            yield return ('H', Tr("vrcfDebugLine.oscHapticsDisabled"), !HapticsToggleMenuItem.Get());
            yield return ('N', Tr("vrcfDebugLine.ndmfInstalled"), ndmfPresent);
            yield return ('P', Tr("vrcfDebugLine.vrcfuryDisabledInPlay"), !PlayModeMenuItem.Get());
            yield return ('U', Tr("vrcfDebugLine.vrcfuryDisabledOnUpload"), !UseInUploadMenuItem.Get());
            yield return ('C', Tr("vrcfDebugLine.constrainedProportionsDisabled"), !ConstrainedProportionsMenuItem.Get());
            yield return ('A', Tr("vrcfDebugLine.automaticConstraintUpgradeDisabled"), !AutoUpgradeConstraintsMenuItem.Get());

            var bloodbornePresent = !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath("0ad731f6b84696142a169af045691c7b"))
                || !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath("ba7e30ad00ad0c247a3f4e816f1f7d53"))
                || !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath("cc05f54cef1ff194fb23f8c1d552c492"))
                || !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath("0679cc74827adad45ace27875d62ef6e"))
                || Directory.Exists("Packages/" + VRCFuryEditorUtils.Rev("enrobdoolb.nisaeca.moc"));
            yield return ('B', Tr("vrcfDebugLine.bloodborneInstalled"), bloodbornePresent);
            yield return ('V', Tr("vrcfDebugLine.vpmManifestMissing"), !File.Exists("Packages/vpm-manifest.json"));
        }

        public static (string report, IList<string> debugParts) GetBuildInfo(VFGameObject avatarObject, bool isStillBroken) {
            var flags = GetFlags(avatarObject, isStillBroken).ToArray();
            var buildMode = Tr("vrcfDebugLine.editorBuild");
            if (Application.isPlaying) buildMode = Tr("vrcfDebugLine.playMode");
            else if (IsActuallyUploadingHook.IsPublishing()) buildMode = Tr("vrcfDebugLine.upload");
            else if (IsActuallyUploadingHook.Get()) buildMode = Tr("vrcfDebugLine.vrchatSdkBuild");

            var report = Tr(
                "vrcfDebugLine.vrcfuryUnityVrchatSdk",
                VRCFPackageUtils.Version,
                Application.unityVersion,
                VRCFPackageUtils.GetVersionFromId("com.vrchat.base"),
                VRCFPackageUtils.GetVersionFromId("com.vrchat.avatars"),
                EditorUserBuildSettings.activeBuildTarget,
                buildMode,
                flags.Select(flag => $"{flag.label}: {(flag.active ? Tr("common.yes") : Tr("common.no"))}").Join('\n')
            );
            return (report, GetParts(flags));
        }

        private static IList<string> GetParts(IEnumerable<(char code, string label, bool active)> flags) {
            var parts = new List<string>();

            parts.Add(new string(flags.Where(flag => flag.active).Select(flag => flag.code).ToArray()));

            parts.Add(Application.unityVersion);

            var vrcsdkAvatar = VRCFPackageUtils.GetVersionFromId("com.vrchat.avatars");
            var vrcsdkBase = VRCFPackageUtils.GetVersionFromId("com.vrchat.base");
            
            parts.Add(vrcsdkAvatar);
            if (vrcsdkBase != vrcsdkAvatar) parts.Add(Tr("vrcfDebugLine.x", vrcsdkBase));

            parts.Add(VRCFPackageUtils.Version);

            return parts.Where(p => !string.IsNullOrEmpty(p)).ToArray();
        }

        public static string GetOutputString([CanBeNull] VFGameObject avatarObject = null) {
            return GetParts(GetFlags(avatarObject, null)).Join(" ");
        }
    }
}
