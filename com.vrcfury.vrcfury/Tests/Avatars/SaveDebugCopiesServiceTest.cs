using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;
using VF.Hooks;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class SaveDebugCopiesServiceTest {
        [Test]
        public void BacksUpDescriptorAssetsAtEachStageAndCapturesCompressedParameters() {
            const string setting = "com.vrcfury.createDebugCopy";
            var previousSetting = SessionState.GetBool(setting, false);
            var root = new GameObject("Debug copies " + Guid.NewGuid().ToString("N"));
            var sourceController = new AnimatorController();
            var clip = new AnimationClip { name = "Test Clip" };
            var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var submenu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            string outputDir = null;
            try {
                SessionState.SetBool(setting, true);
                sourceController.AddLayer("FX");
                var machine = sourceController.layers[0].stateMachine;
                var state = machine.AddState("Start");
                state.motion = clip;
                AnimationUtility.SetEditorCurve(
                    clip,
                    EditorCurveBinding.FloatCurve("Prop", typeof(GameObject), "m_IsActive"),
                    new AnimationCurve(Enumerable.Range(0, 4096).Select(i => new Keyframe(i / 60f, i % 2)).ToArray())
                );

                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer {
                        type = VRCAvatarDescriptor.AnimLayerType.FX,
                        animatorController = sourceController
                    }
                };
                avatar.specialAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Action }
                };
                VRCAvatarUtils.SetAvatarMenu(avatar, menu);
                menu.controls.Add(new VRCExpressionsMenu.Control {
                    type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                    subMenu = submenu
                });

                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var expressions = injector.GetService<ExpressionParamsService>();
                var parameters = Enumerable.Range(0, ExpressionParamsService.GetMaxCost() / 8 + 1)
                    .Select(i => ExpressionParam.Create("Toggle" + i).Int().Synced()).ToArray();
                var originalParameters = parameters.Select(parameter => JsonUtility.ToJson(parameter)).ToArray();
                expressions.SetParameters(parameters);
                submenu.controls = parameters.Select(parameter => new VRCExpressionsMenu.Control {
                    type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter.name }
                }).ToList();

                var backups = injector.GetService<SaveDebugCopiesService>();
                outputDir = injector.GetService<SaveAssetsService>().Session.OutputDir;
                Assert.That(new AvatarPreprocessStartHook().OnPreprocessAvatar(root), Is.True);
                using (VRCFuryAssetDatabase.WithAssetEditing()) {
                    state.name = "BeforeVrcf";
                    backups.SaveBefore();
                    state.name = "AfterVrcf";
                    backups.SaveAfter();
                    state.name = "End";
                }
                Assert.That(new ParameterCompressorHook().OnPreprocessAvatar(root), Is.True);
                Assert.That(avatar.baseAnimationLayers[0].animatorController, Is.SameAs(sourceController));
                Assert.That(avatar.expressionsMenu, Is.SameAs(menu));

                foreach (var stage in new[] { "Start", "BeforeVrcf", "AfterVrcf", "End" }) {
                    var folder = $"{outputDir}/Backups/{stage}";
                    var controllerPath = folder + "/FX.controller";
                    var savedController = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                    var savedState = savedController.layers.Single().stateMachine.states.Single().state;
                    Assert.That(savedState.name, Is.EqualTo(stage));
                    Assert.That(AssetDatabase.GetAssetPath(savedState.motion), Is.EqualTo(controllerPath));
                    Assert.That(File.Exists(folder + "/FX Clips.asset"), Is.False);

                    var menuPath = folder + "/Menu.asset";
                    var savedMenu = AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(menuPath);
                    var savedSubmenu = savedMenu.controls.Single().subMenu;
                    Assert.That(AssetDatabase.GetAssetPath(savedSubmenu), Is.EqualTo(menuPath));
                    Assert.That(savedSubmenu.controls, Has.Count.EqualTo(parameters.Length));

                    var savedParams = AssetDatabase.LoadAssetAtPath<VRCExpressionParameters>(folder + "/Parameters.asset");
                    var expectedParams = stage == "End"
                        ? avatar.expressionParameters.parameters.Select(parameter => JsonUtility.ToJson(parameter)).ToArray()
                        : originalParameters;
                    Assert.That(savedParams, Is.Not.Null);
                    Assert.That(savedParams.parameters.Select(parameter => JsonUtility.ToJson(parameter)),
                        Is.EqualTo(expectedParams));
                }
                Assert.That(avatar.expressionParameters.CalcTotalCost(), Is.LessThanOrEqualTo(ExpressionParamsService.GetMaxCost()));
                Assert.That(AssetDatabase.LoadAssetAtPath<AnimatorController>(outputDir + "/Backups/End/Action.controller"), Is.Not.Null);
            } finally {
                SessionState.SetBool(setting, previousSetting);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(sourceController);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(menu);
                Object.DestroyImmediate(submenu);
                if (outputDir != null) AssetDatabase.DeleteAsset(outputDir);
            }
        }
    }
}
