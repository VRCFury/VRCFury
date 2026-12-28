#if VRCSDK_HAS_PACKAGE_SETTINGS
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VF.Hooks.VrcsdkFixes;
using VF.Utils;

namespace VF.Tests {
    public class FixParallelImportSettingsHookTest {
        private static bool BatchOnly() => Application.isBatchMode;
        private static bool WorkerAware() => Application.isBatchMode && !AssetDatabase.IsAssetImportWorkerProcess();
        private static bool NoBatchCheck() => false;

        [TestCase(nameof(BatchOnly), true)]
        [TestCase(nameof(WorkerAware), false)]
        [TestCase(nameof(NoBatchCheck), false)]
        public void OnlyPatchesTheKnownBatchCheck(string name, bool expected) {
            var method = GetType().VFStaticMethod(name);
            Assert.AreEqual(expected, FixParallelImportSettingsHook.RejectsBatchMode(method));
        }

        [Test]
        public void SavesWorkerSettingsBeforeTheSdkStartsReimporting() {
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            var panel = ReflectionUtils.GetTypeFromAnyAssembly("VRCSdkControlPanel");
            var code = PatchProcessor.GetCurrentInstructions(panel.VFMethod("ShowSettings"));
            var save = typeof(FixParallelImportSettingsHook).VFStaticMethod("SaveSettings");
            var search = code.FindIndex(i => i.operand is MethodInfo m
                && m.DeclaringType == typeof(AssetDatabase) && m.Name == nameof(AssetDatabase.FindAssets));
            Assert.That(search, Is.Positive);
            Assert.That(code.Take(search).Count(i => i.Calls(save)), Is.EqualTo(1));
        }

        [Test]
        public void ParallelImportUsesCurrentKaiserSettings() {
            ParallelTextureImport.Run(
                "VRCFuryKaiserTest.png",
                WriteTexture,
                importer => importer.textureCompression = TextureImporterCompression.Uncompressed,
                import => {
                    var kaiser = import(false);
                    var dpid = import(true);
                    var conservative = import(true, conservative: true);
                    if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsComputeShaders) {
                        Assert.AreEqual(kaiser, dpid);
                        Assert.AreEqual(kaiser, conservative);
                    } else {
                        Assert.AreNotEqual(kaiser, dpid);
                        Assert.AreNotEqual(kaiser, conservative);
                        Assert.AreNotEqual(dpid, conservative);
                    }
                    Assert.AreEqual(kaiser, import(false));
                    Assert.AreEqual(import(false, box: true), import(true, box: true));
                }
            );
        }

        private static void WriteTexture(string path) {
            // Fine detail makes the two DPID modes produce different mip levels.
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            try {
                var pixels = new byte[64 * 64 * 4];
                new System.Random(27).NextBytes(pixels);
                texture.LoadRawTextureData(pixels);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            } finally {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
#endif
