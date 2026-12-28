using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using VF.Builder;
using VF.Exceptions;
using VF.Feature;
using VF.Feature.Base;
using VF.Hooks;
using VF.Injector;
using VF.Model;
using VF.Model.Feature;
using VF.Utils;
using VRC.SDK3.Dynamics.PhysBone.Components;
using Random = System.Random;

namespace VF.Service {
    [VFService]
    internal class ArmatureLinkService {
        [VFAutowired] private readonly ObjectMoveService mover;
        [VFAutowired] private readonly FindAnimatedTransformsService findAnimatedTransformsService;
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VRCFObjectPathCache objectPaths;
        [VFAutowired] private readonly VRCFArmatureCache armatureCache;
        [VFAutowired] private readonly WorkLogService workLog;

        [FeatureBuilderAction(FeatureOrder.ArmatureLinkForceMergedNames)]
        public void ApplyForceMergedNamesEarly() {
            var appliedAny = false;
            var report = new List<string>();
            foreach (var builder in globals.allBuildersInRun.OfType<ArmatureLinkBuilder>()) {
                var model = builder.model;
                if (!IsForceMergedNameLink(model)) continue;

                BuildScope.Run(globals.DescribeFeature(builder), builder.featureBaseObject, () => {
                    var propBone = model.propBone.asVf();
                    if (propBone == null) return;
                    // GetPath throws for a source outside the avatar before we can move or rename it.
                    propBone.GetPath(avatarObject);
                    var exists = avatarObject.Find(model.forceMergedName);
                    if (exists != null && exists != propBone) {
                        throw new Exception(
                            Tr(
                                "armatureLinkService.armatureLinkWasAsked",
                                exists.GetPath(avatarObject)
                            ));
                    }
                    if (propBone.parent != avatarObject || propBone.name != model.forceMergedName) {
                        var source = propBone.GetPath(avatarObject, true);
                        mover.Move(propBone, avatarObject, model.forceMergedName);
                        report.Add(Tr(
                            "armatureLinkService.movedToUsingThe",
                            source,
                            propBone.GetPath(avatarObject, true)
                        ));
                        appliedAny = true;
                    }
                });
            }
            if (appliedAny) {
                objectPaths.Capture();
                workLog.AddSection(Tr("armatureLinkService.armatureLinkForcedNames"), report.Join('\n'));
            }
        }

