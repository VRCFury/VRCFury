using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Menu;
using VF.Utils;

namespace VF.Hooks.UnityFixes {
    internal static class UnpackWarningHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj UnpackPrefabPatch = HarmonyUtils.Patch(
                typeof(UnpackWarningHook),
                nameof(Prefix),
#if UNITY_6000_3_OR_NEWER
                "UnityEditor.PrefabUtility",
#else
                "UnityEditor.SceneHierarchy",
#endif
                "UnpackPrefab"
            );
            public static readonly HarmonyUtils.PatchObj UnpackPrefabCompletelyPatch = HarmonyUtils.Patch(
                typeof(UnpackWarningHook),
                nameof(Prefix),
#if UNITY_6000_3_OR_NEWER
                "UnityEditor.PrefabUtility",
#else
                "UnityEditor.SceneHierarchy",
#endif
                "UnpackPrefabCompletely"
            );
        }

        [VFInit]
        private static void Init() {
            if (!ReflectionHelper.IsReady<Reflection>()) return;
            Reflection.UnpackPrefabPatch.apply();
            Reflection.UnpackPrefabCompletelyPatch.apply();
        } 

        private static bool Prefix() {
            if (!UnpackWarningMenuItem.Get()) return true;
            if (!EditorUtility.DisplayDialog(
                    Tr("unpackWarningHook.vrcfurySaysDonT"),
                    Tr("unpackWarningHook.unpackingPrefabsIsAn"), 
                    Tr("unpackWarningHook.iDonTCare"),
                    Tr("common.cancel")
            )) {
                return false;
            }
            return true;
        }
    }
}
