using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using VF.Builder;
using VF.Exceptions;
using VF.Feature.Base;
using VF.Hooks;
using VF.Injector;
using VF.Model;
using VF.Utils;
using VF.Utils.Controller;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;
using AnimationSource = VF.Model.VRCFuryDebugInfo.AnimationSource;
using Bone = UnityEngine.HumanBodyBones;
using Part = UnityEngine.AvatarMaskBodyPart;
using PropertyChange = VF.Model.VRCFuryDebugInfo.PropertyChange;

namespace VF.Service {
    [VFService]
    internal class AnimationBindingReportService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly ValidateBindingsService validation;
        [VFAutowired] private readonly AvatarBindingStateService bindingState;
        [VFAutowired] private readonly FixWriteDefaultsService writeDefaults;
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly VRCFArmatureCache armature;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly VRCFuryInjector injector;

        private readonly List<(VFGameObject target, AnimationSource[] sources, PropertyChange[] changes)> pending = new();

        /**
         * Capture the original bindings during validation, but wait until after optimization to
         * expose their asset references. AAO deep-clones a controller per referencing component.
         */
        [FeatureBuilderAction(FeatureOrder.Validation, 1)]
        public void CollectAnimationSources() {
            if (IsActuallyUploadingHook.Get()) return;
            var sources = new VFMultimapSet<VFGameObject, AnimationSource>();
            // Show direct drivers before the expanded controller trees push them out of view.
            CollectDrivers(sources);
            var validOnAvatar = validation.ForUnchangingHierarchy(avatarObject);
            Dictionary<string, (VFGameObject target, Part part)> humanoidTargets = null;
            foreach (var controller in controllers.GetAllUsedControllers()) {
                foreach (var layer in controller.GetLayers()) {
                    if (layer == writeDefaults.GetDefaultLayer()) continue;
                    Collect(layer, validOnAvatar);
                }
            }
            foreach (var (owner, controller) in injector.GetService<AnimatorHolderService>().GetSubControllers()) {
                if (!owner.IsSameOrChildOf(avatarObject)) continue;
                var validOnChild = validation.ForUnchangingHierarchy(owner);
                foreach (var layer in controller.GetLayers()) Collect(layer, validOnChild, owner);
            }
            foreach (var obj in sources.GetKeys().Union(bindingState.changes.GetKeys())) {
                if (obj == null) continue;
                pending.Add((
                    obj,
                    sources.TryGetValue(obj, out var animations) ? animations.ToArray() : null,
                    bindingState.changes.TryGetValue(obj, out var changes) ? changes.ToArray() : null
                ));
            }
            bindingState.changes.Clear();

            AnimationSource LayerSource(VFLayer layer, VFGameObject subAnimator) {
                var origin = layer.source;
                var source = new AnimationSource {
                    owner = subAnimator ?? origin.scope?.Owner ?? avatarObject,
                    componentPath = subAnimator == null
                        ? origin.scope?.OwnerDescription
                        : Tr("vrcfAnimationDebugInfo.on", nameof(Animator), subAnimator.GetDebugPath())
                };
                if (origin.controller != null) {
                    source.controller = origin.controller;
                    source.layer = origin.playableLayer == null ? origin.name : $"{origin.playableLayer} / {origin.name}";
                }
                return source;
            }

            void Collect(VFLayer layer, Func<VFBinding, bool> valid, VFGameObject subAnimator = null) {
                var entry = LayerSource(layer, subAnimator);
                var bindingRoot = subAnimator ?? avatarObject;

                VFGameObject ResolveTarget(VFBinding binding, string property, VFState originalState) {
                    if (subAnimator != null || binding.GetPropType() != EditorCurveBindingType.Muscle) {
                        return binding.target;
                    }
                    humanoidTargets ??= GetHumanoidTargets();
                    if (!humanoidTargets.TryGetValue(property, out var muscle)
                        && !humanoidTargets.TryGetValue(VFBinding.MuscleName(property), out muscle)) return null;
                    var mask = (originalState?.layer ?? layer).mask;
                    return mask?.GetHumanoidBodyPartActive(muscle.part) == false ? null : muscle.target;
                }

                void CollectBehaviours(VFBehaviourContainer behaviours) {
                    foreach (var behaviour in behaviours) {
                        var target = behaviour.GetObjectPathTarget();
                        if (target == null || !target.IsSameOrChildOf(bindingRoot)) continue;
                        var source = entry;
                        source.property = behaviour.Read<StateMachineBehaviour>().GetType().Name;
                        sources.Put(target, source);
                    }
                }

                foreach (var machine in layer.allStateMachines) CollectBehaviours(machine.behaviours);
                foreach (var state in layer.allStates) {
                    if (entry.controller != null) entry.state = state.GetSourceAsset();
                    CollectBehaviours(state.behaviours);
                    foreach (var clip in new AnimatorIterator.Clips().From(state)) {
                        foreach (var (binding, curve) in clip.curveEntries) {
                            var property = GroupChannels(binding.propertyName);
                            var target = ResolveTarget(binding, property, curve.state);
                            if (target == null || !valid(binding)) continue;
                            if (binding.type == typeof(Transform)
                                && layer.mask?.AllowsTransform(target, bindingRoot) == false) continue;
                            var source = curve.state == null ? entry : LayerSource(curve.state.layer, subAnimator);
                            if (source.controller != null) {
                                if (curve.state != null) source.state = curve.state.GetSourceAsset();
                                source.clip = curve.clip;
                            } else if (curve.scope?.Owner != null) {
                                source.owner = curve.scope.Owner;
                                source.componentPath = curve.scope.OwnerDescription;
                            }
                            source.property = $"{binding.type.Name} / {property}";
                            sources.Put(target, source);
                        }
                    }
                }
            }
        }

