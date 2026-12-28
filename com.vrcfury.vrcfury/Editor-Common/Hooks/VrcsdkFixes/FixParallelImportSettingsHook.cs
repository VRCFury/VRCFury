#if VRCSDK_HAS_PACKAGE_SETTINGS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VF.Utils;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * Run the SDK's Kaiser override in parallel texture imports. Workers can't resolve
     * the SDK settings path via PackageInfo, and DPID rejects batch mode even when
     * Unity has given the worker a graphics device.
     *
     * https://feedback.vrchat.com/sdk-bug-reports/p/375-parallel-import-encounters-null-exception-following-migration-from-vrcsettin
     */
    internal static class FixParallelImportSettingsHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj Settings = HarmonyUtils.Patch(
                ("VRCSdkControlPanel", "ShowSettings"),
                (typeof(FixParallelImportSettingsHook), nameof(SaveBeforeReimport)),
                HarmonyUtils.PatchMode.Transpiler
            );
            public static readonly HarmonyUtils.PatchObj Processor = HarmonyUtils.Patch(
                ("PerceptualPostProcessor", "OnPostprocessTexture"),
                (typeof(FixParallelImportSettingsHook), nameof(UseWorkerSettings)),
                HarmonyUtils.PatchMode.Transpiler
            );
            private static readonly Type Mipmapper = ReflectionUtils.GetTypeFromAnyAssembly("DPIDMipmapper");
            public static readonly ConstructorInfo MipmapperConstructor = Mipmapper?.VFConstructor();
            public static readonly MethodInfo Execute = Mipmapper?.VFMethod("ExecuteComputeShader");
            public static readonly MethodInfo BatchMode = AccessTools.PropertyGetter(typeof(Application), nameof(Application.isBatchMode));
            public static readonly MethodInfo IsWorker = AccessTools.Method(typeof(AssetDatabase), nameof(AssetDatabase.IsAssetImportWorkerProcess));

            public static readonly Type PackageSettings = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDKBase.Editor.VRCPackageSettings");
            public static readonly ConstructorInfo SettingsConstructor = PackageSettings?.VFConstructor();
            public static readonly MethodInfo Instance = PackageSettings?.VFStaticMethod("get_Instance");
            public static readonly MethodInfo Save = PackageSettings?.VFMethod("Save", Type.EmptyTypes);
        }

        [InitializeOnLoadMethod]
        private static void Init() {
            if (!ReflectionHelper.IsReady<Reflection>()) return;
            // If the SDK starts handling workers itself, leave the whole import path alone.
            if (!RejectsBatchMode(Reflection.MipmapperConstructor) || !RejectsBatchMode(Reflection.Execute)) return;
            if (!AssetDatabase.IsAssetImportWorkerProcess()) {
                Reflection.Settings.apply();
                return;
            }
            Reflection.Processor.apply();
            if (!CanRunDpid) return;
            var transpiler = new HarmonyMethod(typeof(FixParallelImportSettingsHook), nameof(AllowWorker));
            HarmonyUtils.harmony.Patch(Reflection.MipmapperConstructor, transpiler: transpiler);
            HarmonyUtils.harmony.Patch(Reflection.Execute, transpiler: transpiler);
        }

        internal static bool RejectsBatchMode(MethodBase method) {
            if (method.GetMethodBody() == null) return false;
            var code = PatchProcessor.GetOriginalInstructions(method);
            return code.Count(i => i.Calls(Reflection.BatchMode)) == 1
                && !code.Any(i => i.Calls(Reflection.IsWorker));
        }

        // Unity 2022 can report compute support even with the null graphics device.
        private static bool CanRunDpid =>
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && SystemInfo.supportsComputeShaders;

        // The SDK saves after reimporting every Kaiser texture. Other processes need
        // the new values before the first reimport, including when turning DPID off.
        private static IEnumerable<CodeInstruction> SaveBeforeReimport(IEnumerable<CodeInstruction> instructions) {
            foreach (var instruction in instructions) {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, "t:Texture")) {
                    yield return CodeInstruction.Call(typeof(FixParallelImportSettingsHook), nameof(SaveSettings));
                }
            }
        }

        private static void SaveSettings() {
            if (AssetDatabase.ActiveRefreshImportMode != AssetDatabase.RefreshImportMode.InProcess) {
                var settings = Reflection.Instance.Invoke(null, null);
                Reflection.Save.Invoke(settings, null);
            }
        }

        // Workers survive settings changes. Read once per Kaiser import and leave
        // the SDK singleton alone so a worker never creates or saves settings.
        private static void ReadSettings(object settings, AssetPostprocessor processor) {
            const string path = "ProjectSettings/Packages/com.vrchat.base/settings.json";
            if (CanRunDpid
                && processor.assetImporter is TextureImporter texture
                && texture.mipmapFilter == TextureImporterMipFilter.KaiserFilter
                && File.Exists(path)) {
                EditorJsonUtility.FromJsonOverwrite(File.ReadAllText(path), settings);
            }
        }

        private static IEnumerable<CodeInstruction> UseWorkerSettings(
            IEnumerable<CodeInstruction> instructions,
            ILGenerator generator
        ) {
            var settings = generator.DeclareLocal(Reflection.PackageSettings);
            yield return new CodeInstruction(OpCodes.Newobj, Reflection.SettingsConstructor);
            yield return new CodeInstruction(OpCodes.Stloc, settings);
            yield return new CodeInstruction(OpCodes.Ldloc, settings);
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return CodeInstruction.Call(typeof(FixParallelImportSettingsHook), nameof(ReadSettings));
            foreach (var instruction in instructions) {
                if (instruction.Calls(Reflection.Instance)) {
                    instruction.opcode = OpCodes.Ldloc;
                    instruction.operand = settings;
                }
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> AllowWorker(IEnumerable<CodeInstruction> instructions) {
            foreach (var instruction in instructions) {
                if (instruction.Calls(Reflection.BatchMode)) {
                    instruction.opcode = OpCodes.Ldc_I4_0;
                    instruction.operand = null;
                }
                yield return instruction;
            }
        }
    }
}
#endif