        [FeatureBuilderAction(FeatureOrder.ArmatureLink)]
        public void Apply() {
            var builders = globals.allBuildersInRun
                .OfType<ArmatureLinkBuilder>()
                .Where(builder => !IsForceMergedNameLink(builder.model))
                .ToList();
            if (builders.Count == 0) return;

            var saveDebugInfo = !IsActuallyUploadingHook.Get();
            var anim = findAnimatedTransformsService.Find(saveDebugInfo);
            var avatarHumanoidBones = armatureCache.GetAllBones().Values.ToImmutableHashSet();

            var doNotReparent = new HashSet<VFGameObject>();
            // We still reparent scale-animated things, because some users take advantage of this to "scale to 0" every bone
            doNotReparent.UnionWith(anim.positionIsAnimated.Children());
            doNotReparent.UnionWith(anim.rotationIsAnimated.Children());
            doNotReparent.UnionWith(anim.physboneRoot.Children()); // Physbone roots are the same as rotation being animated
            doNotReparent.UnionWith(anim.physboneChild); // Physbone children can't be reparented, because they must remain as children of the physbone root

            var pruneCheck = new HashSet<VFGameObject>();
            
            var toggleSources = new Dictionary<VFGameObject, VFGameObject>();
            var skins = new Lazy<SkinRewriter>(() => new SkinRewriter(avatarObject));
            var physbones = new Lazy<VRCPhysBone[]>(avatarObject.GetComponentsInUploadRoot<VRCPhysBone>);
            var constraintsByTarget = new Lazy<ILookup<VFGameObject, VFConstraint>>(avatarObject.GetConstraintsByTarget);

            var report = new List<string>();
            foreach (var builder in builders) {
                BuildScope.Run(globals.DescribeFeature(builder), builder.featureBaseObject, () => {
                    ApplyOne(
                        builder.model,
                        avatarObject,
                        saveDebugInfo,
                        avatarHumanoidBones,
                        anim,
                        doNotReparent,
                        mover,
                        pruneCheck,
                        toggleSources,
                        skins,
                        physbones,
                        objectPaths,
                        armatureCache,
                        constraintsByTarget,
                        report
                    );
                });
            }
            if (report.Count > 0) workLog.AddSection(Tr("armatureLinkService.armatureLinkReport"), report.Join('\n'));

            // Clean up objects that don't need to exist anymore
            // (this should happen before toggle rewrites, so we don't have to add toggles for a ton of things that won't exist anymore)
            if (pruneCheck.Count == 0) return;
            var usedReasons = saveDebugInfo ? new VFMultimapSet<VFGameObject, string>() : null;
            var usedObjects = GetUsedObjects(avatarObject, usedReasons);
            var attachDebugInfoTo = new HashSet<VFGameObject>();
            var unused = new List<VFGameObject>();
            foreach (var obj in pruneCheck) {
                if (obj == null) continue;
                if (!usedObjects.Contains(obj)) unused.Add(obj);
                else if (saveDebugInfo) attachDebugInfoTo.UnionWith(obj.GetSelfAndAllChildren());
            }
            VFGameObject.DestroyAll(unused);

            // Rewrite animations that turn off parents
            var toggleTargets = toggleSources.Where(pair => pair.Key != null).ToLookup(pair => pair.Value, pair => pair.Key);
            if (toggleTargets.Count > 0) {
                foreach (var clip in controllers.GetAllUsedControllers().SelectMany(c => c.GetClips())) {
                    foreach (var binding in clip.GetFloatBindings()) {
                        if (binding.type != typeof(GameObject) || binding.target == null) continue;
                        foreach (var other in toggleTargets[binding.target]) {
                            var b = binding.WithTarget(other);
                            clip.SetEntry(b, clip.curveEntries[binding]);
                        }
                    }
                }
            }

            if (saveDebugInfo) {
                foreach (var obj in attachDebugInfoTo) {
                    if (obj == null) continue;
                    if (usedReasons.ContainsKey(obj)) {
                        var debugInfo = obj.AddComponent<VRCFuryDebugInfo>();
                        debugInfo.debugInfo =
                            Tr("armatureLinkService.vrcfuryArmatureLinkDid");
                        debugInfo.debugInfo += usedReasons.Get(obj).OrderBy(a => a).Join('\n');
                    }
                }
            }
        }

