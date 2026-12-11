using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VF.Builder;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class ActionConflictResolverServiceTest {
        [TestCase(false)]
        [TestCase(true)]
        public void CountsDistinctSourcesWithValidActionBindings(bool secondSourceAnimates) {
            var root = new GameObject("Avatar");
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Action }
                };
                avatar.specialAnimationLayers = Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>();
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var controllers = injector.GetService<ControllersService>();
                controllers.LoadAllControllers();
                var action = controllers.GetAction();

                var validClip = VFClip.Create();
                validClip.SetEnabled(root, true);
                var invalidClip = VFClip.Create();
                invalidClip.SetCurve(root, typeof(BoxCollider), "m_Enabled", 1f);

                var firstLayer = BuildScope.Run("First source", () => action.NewLayer("First animation"));
                firstLayer.NewState("Animate").WithAnimation(validClip);
                var sameSourceLayer = BuildScope.Run("First source", () => action.NewLayer("Another animation"));
                sameSourceLayer.NewState("Animate").WithAnimation(validClip);
                var otherLayer = BuildScope.Run("Other source", () => action.NewLayer("Other animation"));
                otherLayer.weight = 0;
                otherLayer.NewState("Animate").WithAnimation(secondSourceAnimates ? validClip : invalidClip);

                var helper = BuildScope.Run("Helper source", () => action.NewLayer("Behaviour only"));
                var helperState = helper.NewState("Run");
                helperState.behaviours.AddBehaviour<VRCAvatarParameterDriver>();
                var drivenHelper = BuildScope.Run("First source", () => action.NewLayer("Additional behaviour layer"));
                drivenHelper.NewState("Run").behaviours.AddBehaviour<VRCAvatarParameterDriver>();

                var fx = controllers.GetFx();
                var controlState = BuildScope.Run("First source", () => fx.NewLayer("Play emote").NewState("Play"));
                controlState.behaviours.AddBehaviour<VRCPlayableLayerControl>(control => {
                    control.layer = VRC_PlayableLayerControl.BlendableLayer.Action;
                    control.goalWeight = 1;
                });

                injector.GetService<ActionConflictResolverService>().Apply();

                var layerControls = controlState.behaviours.GetBehaviours<VRCAnimatorLayerControl>();
                var playableControls = controlState.behaviours.GetBehaviours<VRCPlayableLayerControl>();
                Assert.That(layerControls.Count(), Is.EqualTo(secondSourceAnimates ? 2 : 0));
                Assert.That(playableControls.Count(), Is.EqualTo(secondSourceAnimates ? 0 : 1));
                Assert.That(firstLayer.weight, Is.EqualTo(secondSourceAnimates ? 0 : 1));
                Assert.That(action.GetLayers().Any(layer => layer.HasBehaviour<VRCPlayableLayerControl>()), Is.EqualTo(secondSourceAnimates));
                Assert.That(helperState.behaviours.GetBehaviours<VRCAvatarParameterDriver>().Count(), Is.EqualTo(1));

                var offsets = injector.GetService<AnimatorLayerControlOffsetService>();
                Assert.That(offsets.IsLayerTargeted(firstLayer), Is.EqualTo(secondSourceAnimates));
                Assert.That(offsets.IsLayerTargeted(sameSourceLayer), Is.EqualTo(secondSourceAnimates));
                Assert.That(offsets.IsLayerTargeted(otherLayer), Is.False);
                Assert.That(offsets.IsLayerTargeted(drivenHelper), Is.False);
            } finally {
                Object.DestroyImmediate(root);
            }
        }
    }
}
