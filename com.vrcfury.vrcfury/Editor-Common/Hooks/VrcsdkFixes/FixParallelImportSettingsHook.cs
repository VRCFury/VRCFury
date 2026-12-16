#if VRCSDK_HAS_PACKAGE_SETTINGS
using UnityEditor;
using VF.Utils;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * PerceptualPostProcessor reads the SDK settings for every texture. Import workers
     * can't resolve the SDK assembly through PackageInfo, so the SDK gets a null path.
     * Even with a valid path, DPIDMipmapper rejects batch mode, which all workers use.
     * Leave Unity's normal mipmaps intact in workers.
     *
     * https://feedback.vrchat.com/sdk-bug-reports/p/375-parallel-import-encounters-null-exception-following-migration-from-vrcsettin
     */
    internal static class FixParallelImportSettingsHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj Patch = HarmonyUtils.Patch(
                typeof(FixParallelImportSettingsHook),
                nameof(Prefix),
                typeof(PerceptualPostProcessor),
                "OnPostprocessTexture"
            );
        }

        [InitializeOnLoadMethod]
        private static void Init() {
            if (AssetDatabase.IsAssetImportWorkerProcess() && ReflectionHelper.IsReady<Reflection>()) {
                Reflection.Patch.apply();
            }
        }

        private static bool Prefix() => false;
    }
}
#endif