        private static void ApplyOne(
            ArmatureLink model,
            VFGameObject avatarObject,
            bool saveDebugInfo,
            ISet<VFGameObject> avatarHumanoidBones,
            FindAnimatedTransformsService.AnimatedTransforms anim,
            ISet<VFGameObject> doNotReparent,
            ObjectMoveService mover,
            ISet<VFGameObject> pruneCheck,
            Dictionary<VFGameObject, VFGameObject> toggleSources,
            Lazy<SkinRewriter> skins,
            Lazy<VRCPhysBone[]> physbones,
            VRCFObjectPathCache objectPaths,
            VRCFArmatureCache armatureCache,
            Lazy<ILookup<VFGameObject, VFConstraint>> constraintsByTarget,
            List<string> report
        ) {
            if (model.onlyIf != null && !model.onlyIf.Invoke()) return;

            if (model.propBone == null) {
                // Debug.LogWarning("Root bone is null on armature link.");
                return;
            }

            var links = GetLinks(model, avatarObject, objectPaths, armatureCache);
            if (links == null) {
                return;
            }

            report.Add($"* {links.propMain.GetPath(avatarObject, true)} → {links.avatarMain.GetPath(avatarObject, true)}");
            foreach (var (child, parent) in links.unmergedChildren) {
                report.Add(Tr(
                    "armatureLinkService.noMatchingChildFor",
                    child.GetPath(avatarObject, true),
                    parent.GetPath(avatarObject, true)
                ));
            }

            var (_, _, scalingFactor) = GetScalingFactor(model, links);

            var rootName = skins.Value.GetRootName(links.propMain);

            var didNotReparent = new HashSet<VFGameObject>();

            // Move over all the old components / children from the old location to a new child
            foreach (var (propBone, avatarBone) in links.mergeBones) {
                var debugInfo = saveDebugInfo ? propBone.AddComponent<VRCFuryDebugInfo>() : null;
                void AddDebugInfo(string text) {
                    if (debugInfo != null) debugInfo.debugInfo += text + "\n\n";
                }
                if (saveDebugInfo) {
                    AddDebugInfo(Tr(
                        "armatureLinkService.vrcfuryArmatureLinkDebug",
                        links.propMain.GetPath(avatarObject, true),
                        links.avatarMain.GetPath(avatarObject, true),
                        propBone.GetPath(avatarObject, true),
                        avatarBone.GetPath(avatarObject, true)
                    ));
                    var animSources = anim.GetDebugSources(propBone);
                    if (animSources.Count > 0) {
                        AddDebugInfo(Tr(
                            "armatureLinkService.thisObjectIsAnimated",
                            animSources.OrderBy(a => a).Join('\n')
                        ));
                    }
                }

                bool ShouldReparent() {
                    if (propBone == links.propMain) {
                        AddDebugInfo(Tr("armatureLinkService.thisObjectWasForced2"));
                        return true;
                    }
                    if (avatarHumanoidBones.Contains(avatarBone)) {
                        AddDebugInfo(Tr("armatureLinkService.thisObjectWasForced"));
                        return true;
                    }
                    if (doNotReparent.Contains(propBone)) {
                        AddDebugInfo(Tr("armatureLinkService.thisObjectWasNot"));
                        didNotReparent.Add(propBone);
                        return false;
                    }
                    if (propBone.GetSelfAndAllParents().Any(parent => didNotReparent.Contains(parent))) {
                        AddDebugInfo(Tr("armatureLinkService.thisObjectWasNot"));
                        return false;
                    }
                    return true;
                }
                bool ShouldReuseBone() {
                    if (anim.positionIsAnimated.Contains(propBone)) return false;
                    if (anim.rotationIsAnimated.Contains(propBone)) return false;
                    if (anim.scaleIsAnimated.Contains(propBone)) return false;
                    if (anim.physboneRoot.Contains(propBone)) return false;
                    if (anim.physboneChild.Contains(propBone)) return false;
                    return true;
                }

                if (!ShouldReparent()) {
                    report.Add(Tr(
                        "armatureLinkService.keptInItsOriginal",
                        propBone.GetPath(avatarObject, true)
                    ));
                    continue;
                }

                // Rip out parent constraints, since they were likely there from an old pre-vrcfury merge process
                if (model.removeParentConstraints) {
                    foreach (var c in constraintsByTarget.Value[propBone].Where(c => c.GetComponent() != null && c.IsParent())) {
                        c.Destroy();
                        AddDebugInfo(
                            Tr("armatureLinkService.anExistingParentConstraint"));
                    }
                }

                var animatedParents = new List<VFGameObject>();
                {
                    var o = propBone.parent;
                    var parents = new List<VFGameObject>();
                    while (o != null && o != avatarObject && !avatarBone.IsSameOrChildOf(o)) {
                        parents.Add(o);
                        o = o.parent;
                    }
                    parents.Reverse();
                    foreach (var parent in parents) {
                        if (anim.activated.Contains(parent) || !parent.active || toggleSources.ContainsKey(parent)) {
                            animatedParents.Add(parent);
                        }
                    }
                }

                // Move it on over

                if (model.alignPosition) {
                    propBone.worldPosition = avatarBone.worldPosition;
                    AddDebugInfo(Tr("armatureLinkService.alignedToParentPosition"));
                }
                if (model.alignRotation) {
                    propBone.worldRotation = avatarBone.worldRotation;
                    AddDebugInfo(Tr("armatureLinkService.alignedToParentRotation"));
                }
                if (model.forceOneWorldScale) {
                    propBone.worldScale = Vector3.one;
                    AddDebugInfo(Tr("armatureLinkService.forcedToWorldScale"));
                } else if (model.alignScale) {
                    propBone.worldScale = avatarBone.worldScale * scalingFactor;
                    AddDebugInfo(Tr("armatureLinkService.alignedToParentScale", scalingFactor));
                }

                var newName = $"[VF{new Random().Next(100,999)}] {propBone.name}";
                if (propBone.name != rootName) newName += $" from {rootName}";
                var current = GameObjects.Create(
                    newName,
                    avatarBone,
                    useTransformFrom: propBone.parent,
                    removeFromPhysbones: false
                );
                PhysboneUtils.RemoveFromPhysbones(current, physbones.Value);
                pruneCheck.Add(current);

                foreach (var parent in animatedParents) {
                    // If this animated parent come from a toggle created during another armature link,
                    // We have to follow the link back to find the original toggle source
                    if (!toggleSources.TryGetValue(parent, out var original)) original = parent;
                    current = GameObjects.Create($"Toggle From {original.name}", current, removeFromPhysbones: false);
                    current.active = original.active;
                    toggleSources.Add(current, original);
                    AddDebugInfo(Tr("armatureLinkService.aToggleWrapperObject", original.name));
                }

                // The new branch was already excluded when its outer wrapper was created.
                mover.Move(propBone, current, "Original Object", removeFromPhysbones: false);

                if (ShouldReuseBone()) {
                    skins.Value.Rewrite(propBone, avatarBone);
                }
            }
        }