        public void AttachDebugComponents() {
            foreach (var (target, sources, changes) in pending) {
                if (target == null) continue;
                var debug = target.AddComponent<VRCFuryDebugInfo>();
                debug.animationSources = sources;
                debug.propertyChanges = changes;
            }
            pending.Clear();
        }

        /** Record direct runtime writers, excluding inputs such as constraint sources and contact roots. */
        private void CollectDrivers(VFMultimapSet<VFGameObject, AnimationSource> sources) {
            var labels = new Dictionary<UnityEngine.Component, string>();
            void Add(VFGameObject target, UnityEngine.Component driver, string property = null) {
                if (target == null || !target.IsSameOrChildOf(avatarObject)) return;
                var owner = driver.owner();
                if (driver != avatar && !labels.ContainsKey(driver)) {
                    labels[driver] = Tr("vrcfAnimationDebugInfo.on", driver.GetType().Name, owner.GetDebugPath());
                }
                sources.Put(
                    target,
                    new AnimationSource {
                        owner = owner,
                        componentPath = labels.GetValueOrDefault(driver),
                        property = property
                    }
                );
            }

            foreach (var group in avatarObject.GetConstraintsByTarget()) {
                foreach (var constraint in group) Add(group.Key, constraint.GetComponent());
            }

            ExceptionWithCause PhysBoneError(VRCPhysBoneBase pb, Exception e) => new(
                Tr("vfGameObject.failedToCheckRoot", pb.GetType().Name, pb.owner().GetDebugPath()),
                e
            );

            VFGameObject GetRoot(VRCPhysBoneBase pb) {
                try {
                    return pb.GetRootTransform();
                } catch (Exception e) {
                    throw PhysBoneError(pb, e);
                }
            }

            var physbones = avatarObject.GetComponentsInSelfAndChildren<VRCPhysBoneBase>()
                .Select(pb => (pb, root: GetRoot(pb))).ToArray();
#if VRCSDK_HAS_IGNORE_OTHER_PHYSBONES
            var roots = physbones.Select(pair => pair.root).ToHashSet();
#endif
            foreach (var (pb, root) in physbones) {
                try {
                    if (root == null || !root.IsSameOrChildOf(avatarObject)) continue;
                    bool Included(VFGameObject child) {
#if VRCSDK_HAS_IGNORE_OTHER_PHYSBONES
                        if (pb.ignoreOtherPhysBones && roots.Contains(child)) return false;
#endif
                        return !pb.ignoreTransforms.Contains(child);
                    }
                    void Visit(VFGameObject bone) {
                        var children = bone.Children().Where(Included).ToArray();
                        if (bone != root || pb.multiChildType != VRCPhysBoneBase.MultiChildType.Ignore || children.Length <= 1) {
                            Add(bone, pb);
                        }
                        foreach (var child in children) Visit(child);
                    }
                    if (!pb.ignoreTransforms.Contains(root)) Visit(root);
                } catch (Exception e) {
                    throw PhysBoneError(pb, e);
                }
            }

#if VRCSDK_HAS_MATERIAL_CONTACTS
            foreach (var receiver in avatarObject.GetComponentsInSelfAndChildren<ContactReceiver>()) {
                if (!receiver.writeToMaterials || receiver.shaderTargetRenderers == null) continue;
                foreach (var renderer in receiver.shaderTargetRenderers.Take(ContactReceiver.SHADER_MAX_UPDATED_RENDERERS)) {
                    if (renderer == null) continue;
                    Add(renderer.owner(), receiver, receiver.ShaderPropertyNameTransforms);
                    Add(renderer.owner(), receiver, receiver.ShaderPropertyNameData);
                }
            }
#endif
#if VRCSDK_HAS_VRCRAYCAST
            foreach (var ray in avatarObject.GetComponentsInSelfAndChildren<VRCRaycast>()) {
                Add(ray.ResultTransform, ray);
            }
#endif
#if VRCSDK_HAS_HEAD_CHOP
            foreach (var chop in avatarObject.GetComponentsInSelfAndChildren<VRCHeadChop>()) {
                if (chop.targetBones == null) continue;
                foreach (var bone in chop.targetBones) Add(bone?.transform, chop);
            }
#endif
            foreach (var (skin, names) in injector.GetService<SeparateDescriptorBlendshapesService>().GetDescriptorShapes()) {
                foreach (var name in names) {
                    if (skin.HasBlendshape(name)) Add(skin.owner(), avatar, $"SkinnedMeshRenderer / blendShape.{name}");
                }
            }
            if (avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.JawFlapBone) {
                Add(avatar.lipSyncJawBone, avatar, nameof(avatar.lipSyncJawBone));
            }
            if (!avatar.enableEyeLook) return;
            var eyes = avatar.customEyeLookSettings;
#if VRCSDK_HAS_FACE_TRACKING
            if (eyes.eyeGazeMode != VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.FaceTracking)
#endif
            {
                Add(eyes.leftEye, avatar, nameof(eyes.leftEye));
                Add(eyes.rightEye, avatar, nameof(eyes.rightEye));
            }
            if (eyes.eyelidType == VRCAvatarDescriptor.EyelidType.Bones) {
                Add(eyes.upperLeftEyelid, avatar, nameof(eyes.upperLeftEyelid));
                Add(eyes.upperRightEyelid, avatar, nameof(eyes.upperRightEyelid));
                Add(eyes.lowerLeftEyelid, avatar, nameof(eyes.lowerLeftEyelid));
                Add(eyes.lowerRightEyelid, avatar, nameof(eyes.lowerRightEyelid));
            }
        }

