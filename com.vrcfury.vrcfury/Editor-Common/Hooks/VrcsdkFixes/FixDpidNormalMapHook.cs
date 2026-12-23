#if VRCSDK_HAS_DPID
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEditor;
using VF.Utils;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * Unity imports normals as linear even when the serialized sRGB flag is set.
     * For PSDs the SDK samples that linear texture in place, then encodes the
     * generated mips as sRGB, turning a neutral 0.5 into roughly 0.74.
     *
     * https://feedback.vrchat.com/sdk-bug-reports/p/kaiser-dpid-filtering-causes-texture-corruption-on-normal-map-saved-as-psd
     */
    internal static class FixDpidNormalMapHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj Processor = HarmonyUtils.Patch(
                ("PerceptualPostProcessor", "OnPostprocessTexture"),
                (typeof(FixDpidNormalMapHook), nameof(UseLinearNormals)),
                HarmonyUtils.PatchMode.Transpiler
            );
            public static readonly MethodInfo SRgb = AccessTools.PropertyGetter(
                typeof(TextureImporter),
                nameof(TextureImporter.sRGBTexture)
            );
            public static readonly MethodInfo UseSRgb = typeof(FixDpidNormalMapHook)
                .VFStaticMethod(nameof(FixDpidNormalMapHook.UseSRgb));
        }

        // DPID runs both in the editor and in parallel import workers.
        [InitializeOnLoadMethod]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) Reflection.Processor.apply();
        }

        private static bool UseSRgb(TextureImporter importer) =>
            importer.textureType != TextureImporterType.NormalMap && importer.sRGBTexture;

        private static IEnumerable<CodeInstruction> UseLinearNormals(IEnumerable<CodeInstruction> instructions) =>
            instructions.MethodReplacer(Reflection.SRgb, Reflection.UseSRgb);
    }
}
#endif