        private bool IsForceMergedNameLink(ArmatureLink model) {
            if (model.recursive) return false;
            if (string.IsNullOrWhiteSpace(model.forceMergedName)) return false;
            if (model.linkTo.Count == 0) return false;
            var linkTo = model.linkTo.First();
            if (linkTo.useBone) return false;
            if (linkTo.useObj && linkTo.obj != avatarObject) return false;
            if (!string.IsNullOrWhiteSpace(linkTo.offset)) return false;
            return true;
        }

        internal sealed class SkinRewriter {
            private readonly VFGameObject avatar;
            private readonly VFMultimapSet<Transform, SkinnedMeshRenderer> skinsByBone = new();
            private readonly HashSet<Transform> roots = new();

            internal SkinRewriter(VFGameObject avatar) {
                this.avatar = avatar;
                foreach (var skin in avatar.GetComponentsInSelfAndChildren<SkinnedMeshRenderer>()) {
                    var root = skin.rootBone;
                    if (root != null) roots.Add(root);
                    foreach (var bone in skin.bones) {
                        if (bone != null) skinsByBone.Put(bone, skin);
                    }
                }
            }

            internal string GetRootName(VFGameObject bone) {
                for (; bone != null; bone = bone.parent) {
                    if (roots.Contains(bone) || skinsByBone.Get(bone).Count > 0) continue;
                    if (bone.name.Trim().Equals("armature", StringComparison.OrdinalIgnoreCase)) continue;
                    return bone.name;
                }
                return "Unknown";
            }

            internal void Rewrite(VFGameObject fromBone, VFGameObject toBone) {
                var from = (Transform)fromBone;
                var to = (Transform)toBone;
                var affected = skinsByBone.Get(from);
                // Retain hierarchy order when several affected renderers can share a mutable mesh.
                IEnumerable<SkinnedMeshRenderer> skins = affected.Count <= 1
                    ? affected
                    : avatar.GetComponentsInSelfAndChildren<SkinnedMeshRenderer>().Where(affected.Contains);
                foreach (var skin in skins) {
                    var bones = skin.bones;
                    var mesh = skin.GetMutableMesh(reason: null);
                    if (mesh != null) {
                        var bindposes = mesh.bindposes;
                        if (bindposes.Length > bones.Length) Array.Resize(ref bindposes, bones.Length);
                        var transform = to.worldToLocalMatrix * from.localToWorldMatrix;
                        for (var i = 0; i < bindposes.Length; i++) {
                            if (bones[i] == from) bindposes[i] = transform * bindposes[i];
                        }
                        mesh.bindposes = bindposes;
                        var reason = Tr("armatureLinkService.updatedBindPoses");
                        if (!mesh.GetWorkLog().Contains(reason)) mesh.WorkLog(reason);
                    }

                    for (var i = 0; i < bones.Length; i++) {
                        if (bones[i] == from) bones[i] = to;
                    }
                    skin.bones = bones;
                    skin.Dirty();
                    if (from != to) skinsByBone.Put(to, skin);
                }
                if (from != to) affected.Clear();

                // We never rewrite rootBone because of two reasons:
                // 1. It defines the origin of the bounds (which may rotate and be impossible to reproduce)
                // 2. It defines the origin for verts that are not weight painted (unusual, but really hard
                //    to fix because there is no "bind pose" for the root bone)
            }
        }

