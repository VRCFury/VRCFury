using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class SaveAssetsSessionTest {
        [Test]
        public void SavesGeneratedTextureInSlotLeftByPreviousShader() {
            var session = new SaveAssetsSession("Material With Unused Texture " + Guid.NewGuid().ToString("N"));
            var originalShader = Shader.Find("Standard");
            var material = VrcfObjectFactory.CreateMaterial(originalShader);
            var texture = VrcfObjectFactory.CreateTexture2D(2, 2);
            texture.name = "Unused normal map";
            material.SetTexture("_BumpMap", texture);
            material.shader = Shader.Find("Unlit/Color");
            try {
                using (VRCFuryAssetDatabase.WithAssetEditing()) {
                    session.SaveAssetAndChildren(material);
                    session.FlushAssets();
                }
                var path = AssetDatabase.GetAssetPath(material);
                Assert.That(AssetDatabase.GetAssetPath(texture), Is.EqualTo(path).And.Not.Empty);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var contents = AssetDatabase.LoadAllAssetsAtPath(path);
                var loaded = contents.OfType<Material>().Single();
                loaded.shader = originalShader;
                Assert.That(loaded.GetTexture("_BumpMap"), Is.SameAs(contents.OfType<Texture2D>().Single()));
            } finally {
                AssetDatabase.DeleteAsset(session.OutputDir);
            }
        }

        [Test]
        public void LaterBatchesPreserveEarlierEditsAndReferencesWithoutRewritingCleanFiles() {
            var session = new SaveAssetsSession("Separate Batches " + Guid.NewGuid().ToString("N"));

            VRCExpressionsMenu SaveMenu(string name, VRCExpressionsMenu child = null) {
                var menu = VrcfObjectFactory.Create<VRCExpressionsMenu>();
                menu.name = name;
                if (child != null) menu.controls.Add(new VRCExpressionsMenu.Control {
                    type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                    subMenu = child
                });
                using (VRCFuryAssetDatabase.WithAssetEditing()) {
                    session.SaveAssetAndChildren(menu);
                    session.FlushAssets();
                }
                return menu;
            }

            try {
                var first = SaveMenu("First");
                var firstPath = AssetDatabase.GetAssetPath(first);
                var firstBytes = File.ReadAllBytes(firstPath);
                var second = SaveMenu("Second", first);
                var secondPath = AssetDatabase.GetAssetPath(second);
                Assert.That(secondPath, Is.Not.EqualTo(firstPath));
                Assert.That(File.ReadAllBytes(firstPath), Is.EqualTo(firstBytes));

                const string editedName = "Edited after the second batch";
                first.name = editedName;
                EditorUtility.SetDirty(first);
                var third = SaveMenu("Third", second);
                var thirdPath = AssetDatabase.GetAssetPath(third);
                Assert.That(thirdPath, Is.Not.EqualTo(firstPath).And.Not.EqualTo(secondPath));
                var editedBytes = File.ReadAllBytes(firstPath);
                Assert.That(editedBytes, Is.Not.EqualTo(firstBytes));
                AssetDatabase.SaveAssetIfDirty(first);
                Assert.That(File.ReadAllBytes(firstPath), Is.EqualTo(editedBytes));

                foreach (var path in new[] { firstPath, secondPath, thirdPath }) {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
                var loaded = AssetDatabase.LoadAllAssetsAtPath(thirdPath).OfType<VRCExpressionsMenu>().Single(menu => menu.name == "Third");
                Assert.That(loaded.controls.Single().subMenu.controls.Single().subMenu.name, Is.EqualTo(editedName));
            } finally {
                AssetDatabase.DeleteAsset(session.OutputDir);
            }
        }

        [TestCase(2, false)]
        [TestCase(4096, true)]
        public void SavesAnimationClipsWithControllerAndClipReferencesIntact(int keyCount, bool useBinary) {
            var session = new SaveAssetsSession("BinaryClips " + Guid.NewGuid().ToString("N"));
            var outputDir = session.OutputDir;
            try {
                var binding = EditorCurveBinding.FloatCurve("Bone", typeof(Transform), "m_LocalPosition.x");
                var materialBinding = EditorCurveBinding.PPtrCurve("Bone", typeof(MeshRenderer), "m_Materials.Array.data[0]");
                var curve = AnimationCurve.Linear(0, 2, 1, 5);
                using (VRCFuryAssetDatabase.WithAssetEditing()) {
                    var controller = VrcfObjectFactory.Create<AnimatorController>();
                    controller.name = "Controller";
                    var reference = VrcfObjectFactory.Create<AnimationClip>();
                    reference.name = "Reference";
                    var clip = VrcfObjectFactory.Create<AnimationClip>();
                    clip.name = "Animation";
                    AnimationUtility.SetEditorCurve(clip, binding, curve);
                    var material = VrcfObjectFactory.CreateMaterial(Shader.Find("Standard"));
                    material.name = "Animated material";
                    material.mainTexture = VrcfObjectFactory.CreateTexture2D(2, 2);
                    AnimationUtility.SetObjectReferenceCurve(
                        clip,
                        materialBinding,
                        new[] { new ObjectReferenceKeyframe { time = 0, value = material } }
                    );
                    var settings = AnimationUtility.GetAnimationClipSettings(clip);
                    settings.additiveReferencePoseClip = reference;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    var machine = VrcfObjectFactory.Create<AnimatorStateMachine>();
                    var state = VrcfObjectFactory.Create<AnimatorState>();
                    state.motion = clip;
                    machine.states = new[] { new ChildAnimatorState { state = state } };
                    machine.defaultState = state;
                    controller.layers = new[] { new AnimatorControllerLayer { name = "Layer", stateMachine = machine } };
                    session.SaveControllerAndChildren(
                        controller,
                        new Object[] { machine, state, reference, clip },
                        new Object[] { material },
                        keyCount
                    );
                    session.FlushAssets();
                }

                var controllerPath = outputDir + "/Controller.controller";
                var savedContents = File.ReadAllBytes(controllerPath);
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(controllerPath));
                Assert.That(File.ReadAllBytes(controllerPath), Is.EqualTo(savedContents), "The batch should have saved the complete controller.");

                AssetDatabase.ImportAsset(outputDir, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
                var loadedController = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                var loadedClip = (AnimationClip)loadedController.layers.Single().stateMachine.defaultState.motion;
                var loadedReference = AnimationUtility.GetAnimationClipSettings(loadedClip).additiveReferencePoseClip;
                var clipPath = outputDir + (useBinary ? "/Controller Clips.asset" : "/Controller.controller");
                Assert.That(File.Exists(outputDir + "/Controller Clips.asset"), Is.EqualTo(useBinary));
                Assert.That(AssetDatabase.GetAssetPath(loadedClip), Is.EqualTo(clipPath));
                Assert.That(AssetDatabase.GetAssetPath(loadedReference), Is.EqualTo(clipPath));
                Assert.That(loadedReference.name, Is.EqualTo("Reference"));
                Assert.That(AnimationUtility.GetEditorCurve(loadedClip, binding).keys, Is.EqualTo(curve.keys));
                var loadedMaterial = (Material)AnimationUtility.GetObjectReferenceCurve(loadedClip, materialBinding).Single().value;
                Assert.That(loadedMaterial.name, Is.EqualTo("Animated material"));
                Assert.That(AssetDatabase.GetAssetPath(loadedMaterial), Is.EqualTo(controllerPath));
                Assert.That(AssetDatabase.GetAssetPath(loadedMaterial.mainTexture), Is.EqualTo(controllerPath));
                if (useBinary) {
                    using var data = File.OpenRead(clipPath);
                    var prefix = new byte[5];
                    Assert.That(data.Read(prefix, 0, prefix.Length), Is.EqualTo(prefix.Length));
                    Assert.That(Encoding.ASCII.GetString(prefix), Is.Not.EqualTo("%YAML"));
                }
            } finally {
                AssetDatabase.DeleteAsset(outputDir);
            }
        }
    }
}
