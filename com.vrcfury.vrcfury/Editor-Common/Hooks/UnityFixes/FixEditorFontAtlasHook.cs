#if UNITY_6000_0_67
using UnityEngine;
using VF.Utils;

namespace VF.Hooks.UnityFixes {
    /**
     * Built-in editor fonts are persistent but marked HideAndDontSave. When an atlas fills up,
     * Unity tries to save the next texture as a sub-asset and asserts. Keep it in memory
     * using the same guard as Unity 6000.0.80.
     */
    internal static class FixEditorFontAtlasHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj Patch = HarmonyUtils.Patch(
                typeof(FixEditorFontAtlasHook),
                nameof(Prefix),
                "UnityEditor.TextCore.Text.TextEditorResourceManager",
                "AddTextureToAsset"
            );
        }

        [VFInit]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) Reflection.Patch.apply();
        }

        private static bool Prefix(Object __1) {
            return __1 == null || (__1.hideFlags & HideFlags.DontSave) == 0;
        }
    }
}
#endif
