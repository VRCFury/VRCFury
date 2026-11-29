using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class WorkLogServiceTest {
        [Test]
        public void WritesSectionsWithoutAssetEntriesAndClearsThemAfterSaving() {
            var workLog = new WorkLogService();
            var outputDir = new SaveAssetsSession("WorkLogSections").OutputDir;
            try {
                workLog.AddSection("Build Step Timing", "* First" + Environment.NewLine + "* Second");
                string deferredDetail = null;
                workLog.AddSection("Other", () => deferredDetail);
                workLog.AddNote("First note");
                workLog.AddNote("Second note\r\n- First detail\n- Second detail");
                deferredDetail = "Detail";
                workLog.Write(outputDir);
                workLog.Write(outputDir);
                var lines = File.ReadAllLines(Directory.GetFiles(outputDir, "*.txt").Single());
                Assert.That(lines.Where(line => line.Length > 0), Is.EqualTo(new[] {
                    "Build Step Timing:",
                    "* First",
                    "* Second",
                    "Other:",
                    "Detail",
                    "Notes:",
                    "* First note",
                    "* Second note",
                    "  - First detail",
                    "  - Second detail"
                }));
            } finally {
                AssetDatabase.DeleteAsset(outputDir);
            }
        }

        [Test]
        public void WorkLogPreservesNamesOrderAndOwnershipAcrossFiles() {
            var workLog = new WorkLogService();
            var session = new SaveAssetsSession("WorkLogServiceTest " + Guid.NewGuid().ToString("N"), workLog.RecordSavedAsset);
            var outputDir = session.OutputDir;
            try {
                var controller = VrcfObjectFactory.Create<AnimatorController>();
                controller.name = "Controller";
                var first = VrcfObjectFactory.Create<VRCExpressionParameters>();
                first.name = "Z last";
                first.WorkLog("First line\nSecond line");
                var second = VrcfObjectFactory.Create<VRCExpressionParameters>();
                second.name = "A first";
                var separate = VrcfObjectFactory.Create<VRCExpressionParameters>();
                separate.name = "Other file";
                var material = VrcfObjectFactory.CreateMaterial(Shader.Find("Standard"));
                material.name = "Material";
                var texture = VrcfObjectFactory.CreateTexture2D(2, 2);
                texture.name = "Material texture";
                material.mainTexture = texture;
                Object otherParent;
                string manifest;
                using (VRCFuryAssetDatabase.WithAssetEditing()) {
                    session.SaveControllerAndChildren(
                        controller,
                        Array.Empty<Object>(),
                        new Object[] { first, second },
                        0
                    );
                    var nativeControllerPath = AssetDatabase.GetAssetPath(controller);
                    session.FlushAssets();
                    Assert.That(Directory.GetFiles(outputDir, "*.txt"), Is.Empty);
                    first.WorkLog("Updated during the second pass");
                    session.SaveAssetAndChildren(separate);
                    session.SaveAssetAndChildren(material);
                    session.FlushAssets();
                    workLog.Write(outputDir);
                    Assert.That(AssetDatabase.GetAssetPath(controller), Is.EqualTo(nativeControllerPath));
                    Assert.That(VRCFuryAssetDatabase.GetAssetPath(material), Is.EqualTo(outputDir + "/VRCFury Other.asset"));
                    otherParent = ((Lazy<BinaryContainer>)typeof(SaveAssetsSession)
                        .GetField("otherParent", BindingFlags.NonPublic | BindingFlags.Instance)
                        .GetValue(session)).Value;
                    manifest = Directory.GetFiles(outputDir, "*.txt").Single();
                    workLog.Write(outputDir);
                    Assert.That(Directory.GetFiles(outputDir, "*.txt"), Is.EquivalentTo(new[] { manifest }));
                }

                var expected = new StringBuilder();
                foreach (var obj in new Object[] { controller, first, second, separate, material, texture, otherParent }
                             .OrderBy(obj => obj.GetPathAndName())) {
                    expected.AppendLine(obj.GetPathAndName() + ":");
                    foreach (var item in obj.GetWorkLog()) {
                        expected.AppendLine("* " + item.Replace('\n', ' '));
                    }
                    expected.AppendLine();
                }
                expected.AppendLine();
                Assert.That(File.ReadAllText(manifest), Is.EqualTo(expected.ToString()));
                Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(manifest.Replace('\\', '/')), Is.Not.Null);
                Assert.That(AssetDatabase.GetAssetPath(controller), Is.EqualTo(outputDir + "/Controller.controller"));
                Assert.That(AssetDatabase.GetAssetPath(first), Is.EqualTo(AssetDatabase.GetAssetPath(controller)));
                Assert.That(AssetDatabase.GetAssetPath(separate), Is.Not.EqualTo(AssetDatabase.GetAssetPath(controller)));
                var otherPath = outputDir + "/VRCFury Other.asset";
                var loadedMaterial = AssetDatabase.LoadAssetAtPath<Material>(otherPath);
                Assert.That(loadedMaterial.mainTexture.name, Is.EqualTo("Material texture"));
                Assert.That(AssetDatabase.GetAssetPath(loadedMaterial.mainTexture), Is.EqualTo(otherPath));
                var loadedController = AssetDatabase.LoadAssetAtPath<AnimatorController>(outputDir + "/Controller.controller");
                Assert.That(loadedController, Is.Not.Null);
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(loadedController))
                    .OfType<VRCExpressionParameters>().Select(p => p.name), Is.EquivalentTo(new[] { "A first", "Z last" }));
            } finally {
                AssetDatabase.DeleteAsset(outputDir);
            }
        }
    }
}
