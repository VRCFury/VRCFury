#if VRCSDK_HAS_PACKAGE_SETTINGS
using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Hooks.VrcsdkFixes;
using VF.Utils;

namespace VF.Tests {
    internal static class ParallelTextureImport {
        internal delegate Hash128 ImportTexture(bool enabled, bool conservative = false, bool box = false);

        internal static void Run(
            string fileName,
            Action<string> write,
            Action<TextureImporter> configure,
            Action<ImportTexture> test
        ) {
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            const string settingsPath = "ProjectSettings/Packages/com.vrchat.base/settings.json";
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/" + fileName);
            var mode = AssetDatabase.ActiveRefreshImportMode;
            var workers = AssetDatabase.DesiredWorkerCount;
            var originalFile = File.Exists(settingsPath) ? File.ReadAllBytes(settingsPath) : null;
            var type = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDKBase.Editor.VRCPackageSettings");
            var settings = type.VFStaticMethod("get_Instance").Invoke(null, null);
            var originalSettings = EditorJsonUtility.ToJson(settings);
            try {
                AssetDatabase.DesiredWorkerCount = 2;
                AssetDatabase.ActiveRefreshImportMode = AssetDatabase.RefreshImportMode.OutOfProcessPerQueue;
                write(path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                Hash128 Import(bool enabled, bool conservative, bool box) {
                    type.VFField("dpidMipmaps").SetValue(settings, enabled);
                    type.VFField("dpidConservative").SetValue(settings, conservative);
                    typeof(FixParallelImportSettingsHook).VFStaticMethod("SaveSettings").Invoke(null, null);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.mipmapEnabled = true;
                    configure(importer);
                    importer.mipmapFilter = box ? TextureImporterMipFilter.BoxFilter : TextureImporterMipFilter.KaiserFilter;
                    importer.SaveAndReimport();
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(path).imageContentsHash;
                }

                test(Import);
            } finally {
                AssetDatabase.ActiveRefreshImportMode = mode;
                AssetDatabase.DesiredWorkerCount = workers;
                EditorJsonUtility.FromJsonOverwrite(originalSettings, settings);
                if (originalFile == null) File.Delete(settingsPath);
                else File.WriteAllBytes(settingsPath, originalFile);
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
#endif