        public static (float, float, float) GetScalingFactor(ArmatureLink model, Links links) {
            var avatarMainScale = Math.Abs(links.avatarMain.worldScale.x);
            var propMainScale = Math.Abs(links.propMain.worldScale.x);

            var scalingFactor = model.skinRewriteScalingFactor;

            if (model.autoScaleFactor) {
                if (!model.recursive) {
                    scalingFactor = 1;
                } else {
                    scalingFactor = propMainScale / avatarMainScale;
                    if (model.scalingFactorPowersOf10Only) {
                        var log = Math.Log10(scalingFactor);
                        double Mod(double a, double n) => (a % n + n) % n;
                        log = (Mod(log, 1) > 0.75) ? Math.Ceiling(log) : Math.Floor(log);
                        scalingFactor = (float)Math.Pow(10, log);
                    }
                }
            }

            return (avatarMainScale, propMainScale, scalingFactor);
        }

        public static HashSet<VFGameObject> GetUsedObjects(
            VFGameObject avatarObject,
            VFMultimapSet<VFGameObject, string> reasons = null
        ) {
            var usedObjects = new HashSet<VFGameObject>();

            foreach (var component in avatarObject.GetComponentsInSelfAndChildren<UnityEngine.Component>()) {
                var countExistanceAsUsage = true;
                var scanInternals = true;

                if (component is Transform) {
                    countExistanceAsUsage = false;
                    scanInternals = false;
                }
                if (component is VRCFuryDebugInfo) {
                    countExistanceAsUsage = false;
                    scanInternals = false;
                }
                if (component is IConstraint) {
                    countExistanceAsUsage = false;
                }

                if (countExistanceAsUsage) {
                    var owner = component.owner();
                    usedObjects.Add(owner);
                    reasons?.Put(owner, Tr("armatureLinkService.containsComponent", component.GetType().Name));
                }

                if (scanInternals) {
                    string location = null;
                    using var serialized = new SerializedObject(component);
                    foreach (var prop in serialized.IterateFast(SerializedPropertyType.ObjectReference)) {
                        var value = prop.objectReferenceValue;
                        VFGameObject target;
                        if (value is Transform t) target = t;
                        else if (value is GameObject g) target = g;
                        else continue;
                        if (target == null || (reasons == null && usedObjects.Contains(target))) continue;
                        if (!target.IsSameOrChildOf(avatarObject)) continue;
                        var path = prop.propertyPath;
                        if (path.StartsWith("ignoreTransforms.Array", StringComparison.Ordinal)) {
                            // TODO: If we remove objects that are in these physbone ignoreTransforms arrays, we should
                            // probably also remove them from the array instead of just leaving it null
                            continue;
                        }
                        usedObjects.Add(target);
                        if (reasons != null) {
                            location ??= Tr(
                                "armatureLinkService.inOn",
                                component.GetType().Name,
                                component.owner().GetPath(avatarObject, true)
                            );
                            reasons.Put(target, path + location);
                        }
                    }
                }
            }

            var visitedParents = new HashSet<VFGameObject>();
            foreach (var used in usedObjects.ToArray()) {
                if (used == avatarObject) continue;
                for (var parent = used.parent; parent != null; parent = parent.parent) {
                    // Shared ancestors already have this reason, along with all their parents.
                    if (!visitedParents.Add(parent)) break;
                    usedObjects.Add(parent);
                    reasons?.Put(parent, Tr("armatureLinkService.aChildObjectIs"));
                    if (parent == avatarObject) break;
                }
            }

            return usedObjects;
        }

        public class Links {
            // These are stacks, because it's convenient, and we want to iterate over them in reverse order anyways
            // because when operating on the vrc clone, we delete game objects as we process them, and we want to
            // delete the children first.

            public VFGameObject propMain;
            public VFGameObject avatarMain;
            public ISet<String> hacksUsed = new HashSet<string>();
            
            // left=bone in prop | right=bone in avatar
            public readonly Stack<(VFGameObject, VFGameObject)> mergeBones
                = new Stack<(VFGameObject, VFGameObject)>();
            
            // left=object to move | right=new parent
            public readonly Stack<(VFGameObject, VFGameObject)> unmergedChildren
                = new Stack<(VFGameObject, VFGameObject)>();
        }

        public static VFGameObject GetProbableParent(
            ArmatureLink model,
            VFGameObject avatarObject,
            VFGameObject obj,
            VRCFObjectPathCache objectPaths,
            VRCFArmatureCache armatureCache
        ) {
            try {
                var linkFrom = model.propBone;
                if (linkFrom == null || !obj.IsSameOrChildOf(linkFrom)) return null;
                var links = GetLinks(model, avatarObject, objectPaths, armatureCache);
                return links.mergeBones
                    .Where(pair => pair.Item1 == obj)
                    .Select(pair => pair.Item2)
                    .FirstOrDefault();
            } catch (Exception) {
                return null;
            }
        }

