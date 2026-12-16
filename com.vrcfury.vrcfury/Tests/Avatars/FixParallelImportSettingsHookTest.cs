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
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            const string settingsPath = "ProjectSettings/Packages/com.vrchat.base/settings.json";
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/VRCFuryKaiserTest.png");
            var mode = AssetDatabase.ActiveRefreshImportMode;
            var workers = AssetDatabase.DesiredWorkerCount;
            var originalFile = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;
            var type = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDKBase.Editor.VRCPackageSettings");
            var settings = type.VFStaticMethod("get_Instance").Invoke(null, null);
            var originalSettings = EditorJsonUtility.ToJson(settings);
            try {
                AssetDatabase.DesiredWorkerCount = 2;
                AssetDatabase.ActiveRefreshImportMode = AssetDatabase.RefreshImportMode.OutOfProcessPerQueue;
                WriteTexture(path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                Hash128 Import(bool enabled, bool conservative = false, bool box = false) {
                    type.VFField("dpidMipmaps").SetValue(settings, enabled);
                    type.VFField("dpidConservative").SetValue(settings, conservative);
                    typeof(FixParallelImportSettingsHook).VFStaticMethod("SaveSettings").Invoke(null, null);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.mipmapEnabled = true;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.mipmapFilter = box ? TextureImporterMipFilter.BoxFilter : TextureImporterMipFilter.KaiserFilter;
                    importer.SaveAndReimport();
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path).imageContentsHash;
                }

                var kaiser = Import(false);
                var dpid = Import(true);
                var conservative = Import(true, conservative: true);
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsComputeShaders) {
                    Assert.AreEqual(kaiser, dpid);
                    Assert.AreEqual(kaiser, conservative);
                } else {
                    Assert.AreNotEqual(kaiser, dpid);
                    Assert.AreNotEqual(kaiser, conservative);
                    Assert.AreNotEqual(dpid, conservative);
                }
                Assert.AreEqual(kaiser, Import(false));
                Assert.AreEqual(Import(false, box: true), Import(true, box: true));
            } finally {
                AssetDatabase.ActiveRefreshImportMode = mode;
                AssetDatabase.DesiredWorkerCount = workers;
                EditorJsonUtility.FromJsonOverwrite(originalSettings, settings);
                if (originalFile == null) File.Delete(settingsPath);
                else File.WriteAllBytes(settingsPath, originalFile);
                AssetDatabase.DeleteAsset(path);
            }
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
