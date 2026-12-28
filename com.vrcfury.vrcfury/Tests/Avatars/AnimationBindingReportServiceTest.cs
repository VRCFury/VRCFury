using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;
using VF.Model;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace VF.Tests {
    internal class AnimationBindingReportServiceTest {
        private static VRCAvatarDescriptor CreateAvatarWithFx(GameObject root) {
            var avatar = root.AddComponent<VRCAvatarDescriptor>();
            avatar.customizeAnimationLayers = true;
            avatar.baseAnimationLayers = new[] {
                new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX }
            };
            return avatar;
        }

        [Test]
        public void AttachesPendingChangesOnceAndSkipsDestroyedTargets() {
            var root = new GameObject("Avatar");
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(CreateAvatarWithFx(root));
                var state = injector.GetService<AvatarBindingStateService>();
                var removed = GameObjects.Create("Removed", root);
                var kept = GameObjects.Create("Kept", root);
                state.RecordChange(removed, "Scale", 1, 2);
                state.RecordChange(kept, "Scale", 1, 3);
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                Assert.That(root.asVf().GetComponentsInSelfAndChildren<VRCFuryDebugInfo>(), Is.Empty);

                Object.DestroyImmediate((GameObject)removed);
                report.AttachDebugComponents();
                report.AttachDebugComponents();
                var debug = root.asVf().GetComponentsInSelfAndChildren<VRCFuryDebugInfo>().Single();
                Assert.That(debug.owner(), Is.EqualTo(kept));
                Assert.That(debug.propertyChanges.Single().change, Does.Contain("1 → 3"));
            } finally {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SharedLayerReportsOnlySurvivingCurvesWithTheirOwnWriters() {
            var root = new GameObject("Avatar");
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(CreateAvatarWithFx(root));
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var first = GameObjects.Create("First", root);
                var second = GameObjects.Create("Second", root);
                var target = GameObjects.Create("Target", root);
                var temporary = GameObjects.Create("Temporary", root);
                var clip = VFClip.Create("Shared");
                BuildScope.Run("First", first, () => {
                    clip.SetEnabled(target, true);
                    clip.SetScale(target, Vector3.one);
                    VFClip.Create("Discarded").SetEnabled(temporary, false);
                });
                BuildScope.Run("Second", second, () => clip.SetEnabled(target, false));
                BuildScope.Run("Assembly", root, () => {
                    var copy = (VFClip)clip.Clone();
                    FloatOrObjectCurve replacement = 0.5f;
                    copy.Rewrite(AnimationRewriter.RewriteCurve((b, _) => (b, replacement, true)));
                    copy.Rewrite(AnimationRewriter.RewriteBinding(b => b.type == typeof(Transform)
                        ? b.WithPropertyName(b.propertyName.Replace("Scale", "Position"))
                        : b));
                    controllers.GetFx().NewLayer("Shared").NewState("On").WithAnimation(copy);
                });
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var sources = target.GetComponent<VRCFuryDebugInfo>().animationSources;
                Assert.That(sources, Has.Length.EqualTo(2));
                Assert.That(sources.Single(s => s.owner == (GameObject)first).property, Is.EqualTo("Transform / m_LocalPosition"));
                Assert.That(sources.Single(s => s.owner == (GameObject)second).property, Is.EqualTo("GameObject / m_IsActive"));
                Assert.That(temporary.GetComponent<VRCFuryDebugInfo>(), Is.Null);
            } finally {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RenamingBlendshapesPreservesTheOriginalWriter() {
            var root = new GameObject("Avatar");
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(CreateAvatarWithFx(root));
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var owner = GameObjects.Create("Toggle", root);
                var skin = GameObjects.Create("Skin", root).AddComponent<SkinnedMeshRenderer>();
                var clip = VFClip.Create("Expression");
                BuildScope.Run("Toggle", owner, () => clip.SetCurve(skin, "blendShape.Old", 10f));
                var fx = controllers.GetFx();
                fx.NewLayer("Expression").NewState("On").WithAnimation(clip);
                BuildScope.Run("FinalizeFaceTracking", root, () => BlendshapeUtils.RenameBlendshapeCurves(
                    new[] { fx },
                    skin,
                    new Dictionary<string, string> { ["Old"] = "New" }
                ));
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var source = skin.owner().GetComponent<VRCFuryDebugInfo>().animationSources.Single();
                Assert.That(source.owner, Is.EqualTo((GameObject)owner));
                Assert.That(source.property, Is.EqualTo("SkinnedMeshRenderer / blendShape.New"));
            } finally {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void TransformMasksFilterOnlyTransformCurves() {
            var root = new GameObject("Avatar");
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(CreateAvatarWithFx(root));
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var allowed = GameObjects.Create("Allowed", root);
                var blocked = GameObjects.Create("Blocked", root);
                var clip = VFClip.Create("Scale");
                clip.SetScale(allowed, Vector3.one);
                clip.SetScale(blocked, Vector3.one);
                clip.SetEnabled(blocked, true);
                var layer = controllers.GetFx().NewLayer("Masked");
                layer.mask = VFMask.Empty();
                layer.mask.SetTransforms(new[] { "Allowed" });
                layer.NewState("On").WithAnimation(clip);
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var scale = allowed.GetComponent<VRCFuryDebugInfo>().animationSources.Single();
                Assert.That(scale.property, Is.EqualTo("Transform / m_LocalScale"));
                var active = blocked.GetComponent<VRCFuryDebugInfo>().animationSources.Single();
                Assert.That(active.property, Is.EqualTo("GameObject / m_IsActive"));
            } finally {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ChildAnimatorAndDescriptorCanDriveTheSameObject() {
            var root = new GameObject("Avatar");
            var controller = new AnimatorController();
            var clip = new AnimationClip();
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                var host = GameObjects.Create("Child", root);
                var jaw = GameObjects.Create("Jaw", host);
                var moved = GameObjects.Create("Moved", host);
                avatar.lipSync = VRC.SDKBase.VRC_AvatarDescriptor.LipSyncStyle.JawFlapBone;
                avatar.lipSyncJawBone = jaw;
                controller.AddLayer("Expression");
                var state = controller.layers[0].stateMachine.AddState("Smile");
                clip.SetCurve("Jaw", typeof(GameObject), "m_IsActive", AnimationCurve.Linear(0, 0, 1, 1));
                clip.SetCurve("Moved", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0, 1, 0));
                state.motion = clip;
                host.AddComponent<Animator>().runtimeAnimatorController = controller;
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var animators = injector.GetService<AnimatorHolderService>();
                animators.ApplyBefore();
                animators.GetSubControllers();
                moved.SetParent(root, false);
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                Assert.That(moved.GetComponent<VRCFuryDebugInfo>(), Is.Null);
                var sources = jaw.GetComponent<VRCFuryDebugInfo>().animationSources;
                Assert.That(sources.Single(s => s.owner == root).property, Is.EqualTo("lipSyncJawBone"));
                var animation = sources.Single(s => s.owner == (GameObject)host);
                Assert.That(animation.controller, Is.EqualTo(controller));
                Assert.That(animation.state, Is.EqualTo(state));
                Assert.That(animation.clip, Is.EqualTo(clip));
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(controller);
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void ReportsConstraintTargetAndPhysBoneChainButNotSourcesOrIgnoredBranches() {
            var root = new GameObject("Avatar");
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                var host = GameObjects.Create("Host", root);
                var source = GameObjects.Create("Source", root);
                var target = GameObjects.Create("Target", root);
                var constraint = VFConstraint.CreateParent(host);
                constraint.AddSource(source, 1);
                var targetField = constraint.GetComponent().GetType().VFField("TargetTransform");
                if (targetField != null) targetField.SetValue(constraint.GetComponent(), (Transform)target);
                var chain = GameObjects.Create("Chain", root);
                var tip = GameObjects.Create("Tip", GameObjects.Create("Middle", chain));
                var ignored = GameObjects.Create("Ignored", chain);
                var ignoredTip = GameObjects.Create("Ignored Tip", ignored);
                var pb = host.AddComponent<VRCPhysBone>();
                pb.rootTransform = chain;
                pb.ignoreTransforms.Add(ignored);

                var report = VRCFuryInjectorBuilder.GetInjector(avatar).GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var affected = targetField == null ? host : target;
                var origin = affected.GetComponent<VRCFuryDebugInfo>().animationSources.Single();
                Assert.That(origin.owner, Is.EqualTo((GameObject)host));
                Assert.That(origin.componentPath, Does.Contain("Constraint"));
                Assert.That(source.GetComponent<VRCFuryDebugInfo>(), Is.Null);
                Assert.That(tip.GetComponent<VRCFuryDebugInfo>().animationSources.Single().owner, Is.EqualTo((GameObject)host));
                Assert.That(ignoredTip.GetComponent<VRCFuryDebugInfo>(), Is.Null);
            } finally {
                Object.DestroyImmediate(root);
            }
        }

#if VRCSDK_HAS_MATERIAL_CONTACTS
        [Test]
        public void ReportsMaterialContactPropertiesOnlyOnTargetRenderers() {
            var root = new GameObject("Avatar");
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                var target = GameObjects.Create("Mesh", root);
                var renderer = target.AddComponent<MeshRenderer>();
                var receiver = root.AddComponent<VRCContactReceiver>();
                receiver.parameter = "Touch";
                receiver.separateShaderParameter = "Effect";
                receiver.writeToMaterials = true;
                receiver.shaderTargetRenderers = new Renderer[] { renderer, renderer };
                var disabled = GameObjects.Create("Disabled", root).AddComponent<VRCContactReceiver>();
                disabled.writeToMaterials = false;
                disabled.shaderTargetRenderers = new Renderer[] { renderer };
                var report = VRCFuryInjectorBuilder.GetInjector(avatar).GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var sources = target.GetComponent<VRCFuryDebugInfo>().animationSources;
                Assert.That(sources.All(s => s.owner == root), Is.True);
                Assert.That(
                    sources.Select(s => s.property),
                    Is.EquivalentTo(new[] { "_VRChatContact_Transforms_Effect", "_VRChatContact_Data_Effect" })
                );
                Assert.That(root.asVf().GetComponent<VRCFuryDebugInfo>(), Is.Null);
            } finally {
                Object.DestroyImmediate(root);
            }
        }
#endif

        [TestCase("m_LocalPosition.x", "m_LocalPosition")]
        [TestCase("material._Color.r", "material._Color")]
        [TestCase("material._Color.a", "material._Color")]
        [TestCase("material._MainTex_ST.z", "material._MainTex_ST")]
        [TestCase("material._MainTex_ST.w", "material._MainTex_ST")]
        [TestCase("blendShape.Smile.x", "blendShape.Smile.x")]
        [TestCase("m_IsActive", "m_IsActive")]
        public void GroupsVectorAndColorChannels(string property, string expected) {
            Assert.That(AnimationBindingReportService.GroupChannels(property), Is.EqualTo(expected));
        }

        [Test]
        public void ReportsMusclesAndGoalsOnMappedBonesOnly() {
            var root = new GameObject("Avatar");
            Avatar rig = null;
            try {
                rig = HumanoidTestRig.Create(root).avatar;
                root.AddComponent<Animator>().avatar = rig;
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Gesture }
                };
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var gesture = controllers.GetController(VRCAvatarDescriptor.AnimLayerType.Gesture);
                var clip = VFClip.Create("Pose");
                clip.SetAap("Left Arm Down-Up", 0.4f);
                clip.SetAap("Head Turn Left-Right", 0.5f);
                clip.SetAap("LeftHandT.x", 0.1f);
                clip.SetAap("LeftHandT.z", 0.2f);
                clip.SetAap("RootQ.w", 1);
                clip.SetAap("LeftHand.Index.1 Stretched", 0.3f);
                clip.SetAap("UnrelatedParameter", 1);
                gesture.NewLayer("Pose").NewState("Pose").WithAnimation(clip);
                var masked = gesture.NewLayer("Fingers only");
                masked.mask = VFMask.Empty();
                masked.mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
                masked.NewState("Masked").WithAnimation(clip);
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var bones = injector.GetService<VRCFArmatureCache>().GetAllBones();
                string Property(HumanBodyBones bone) =>
                    bones[bone].GetComponent<VRCFuryDebugInfo>().animationSources.Single().property;
                Assert.That(Property(HumanBodyBones.LeftUpperArm), Is.EqualTo("Animator / Left Arm Down-Up"));
                Assert.That(Property(HumanBodyBones.Head), Is.EqualTo("Animator / Head Turn Left-Right"));
                Assert.That(Property(HumanBodyBones.LeftHand), Is.EqualTo("Animator / LeftHandT"));
                Assert.That(Property(HumanBodyBones.Hips), Is.EqualTo("Animator / RootQ"));
                Assert.That(root.asVf().GetComponentsInSelfAndChildren<VRCFuryDebugInfo>().Count(), Is.EqualTo(4));
            } finally {
                Object.DestroyImmediate(root);
                if (rig != null) Object.DestroyImmediate(rig);
            }
        }

        [Test]
        public void OptimizedClipRetainsBothOriginalStatesAndDropsUnreachableCurves() {
            var root = new GameObject("Avatar");
            var original = new AnimatorController();
            var first = new AnimationClip();
            var second = new AnimationClip();
            var unused = new AnimationClip();
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX }
                };
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var fx = controllers.GetFx();
                var prop = GameObjects.Create("Prop", root);
                var discarded = GameObjects.Create("Unused", root);
                first.SetCurve("Prop", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0, 1, 1));
                second.SetCurve("Prop", typeof(Transform), "m_LocalScale.x", AnimationCurve.Constant(0, 1, 2));
                unused.SetCurve("Unused", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0, 1, 0));
                original.AddLayer("Visibility");
                original.AddLayer("Size");
                var layers = original.layers;
                layers[1].defaultWeight = 1;
                original.layers = layers;
                var show = layers[0].stateMachine.AddState("Show");
                show.motion = first;
                layers[0].stateMachine.AddState("Unreachable").motion = unused;
                var grow = layers[1].stateMachine.AddState("Grow");
                grow.motion = second;
                var load = new VFLoadContext {
                    OwnerObject = root,
                    AnimatorObject = root,
                    ObjectPaths = VRCFObjectPathCache.GetPerFrame(root)
                };
                var imported = BuildScope.Run(
                    BuildScope.Capture("Full Controller", root),
                    () => VFControllerWithVrcType.Load(original, VRCAvatarDescriptor.AnimLayerType.FX, load)
                );
                Assert.That(imported.GetLayers().All(layer => !layer.source.createdByVrcFury), Is.True);
                fx.TakeOwnershipOf(imported);
                injector.GetService<LayerToTreeService>().Apply();
                injector.GetService<TreeFlatteningService>().Optimize();
                Assert.That(fx.GetClips().Count(), Is.EqualTo(1));
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var sources = prop.GetComponent<VRCFuryDebugInfo>().animationSources;
                Assert.That(sources, Has.Length.EqualTo(2));
                Assert.That(sources.Single(s => s.state == show).clip, Is.EqualTo(first));
                Assert.That(sources.Single(s => s.state == grow).clip, Is.EqualTo(second));
                Assert.That(sources.Single(s => s.state == grow).layer, Is.EqualTo("FX / Size"));
                Assert.That(sources.Single(s => s.state == show).layer, Is.EqualTo("FX / Visibility"));
                Assert.That(sources.All(s => s.controller == original), Is.True);
                Assert.That(sources.All(s => s.componentPath == "Full Controller"), Is.True);
                Assert.That(discarded.GetComponent<VRCFuryDebugInfo>(), Is.Null);
            } finally {
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(unused);
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReportsOriginalControllerLayerStateAndClipAfterMerge(bool moveGestureToFx) {
            var root = new GameObject("Avatar");
            var original = new AnimatorController();
            var destination = new AnimatorController();
            var clip = new AnimationClip();
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer {
                        type = VRCAvatarDescriptor.AnimLayerType.FX,
                        animatorController = destination
                    },
                    new VRCAvatarDescriptor.CustomAnimLayer {
                        type = VRCAvatarDescriptor.AnimLayerType.Gesture,
                        animatorController = moveGestureToFx ? original : null
                    }
                };
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var fx = controllers.GetFx();
                var target = new GameObject("Prop");
                target.transform.parent = root.transform;
                clip.SetCurve("Prop", typeof(GameObject), "m_IsActive", AnimationCurve.Linear(0, 0, 1, 1));
                original.AddLayer("AFK");
                var state = original.layers[0].stateMachine.AddState("Collision");
                state.motion = clip;
                if (moveGestureToFx) {
                    injector.GetService<FixMasksService>().FixGestureFxConflict();
                    Assert.That(fx.GetLayers().Any(l => l.name == "AFK"), Is.True);
                } else {
                    var load = new VFLoadContext {
                        OwnerObject = root,
                        AnimatorObject = root,
                        ObjectPaths = VRCFObjectPathCache.GetPerFrame(root)
                    };
                    var imported = VFControllerWithVrcType.Load(original, VRCAvatarDescriptor.AnimLayerType.FX, load);
                    fx.TakeOwnershipOf(imported);
                }
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var source = target.asVf().GetComponent<VRCFuryDebugInfo>().animationSources.Single();
                Assert.That(source.layer, Is.EqualTo(moveGestureToFx ? "Gesture / AFK" : "FX / AFK"));
                Assert.That(source.controller, Is.EqualTo(original));
                Assert.That(source.state, Is.EqualTo(state));
                Assert.That(source.clip, Is.EqualTo(clip));
                Assert.That(source.property, Is.EqualTo("GameObject / m_IsActive"));
            } finally {
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(destination);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void GroupsGeneratedLayersByComponentOnInactiveTarget() {
            var root = new GameObject("Avatar");
            GameObject copy = null;
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX }
                };
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var controllers = injector.GetService<ControllersService>();
                controllers.ClearCache(applyBaseMask: false);
                var fx = controllers.GetFx();
                var hoodie = new GameObject("Hoodie");
                hoodie.transform.parent = root.transform;
                hoodie.SetActive(false);
                var on = VFClip.Create("On");
                on.SetEnabled(hoodie, true);
                var off = VFClip.Create("Off");
                off.SetEnabled(hoodie, false);
                BuildScope.Run("Closet", root, () => {
                    var layer = fx.NewLayer("Closet/Hoodie");
                    layer.NewState("On").WithAnimation(on);
                    layer.NewState("Off").WithAnimation(off);
                    fx.NewLayer("Outfit").NewState("Winter").WithAnimation(on);
                });
                BuildScope.Run("Other toggle", root, () => fx.NewLayer("Other").NewState("On").WithAnimation(on));

                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                Assert.That(hoodie.asVf().GetComponent<VRCFuryDebugInfo>(), Is.Null);
                fx.GetLayer(0).Remove();
                report.AttachDebugComponents();
                copy = Object.Instantiate(root);
                var debug = copy.asVf().GetComponentsInSelfAndChildren<VRCFuryDebugInfo>().Single();
                Assert.That(debug.owner().name, Is.EqualTo("Hoodie"));
                Assert.That(debug.animationSources.All(s => s.owner == copy), Is.True);
                Assert.That(debug.animationSources, Has.Length.EqualTo(2));
                Assert.That(debug.animationSources.Select(s => s.property).Distinct().Count(), Is.EqualTo(1));
                Assert.That(
                    debug.animationSources.Select(s => s.componentPath),
                    Is.EquivalentTo(new[] { "Closet", "Other toggle" })
                );
                foreach (var source in debug.animationSources) {
                    Assert.That(source.layer, Is.Null.Or.Empty);
                    Assert.That(source.state, Is.Null);
                    Assert.That(source.clip, Is.Null);
                }
                Assert.That(hoodie.activeSelf, Is.False);
            } finally {
                if (copy != null) Object.DestroyImmediate(copy);
                Object.DestroyImmediate(root);
            }
        }
    }
}
