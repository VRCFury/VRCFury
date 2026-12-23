#if VRCSDK_HAS_DPID
using System.IO;
using System.Linq;
using HarmonyLib;
using NUnit.Framework;
using UnityEditor;
using VF.Hooks.VrcsdkFixes;
using VF.Utils;

namespace VF.Tests {
    public class FixDpidNormalMapHookTest {
        [Test]
        public void EditorUsesLinearNormalsForBothSourceAndOutput() {
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            var processor = ReflectionUtils.GetTypeFromAnyAssembly("PerceptualPostProcessor");
            var code = PatchProcessor.GetCurrentInstructions(processor.VFMethod("OnPostprocessTexture"));
            var useSRgb = typeof(FixDpidNormalMapHook).VFStaticMethod("UseSRgb");
            Assert.AreEqual(2, code.Count(i => i.Calls(useSRgb)));
        }

#if VRCSDK_HAS_PACKAGE_SETTINGS
        [Test]
        public void ParallelImportPreservesFlatPsdNormals() {
            ParallelTextureImport.Run(
                "VRCFuryNormalTest.psd",
                WriteFlatNormalPsd,
                importer => {
                    importer.textureType = TextureImporterType.NormalMap;
                    // Unity ignores this flag for normals, but the SDK reads it.
                    importer.sRGBTexture = true;
                    var platform = importer.GetPlatformTextureSettings("Standalone");
                    platform.overridden = true;
                    platform.format = TextureImporterFormat.BC5;
                    importer.SetPlatformTextureSettings(platform);
                },
                import => {
                    var kaiser = import(false);
                    Assert.AreEqual(kaiser, import(true));
                    Assert.AreEqual(kaiser, import(true, conservative: true));
                }
            );
        }

        // A minimal PSD forces the SDK to use Unity's imported texture as its input.
        private static void WriteFlatNormalPsd(string path) {
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("8BPS"));
            writer.Write(new byte[] { 0, 1 }); // Version
            writer.Write(new byte[6]); // Reserved
            writer.Write(new byte[] { 0, 3 }); // Channels
            writer.Write(new byte[] { 0, 0, 0, 64 }); // Height
            writer.Write(new byte[] { 0, 0, 0, 64 }); // Width
            writer.Write(new byte[] { 0, 8, 0, 3 }); // 8-bit RGB
            writer.Write(new byte[14]); // Three empty sections and no compression
            foreach (var channel in new byte[] { 128, 128, 255 }) {
                writer.Write(Enumerable.Repeat(channel, 64 * 64).ToArray());
            }
        }
#endif
    }
}
#endif