        public static Links GetLinks(
            ArmatureLink model,
            VFGameObject avatarObject,
            VRCFObjectPathCache objectPaths,
            VRCFArmatureCache armatureCache
        ) {
            VFGameObject propBone = model.propBone;
            if (propBone == null) return null;

            foreach (var b in armatureCache.GetAllBones().Values) {
                if (b != null && b.IsSameOrChildOf(propBone)) {
                    throw new VRCFBuilderException(
                        Tr("armatureLinkService.linkFromIsPart"));
                }
            }

            if (!model.linkTo.Any()) {
                throw new Exception(Tr("armatureLinkService.linkToFieldIs"));
            }

            IEnumerable<ObjectReference> attempts = model.linkTo;
            var firstHumanoidTarget = model.linkTo.FirstOrDefault(
                to => to.useBone && string.IsNullOrWhiteSpace(to.offset)
            );
            if (firstHumanoidTarget != null) {
                attempts = attempts.Concat(
                    FallbackBoneUtils.GetFallbacks(firstHumanoidTarget.bone)
                        .Select(bone => new ObjectReference { bone = bone })
                );
            }

            Exception firstException = null;
            var avatarBone = attempts.Select(to => {
                try {
                    return to.Resolve(avatarObject, objectPaths, armatureCache);
                } catch (Exception e) {
                    firstException ??= e;
                    return null;
                }
            }).NotNull().FirstOrDefault();

            if (avatarBone == null) {
                throw firstException;
            }
            
            var removeBoneSuffix = model.removeBoneSuffix;
            if (string.IsNullOrWhiteSpace(model.removeBoneSuffix)) {
                var avatarBoneName = avatarBone.name;
                var propBoneName = propBone.name;
                if (propBoneName.Contains(avatarBoneName) && propBoneName != avatarBoneName) {
                    removeBoneSuffix = propBoneName.Replace(avatarBoneName, "");
                }
            }
            
            var links = new Links();
            links.mergeBones.Push((propBone, avatarBone));

            if (model.recursive) {
                var checkStack = new Stack<(VFGameObject, VFGameObject)>();
                checkStack.Push((propBone, avatarBone));
                while (checkStack.Count > 0) {
                    var (checkPropBone, checkAvatarBone) = checkStack.Pop();
                    foreach (var childPropBone in checkPropBone.Children()) {
                        var searchName = childPropBone.name;
                        if (!string.IsNullOrWhiteSpace(removeBoneSuffix)) {
                            searchName = searchName.Replace(removeBoneSuffix, "");
                        }
                        var childAvatarBone = objectPaths.Find(checkAvatarBone, searchName);

                        // Hack for Rexouium model, which added ChestUp bone at some point and broke a ton of old props
                        var recurseButDoNotLink = false;
                        foreach (var b in new[] { "ChestUp", "TopFut_L", "TopFut_R", "HeadGRP" }) {
                            if (childAvatarBone == null) {
                                if (childPropBone.name == b) {
                                    childAvatarBone = checkAvatarBone;
                                    links.hacksUsed.Add(Tr("armatureLinkService.clothesHaveExtraMid", b));
                                    recurseButDoNotLink = true;
                                    break;
                                }
                                childAvatarBone = objectPaths.Find(checkAvatarBone, b + "/" + searchName);
                                if (childAvatarBone != null) {
                                    links.hacksUsed.Add(Tr("armatureLinkService.avatarHasExtraMid", b));
                                    break;
                                }
                                if (checkAvatarBone.name == b) {
                                    childAvatarBone = objectPaths.Find(checkAvatarBone, "../" + searchName);
                                    if (childAvatarBone != null) {
                                        links.hacksUsed.Add(Tr("armatureLinkService.avatarHasFakeMid", b));
                                        break;
                                    }
                                }
                            }
                        }

                        if (childAvatarBone != null) {
                            if (!recurseButDoNotLink) {
                                links.mergeBones.Push((childPropBone, childAvatarBone));
                            }
                            checkStack.Push((childPropBone, childAvatarBone));
                        } else {
                            links.unmergedChildren.Push((childPropBone, checkAvatarBone));
                        }
                    }
                }
            }

            links.propMain = propBone;
            links.avatarMain = avatarBone;

            return links;
        }

    }
}
