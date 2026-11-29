using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Utils;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class SaveAssetsSessionTest {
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
