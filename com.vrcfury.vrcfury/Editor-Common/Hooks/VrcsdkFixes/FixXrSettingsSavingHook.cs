#if VRCSDK_HAS_FIXED_XR_SETTINGS_VISIBILITY
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using VF.Utils;
using VRC.SDKBase.Editor;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * SDK 3.10.5 moved Unity's generated XR settings into its own protected package.
     * Allow Unity to save them so they don't stay dirty and warn on every SaveAssets.
     * https://feedback.vrchat.com/sdk-bug-reports/p/vrcsdk-causes-repeated-xrgeneralsettingsasset-save-failure
     */
    internal static class FixXrSettingsSavingHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly MethodInfo Contains = typeof(string).GetMethod(
                nameof(string.Contains),
                new[] { typeof(string) }
            );
            public static readonly MethodInfo IsExempt = typeof(FixXrSettingsSavingHook).VFStaticMethod(nameof(IsExemptPath));
            public static readonly HarmonyUtils.PatchObj Patch = HarmonyUtils.Patch(
                typeof(FixXrSettingsSavingHook),
                nameof(Transpiler),
                typeof(ProtectVPMPackages),
                nameof(ProtectVPMPackages.OnWillSaveAssets),
                HarmonyUtils.PatchMode.Transpiler
            );
        }

        [VFInit]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) Reflection.Patch.apply();
        }

        private static bool IsExemptPath(string path, string substring) {
            return path.Replace('\\', '/').StartsWith("Packages/com.vrchat.base/Editor/XR/", System.StringComparison.Ordinal)
                || path.Contains(substring);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
            // Extend the SDK's path.Contains("UdonProgramSources") exemption.
            var udonCheck = false;
            foreach (var instruction in instructions) {
                if (udonCheck && instruction.Calls(Reflection.Contains)) {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = Reflection.IsExempt;
                }
                udonCheck = instruction.opcode == OpCodes.Ldstr && (string)instruction.operand == "UdonProgramSources";
                yield return instruction;
            }
        }
    }
}
#endif