        /** Animator curves have no object path. Resolve muscles and IK goals against the avatar's mapped bones. */
        private Dictionary<string, (VFGameObject target, Part part)> GetHumanoidTargets() {
            var targets = new Dictionary<string, (VFGameObject, Part)>();
            var bones = armature.GetAllBones();
            var muscles = HumanTrait.MuscleName;
            for (var i = 0; i < muscles.Length; i++) {
                var bone = (Bone)HumanTrait.BoneFromMuscle(i);
                if (bones.TryGetValue(bone, out var obj)) targets[muscles[i]] = (obj, BodyPart(bone));
            }
            foreach (var (bone, obj) in bones) {
                targets[bone + "TDOF"] = (obj, BodyPart(bone));
            }
            Goal(Bone.Hips, "Root", Part.Root);
            Goal(Bone.LeftHand, "LeftHand", Part.LeftHandIK);
            Goal(Bone.RightHand, "RightHand", Part.RightHandIK);
            Goal(Bone.LeftFoot, "LeftFoot", Part.LeftFootIK);
            Goal(Bone.RightFoot, "RightFoot", Part.RightFootIK);
            targets["MotionT"] = targets["MotionQ"] = (avatarObject, Part.Root);
            return targets;

            void Goal(Bone bone, string name, Part part) {
                if (bones.TryGetValue(bone, out var obj)) targets[name + "T"] = targets[name + "Q"] = (obj, part);
            }
        }

        private static Part BodyPart(Bone bone) {
            if (bone >= Bone.LeftThumbProximal && bone <= Bone.LeftLittleDistal) return Part.LeftFingers;
            if (bone >= Bone.RightThumbProximal && bone <= Bone.RightLittleDistal) return Part.RightFingers;
            return bone switch {
                Bone.Neck or Bone.Head or Bone.Jaw or Bone.LeftEye or Bone.RightEye => Part.Head,
                Bone.LeftShoulder or Bone.LeftUpperArm or Bone.LeftLowerArm or Bone.LeftHand => Part.LeftArm,
                Bone.RightShoulder or Bone.RightUpperArm or Bone.RightLowerArm or Bone.RightHand => Part.RightArm,
                Bone.LeftUpperLeg or Bone.LeftLowerLeg or Bone.LeftFoot or Bone.LeftToes => Part.LeftLeg,
                Bone.RightUpperLeg or Bone.RightLowerLeg or Bone.RightFoot or Bone.RightToes => Part.RightLeg,
                _ => Part.Body
            };
        }

        internal static string GroupChannels(string property) {
            if (property.Length <= 2 || property[^2] != '.' || !"xyzwrgba".Contains(property[^1])) return property;
            if (property.StartsWith("blendShape.", StringComparison.Ordinal)) return property;
            return property[..^2];
        }

        private readonly Dictionary<(Motion source, string generatedName), HashSet<string>> changesByClip = new();

        public void AddChange(VFClip clip, string change) {
            var source = clip.GetSourceAsset();
            var key = (source, generatedName: source == null ? clip.name : null);
            changesByClip.GetOrCreate(key, () => new HashSet<string>()).Add(change);
        }

        public void WriteTo(WorkLogService workLog) {
            if (changesByClip.Count == 0) return;
            var clips = changesByClip.Select(pair => (
                name: pair.Key.source?.GetPathAndName() ?? pair.Key.generatedName,
                changes: pair.Value
            ));
            var report = new StringBuilder();
            foreach (var clip in clips.OrderBy(clip => clip.name, StringComparer.Ordinal)) {
                if (report.Length > 0) report.Append('\n');
                report.Append("* ").Append(clip.name);
                foreach (var change in clip.changes.OrderBy(change => change, StringComparer.Ordinal)) {
                    report.Append("\n  - ").Append(change);
                }
            }
            workLog.AddSection(Tr("animationBindingReportService.animationBindingChanges"), report.ToString());
            changesByClip.Clear();
        }
    }
}
