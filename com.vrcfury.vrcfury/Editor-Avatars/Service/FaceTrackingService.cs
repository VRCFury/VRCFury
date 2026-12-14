using static VF.Localization.VFLocale;
#if VRCSDK_HAS_FACE_TRACKING
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Exceptions;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;
using FtSet = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.FaceTrackingBlendshapesSet;
using FtBehavior = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.FaceTrackingParameterBehavior;
using FtBehaviourControl = VRC.SDKBase.VRC_AnimatorFaceTrackingBlendshapesSet.BlendSet;

namespace VF.Service {
    [VFService]
    internal class FaceTrackingService {
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly WorkLogService workLog;

        internal readonly struct FtBlendshapeRef : IEquatable<FtBlendshapeRef> {
            public readonly SkinnedMeshRenderer skin;
            public readonly string name;
            public FtBlendshapeRef(SkinnedMeshRenderer skin, string name) {
                this.skin = skin;
                this.name = name;
            }
            public bool IsValid => skin != null && !string.IsNullOrEmpty(name) && skin.HasBlendshape(name);
            public bool Equals(FtBlendshapeRef other) => skin == other.skin && name == other.name;
            public override bool Equals(object obj) => obj is FtBlendshapeRef other && Equals(other);
            public override int GetHashCode() => (skin, name).GetHashCode();
        }

        internal sealed class FtBlendshapeMapping {
            public readonly HashSet<FtBlendshapeRef> targets = new HashSet<FtBlendshapeRef>();
            public string name;
            // Viseme slots follow the tracking-key slots in the internal collection.
            public int slot;
            public float multiplier = 1;
            public bool preserveName;
        }

        internal sealed class PendingFtBlendshapeSet {
            public string name;
            public float weight = 1;
            public readonly List<FtBlendshapeMapping> mappings = new List<FtBlendshapeMapping>();
        }

        internal sealed class FtMergePlan {
            public readonly Dictionary<SkinnedMeshRenderer, Dictionary<string, string>> renames = new Dictionary<SkinnedMeshRenderer, Dictionary<string, string>>();
            public readonly List<SkinnedMeshRenderer> meshes = new List<SkinnedMeshRenderer>();
            public readonly List<FtSet> sets = new List<FtSet>();
            public readonly List<FtBehavior> behaviors = new List<FtBehavior>();
            public readonly Dictionary<VRC_AnimatorFaceTrackingBlendshapesSet, List<FtBehaviourControl>> controls = new Dictionary<VRC_AnimatorFaceTrackingBlendshapesSet, List<FtBehaviourControl>>();
            public string[] legacyVisemes;
            public string legacyMouthOpenBlendshape;
            public readonly List<string> warnings = new List<string>();
        }

        private readonly List<PendingFtBlendshapeSet> sets = new List<PendingFtBlendshapeSet>();
        private readonly List<(FtBehavior settings, FtBlendshapeMapping targets)> behaviors = new List<(FtBehavior, FtBlendshapeMapping)>();
        private readonly List<(FtBlendshapeRef source, FtBlendshapeRef target)> links = new List<(FtBlendshapeRef, FtBlendshapeRef)>();
        private readonly List<SkinnedMeshRenderer> meshes = new List<SkinnedMeshRenderer>();
        private readonly Dictionary<SkinnedMeshRenderer, string> meshOwnerKeys = new();
        private bool captured;
        private (VRCAvatarDescriptor.VisemeDampenMode mode, float amount)? visemeDampening;
        private bool disableEyeBoneRotation;

        public void ConfigureRootSettings(
            IEnumerable<SkinnedMeshRenderer> skins,
            VRCAvatarDescriptor.VisemeDampenMode mode,
            float amount,
            bool disableEyeBoneRotation
        ) {
            if (!skins.Any(skin => skin != null && skin.transform.parent == avatar.transform)) return;
            visemeDampening ??= (mode, Mathf.Clamp01(amount));
            this.disableEyeBoneRotation |= disableEyeBoneRotation;
        }

        private static string NameAt(string[] names, int index) => names != null && index < names.Length ? names[index] ?? "" : "";
        private static float MultiplierAt(float[] values, int index) => values != null && index < values.Length ? values[index] : 1f;

        private static FtBlendshapeMapping Targets(string name, IEnumerable<SkinnedMeshRenderer> skins, bool preserveName = false) {
            var mapping = new FtBlendshapeMapping { name = name ?? "", preserveName = preserveName };
            if (!string.IsNullOrEmpty(name))
                mapping.targets.UnionWith(skins.Where(skin => skin != null).Select(skin => new FtBlendshapeRef(skin, name)));
            return mapping;
        }

        private PendingFtBlendshapeSet CaptureSet(FtSet settings, SkinnedMeshRenderer[] skins, bool preserveNames = false) {
            var pending = new PendingFtBlendshapeSet { name = settings.setName ?? "", weight = settings.setWeight };
            for (var slot = 0; slot < FaceTrackingUtils.FaceTrackingCount + FaceTrackingUtils.VisemeCount; slot++) {
                var visemes = slot >= FaceTrackingUtils.FaceTrackingCount;
                var index = visemes ? slot - FaceTrackingUtils.FaceTrackingCount : slot;
                var mapping = Targets(NameAt(visemes ? settings.visemeBlendshapeNames : settings.faceTrackingBlendshapeNames, index), skins, preserveNames);
                mapping.slot = slot;
                mapping.multiplier = MultiplierAt(visemes ? settings.visemeBlendshapeMultipliers : settings.faceTrackingBlendshapeMultipliers, index);
                pending.mappings.Add(mapping);
            }
            sets.Add(pending);
            return pending;
        }

        // Capture native scopes before imported meshes enter the descriptor's global mesh list.
        [FeatureBuilderAction(FeatureOrder.CaptureInitialState)]
        public void CaptureInitialState() {
            if (captured) return;
            captured = true;
            var nativeMeshes = (avatar.faceTrackingMeshes ?? Enumerable.Empty<SkinnedMeshRenderer>())
                .Where(skin => skin != null).Distinct().ToArray();
            foreach (var skin in nativeMeshes) meshOwnerKeys[skin] = "faceTrackingService.meshOwnerAvatarDescriptor";
            NormalizeDescriptor();
            if (!avatar.enableFaceTracking) return;
            meshes.AddRange(nativeMeshes);
            var scope = meshes.ToArray();
            foreach (var set in avatar.faceTrackingBlendshapesSetList ?? Enumerable.Empty<FtSet>()) {
                if (set != null) CaptureSet(set, scope, true);
            }
            foreach (var behavior in avatar.faceTrackingParameterBehaviors ?? Enumerable.Empty<FtBehavior>()) {
                if (behavior == null) continue;
                behaviors.Add((UnitySerializationUtils.CloneSerializable(behavior), Targets(behavior.targetBlendshapeName, scope, true)));
            }
        }

        private IEnumerable<VRC_AnimatorFaceTrackingBlendshapesSet> GetSetControls() =>
            controllers.GetAllUsedControllers().SelectMany(controller => controller.GetLayers())
                .SelectMany(layer => layer.allBehaviours).Select(behavior => behavior.Read<VRC_AnimatorFaceTrackingBlendshapesSet>())
                .Where(behavior => behavior?.blendSets != null);

        private HashSet<string> ReservedSetNames() => sets.Select(set => set.name)
            .Concat(behaviors.SelectMany(behavior => new[] { behavior.settings.targetBlendSetName, behavior.settings.weightBlendSetName }))
            .Concat(GetSetControls().SelectMany(behavior => behavior.blendSets)
                .Where(control => control != null).Select(control => control.blendshapesSetName))
            .Where(name => name != null).ToHashSet();

        private void EnsureEnabled() {
            CaptureInitialState();
            // The service owns the pending lists. Publish them only after planning succeeds.
            avatar.enableFaceTracking = true;
        }

        public void EnsureVisemesEnabled() {
            if (avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.JawFlapBone)
                throw new VRCFBuilderException(Tr("faceTrackingService.cannotEnableFaceTracking2"));
            var (visemeMesh, visemeNames) = FaceTrackingUtils.GetLegacyVisemes(avatar);
            var jawMesh = avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.JawFlapBlendShape ? avatar.VisemeSkinnedMesh : null;
            EnsureEnabled();
            avatar.lipSync = VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShapeFaceTracking;
            if (visemeNames.Any(name => !string.IsNullOrEmpty(name))) {
                FaceTrackingUtils.EnsureMesh(meshes, visemeMesh);
                var set = AddSet("_vrcf_upgraded_visemes");
                for (var i = 0; i < FaceTrackingUtils.VisemeCount; i++) SetMapping(set, FaceTrackingUtils.FaceTrackingCount + i, visemeMesh, visemeNames[i], 1, true);
            }
            if (jawMesh != null && !string.IsNullOrEmpty(avatar.MouthOpenBlendShapeName)) {
                FaceTrackingUtils.EnsureMesh(meshes, jawMesh);
                var behavior = new FtBehavior {
                    targetMode = VRCAvatarDescriptor.ParameterBehaviorTargetMode.ApplyToBlendshape,
                    targetBlendshapeName = avatar.MouthOpenBlendShapeName,
                    inputTrackingKeyNames = new[] { "Voice" }, inputTrackingKeys = new[] { FaceTrackingUtils.FaceTrackingCount }, inputInverted = new[] { false }
                };
                behaviors.Add((behavior, Targets(behavior.targetBlendshapeName, new[] { jawMesh }, true)));
            }
        }

        public void EnsureEyelidsEnabled() {
            if (avatar.enableEyeLook && avatar.customEyeLookSettings.eyelidType == VRCAvatarDescriptor.EyelidType.Bones)
                throw new VRCFBuilderException(Tr("faceTrackingService.cannotEnableFaceTracking"));
            var (mesh, names) = FaceTrackingUtils.GetLegacyEyelids(avatar);
            EnsureEnabled();
            if (avatar.customEyeLookSettings.eyelidType == VRCAvatarDescriptor.EyelidType.Blendshapes
                && avatar.customEyeLookSettings.eyeGazeMode == VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.BoneRotation) {
                avatar.customEyeLookSettings.eyeGazeMode = VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.Both;
            }
            avatar.enableEyeLook = true;
            avatar.customEyeLookSettings.eyelidType = VRCAvatarDescriptor.EyelidType.FaceTracking;
            if (!names.Any(name => !string.IsNullOrEmpty(name))) return;
            FaceTrackingUtils.EnsureMesh(meshes, mesh);
            var upgraded = AddSet("_vrcf_upgraded_eyelids");
            var keys = new[] {
                (VRCAvatarDescriptor.FaceTrackingKey.EyeClosedRight, VRCAvatarDescriptor.FaceTrackingKey.EyeClosedLeft),
                (VRCAvatarDescriptor.FaceTrackingKey.EyeLookUpRight, VRCAvatarDescriptor.FaceTrackingKey.EyeLookUpLeft),
                (VRCAvatarDescriptor.FaceTrackingKey.EyeLookDownRight, VRCAvatarDescriptor.FaceTrackingKey.EyeLookDownLeft)
            };
            for (var i = 0; i < keys.Length; i++) {
                if (string.IsNullOrEmpty(names[i])) continue;
                var (right, left) = keys[i];
                SetMapping(upgraded, (int)right, mesh, names[i], 1, true);
                SetMapping(upgraded, (int)left, mesh, names[i], 1, true);
            }
        }

        private void EnsureEyeGazeEnabled() {
            EnsureEnabled();
            if (avatar.enableEyeLook
                && avatar.customEyeLookSettings.eyeGazeMode != VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.BoneRotation) return;
            if (avatar.enableEyeLook && avatar.customEyeLookSettings.eyelidType == VRCAvatarDescriptor.EyelidType.Blendshapes)
                EnsureEyelidsEnabled();
            avatar.enableEyeLook = true;
            avatar.customEyeLookSettings.eyeGazeMode = VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.Both;
        }

        // Remove gated-off native data before any imports can enable those inputs.
        private void NormalizeDescriptor() {
            var eyes = avatar.customEyeLookSettings;
            if (!avatar.enableEyeLook) {
                eyes.leftEye = null;
                eyes.rightEye = null;
                eyes.eyelidType = VRCAvatarDescriptor.EyelidType.None;
                eyes.eyeGazeMode = VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.BoneRotation;
                avatar.customEyeLookSettings = eyes;
            }
            if (!avatar.enableFaceTracking) avatar.useAllTrackingKeys = false;
            var hardware = avatar.enableFaceTracking && avatar.useAllTrackingKeys;
            var visemes = avatar.enableFaceTracking && avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShapeFaceTracking;
            // Match the SDK gates: None permits blink inputs, and disabled Eye Look does not gate FT eye inputs.
            var eyelids = !avatar.enableEyeLook || eyes.eyelidType == VRCAvatarDescriptor.EyelidType.None
                || eyes.eyelidType == VRCAvatarDescriptor.EyelidType.FaceTracking;
            var gaze = !avatar.enableEyeLook || eyes.eyeGazeMode != VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.BoneRotation;
            if (!hardware || !visemes) avatar.visemeDampenMode = VRCAvatarDescriptor.VisemeDampenMode.None;
            if (!avatar.enableFaceTracking) {
                avatar.faceTrackingBlendshapesSetList = new List<FtSet>();
                avatar.faceTrackingParameterBehaviors = new List<FtBehavior>();
                return;
            }

            var firstGaze = (int)VRCAvatarDescriptor.FaceTrackingKey.EyeLookOutRight;
            var lastGaze = (int)VRCAvatarDescriptor.FaceTrackingKey.EyeLookDownLeft;
            var inactiveKeys = Enumerable.Range(0, FaceTrackingUtils.FaceTrackingCount).Where(key =>
                !hardware && !VRCAvatarDescriptor.IsBasicFaceTrackingKey(key)
                || !eyelids && (key == (int)VRCAvatarDescriptor.FaceTrackingKey.EyeClosedLeft
                    || key == (int)VRCAvatarDescriptor.FaceTrackingKey.EyeClosedRight)
                || !gaze && key >= firstGaze && key <= lastGaze).ToHashSet();
            var inactiveInputs = inactiveKeys.Select(key => ((VRCAvatarDescriptor.FaceTrackingKey)key).ToString()).ToHashSet();
            if (!visemes) inactiveInputs.UnionWith(Enumerable.Range(0, FaceTrackingUtils.VisemeCount)
                .Select(i => VRCAvatarDescriptor.GetFaceTrackingVisemeInputName((VRC_AvatarDescriptor.Viseme)i)));

            // Settings may be shared with source components; normalize copies.
            avatar.faceTrackingBlendshapesSetList = (avatar.faceTrackingBlendshapesSetList ?? Enumerable.Empty<FtSet>())
                .Where(set => set != null).Select(source => {
                    var set = UnitySerializationUtils.CloneSerializable(source);
                    foreach (var key in inactiveKeys) {
                        if (key < (set.faceTrackingBlendshapeNames?.Length ?? 0)) set.faceTrackingBlendshapeNames[key] = "";
                        if (key < (set.faceTrackingBlendshapeMultipliers?.Length ?? 0)) set.faceTrackingBlendshapeMultipliers[key] = 1;
                    }
                    if (!visemes) {
                        set.visemeBlendshapeNames = Array.Empty<string>();
                        set.visemeBlendshapeMultipliers = Array.Empty<float>();
                    }
                    return set;
                }).ToList();
            avatar.faceTrackingParameterBehaviors = (avatar.faceTrackingParameterBehaviors ?? Enumerable.Empty<FtBehavior>())
                .Where(behavior => behavior != null && !FaceTrackingUtils.UsesAnyInput(behavior, inactiveInputs)).ToList();
        }

        public void RegisterFullControllerMeshes(SkinnedMeshRenderer[] skins) {
            CaptureInitialState();
            foreach (var skin in skins) {
                if (skin == null) throw new VRCFBuilderException(Tr("faceTrackingService.fullControllerFaceTracking"));
                if (meshOwnerKeys.TryGetValue(skin, out var ownerKey))
                    throw new VRCFBuilderException(Tr(
                        "faceTrackingService.faceTrackingMeshIs",
                        skin.owner().GetDebugPath(),
                        Tr(ownerKey)
                    ));
            }
            foreach (var skin in skins) meshOwnerKeys[skin] = "faceTrackingService.meshOwnerFullController";
        }

        public PendingFtBlendshapeSet RegisterImportedSet(FtSet settings, SkinnedMeshRenderer[] skins) {
            EnsureEnabled();
            if (FaceTrackingUtils.UsesHardwareInputs(settings)) avatar.useAllTrackingKeys = true;
            if (FaceTrackingUtils.UsesVisemeInputs(settings)) EnsureVisemesEnabled();
            if (FaceTrackingUtils.UsesEyelidInputs(settings)) EnsureEyelidsEnabled();
            if (FaceTrackingUtils.UsesGazeInputs(settings)) EnsureEyeGazeEnabled();
            settings.setName = settings.setName.MakeUnique(ReservedSetNames(), FaceTrackingUtils.MaxSetNameLength);
            return CaptureSet(settings, skins);
        }

        public PendingFtBlendshapeSet AddSet(string name) {
            EnsureEnabled();
            var set = new PendingFtBlendshapeSet { name = name.MakeUnique(ReservedSetNames(), FaceTrackingUtils.MaxSetNameLength) };
            sets.Add(set);
            return set;
        }

        public void RegisterImportedBehavior(FtBehavior settings, SkinnedMeshRenderer[] skins) {
            if (settings.combineMode != VRCAvatarDescriptor.ParameterBehaviorCombineMode.Custom
                && (settings.inputTrackingKeyNames?.Length ?? 0) > FaceTrackingUtils.MaxParameterBehaviorInputs)
                throw new VRCFBuilderException(Tr(
                    "faceTrackingService.faceTrackingParameterBehaviors",
                    FaceTrackingUtils.MaxParameterBehaviorInputs
                ));
            EnsureEnabled();
            if (FaceTrackingUtils.UsesHardwareInputs(settings)) avatar.useAllTrackingKeys = true;
            if (FaceTrackingUtils.UsesVisemeInputs(settings)) EnsureVisemesEnabled();
            if (FaceTrackingUtils.UsesEyelidInputs(settings)) EnsureEyelidsEnabled();
            if (FaceTrackingUtils.UsesGazeInputs(settings)) EnsureEyeGazeEnabled();
            behaviors.Add((settings, Targets(settings.targetBlendshapeName, skins)));
        }

        public void SetVisemeMapping(PendingFtBlendshapeSet set, int index, SkinnedMeshRenderer skin, string name, float multiplier) {
            SetMapping(set, FaceTrackingUtils.FaceTrackingCount + index, skin, name, multiplier);
        }

        private static void SetMapping(PendingFtBlendshapeSet set, int slot, SkinnedMeshRenderer skin, string name, float multiplier, bool preserveName = false) {
            var mapping = set.mappings.FirstOrDefault(entry => entry.slot == slot);
            if (mapping == null) set.mappings.Add(mapping = new FtBlendshapeMapping { slot = slot });
            mapping.name = name ?? "";
            mapping.multiplier = multiplier;
            mapping.preserveName = preserveName;
            mapping.targets.Add(new FtBlendshapeRef(skin, name));
        }

        public void Link(SkinnedMeshRenderer source, string sourceName, SkinnedMeshRenderer target, string targetName) {
            links.Add((new FtBlendshapeRef(source, sourceName), new FtBlendshapeRef(target, targetName)));
        }

        // All features and ordinary link animation copies have finished using original shape names.
        [FeatureBuilderAction(FeatureOrder.FinalizeFaceTracking)]
        public void Apply() {
            var plan = CreatePlan();
            if (disableEyeBoneRotation && avatar.enableEyeLook) {
                avatar.customEyeLookSettings.eyeGazeMode = VRCAvatarDescriptor.CustomEyeLookSettings.EyeGazeMode.FaceTracking;
                avatar.Dirty();
            }
            if (plan == null) return;
            ApplyPlan(plan);
            if (plan.warnings.Count > 0) {
                workLog.AddSection(
                    Tr("faceTrackingService.unresolvedFaceTrackingMappings"),
                    plan.warnings.Select(warning => $"* {warning}").Join('\n')
                );
            }
        }

        // After initial normalization, planning only reads staged configuration and live mesh names.
        internal FtMergePlan CreatePlan() {
            CaptureInitialState();
            if (!avatar.enableFaceTracking) return null;
            // The SDK ignores earlier sets with the same name, including their mappings.
            var lastSets = sets.GroupBy(set => set.name).ToDictionary(group => group.Key, group => group.Last());
            var activeSets = sets.Where(set => ReferenceEquals(lastSets[set.name], set)).ToArray();
            var mappings = activeSets.SelectMany(set => set.mappings).Where(mapping => !string.IsNullOrEmpty(mapping.name)).ToList();
            mappings.AddRange(behaviors.Where(behavior => FaceTrackingUtils.TargetsBlendshape(behavior.settings)).Select(behavior => behavior.targets));

            var finalNames = mappings.Distinct().ToDictionary(mapping => mapping, _ => new HashSet<string>());
            var names = ResolveNames(mappings, finalNames);
            var plan = new FtMergePlan();
            var (outputSets, expansions) = BuildSets(activeSets, finalNames, plan.warnings);
            plan.sets.AddRange(outputSets);
            plan.behaviors.AddRange(BuildBehaviors(expansions, finalNames, plan.warnings));
            plan.meshes.AddRange(meshes.Where(skin => skin != null).Distinct());
            if (plan.meshes.Count > FaceTrackingUtils.MaxFaceTrackingMeshes)
                throw new VRCFBuilderException(Tr(
                    "faceTrackingService.faceTrackingSupportsAt3",
                    FaceTrackingUtils.MaxFaceTrackingMeshes
                ));
            foreach (var skin in names.GroupBy(pair => pair.Key.skin)) {
                plan.renames[skin.Key] = skin.Where(pair => pair.Key.name != pair.Value).ToDictionary(pair => pair.Key.name, pair => pair.Value);
                FaceTrackingUtils.EnsureMesh(plan.meshes, skin.Key);
            }
            foreach (var raw in GetSetControls()) {
                plan.controls[raw] = FaceTrackingUtils.RewriteSetReferences(raw.blendSets,
                    name => expansions.TryGetValue(name, out var expanded) ? expanded : null);
            }
            if (avatar.VisemeSkinnedMesh != null && avatar.VisemeBlendShapes != null
                && plan.renames.TryGetValue(avatar.VisemeSkinnedMesh, out var visemeRenames))
                plan.legacyVisemes = avatar.VisemeBlendShapes.Select(name => name != null && visemeRenames.TryGetValue(name, out var renamed) ? renamed : name).ToArray();
            if (avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.JawFlapBlendShape
                && avatar.VisemeSkinnedMesh != null && !string.IsNullOrEmpty(avatar.MouthOpenBlendShapeName)
                && plan.renames.TryGetValue(avatar.VisemeSkinnedMesh, out var mouthRenames)
                && mouthRenames.TryGetValue(avatar.MouthOpenBlendShapeName, out var mouthName))
                plan.legacyMouthOpenBlendshape = mouthName;
            return plan;
        }

        internal void ApplyPlan(FtMergePlan plan) {
            foreach (var (skin, renames) in plan.renames) {
                BlendshapeUtils.RenameBlendshapes(skin, renames);
                BlendshapeUtils.RenameBlendshapeCurves(controllers.GetAllUsedControllers(), skin, renames);
            }
            foreach (var (behavior, controls) in plan.controls) behavior.blendSets = controls;
            avatar.faceTrackingMeshes = plan.meshes;
            avatar.faceTrackingBlendshapesSetList = plan.sets;
            avatar.faceTrackingParameterBehaviors = plan.behaviors;
            if (plan.legacyVisemes != null) avatar.VisemeBlendShapes = plan.legacyVisemes;
            if (plan.legacyMouthOpenBlendshape != null) avatar.MouthOpenBlendShapeName = plan.legacyMouthOpenBlendshape;
            // Apply the first eligible controller's override after native state has been normalized.
            if (visemeDampening is { } dampening) {
                avatar.visemeDampenMode = dampening.mode;
                avatar.visemeDampenAmount = dampening.amount;
            }
            avatar.Dirty();
        }

        private Dictionary<FtBlendshapeRef, string> ResolveNames(
            IEnumerable<FtBlendshapeMapping> mappings, IReadOnlyDictionary<FtBlendshapeMapping, HashSet<string>> finalNames
        ) {
            var drivers = new Dictionary<FtBlendshapeRef, HashSet<FtBlendshapeMapping>>();
            foreach (var mapping in mappings) {
                foreach (var shape in mapping.targets.Where(shape => shape.IsValid)) {
                    if (!drivers.TryGetValue(shape, out var values)) drivers[shape] = values = new HashSet<FtBlendshapeMapping>();
                    values.Add(mapping);
                }
            }
            bool changed;
            do {
                changed = false;
                foreach (var link in links.Where(link => link.source.IsValid && link.target.IsValid)) {
                    if (!drivers.TryGetValue(link.source, out var source)) continue;
                    if (!drivers.TryGetValue(link.target, out var target)) drivers[link.target] = target = new HashSet<FtBlendshapeMapping>();
                    var before = target.Count;
                    target.UnionWith(source);
                    changed |= before != target.Count;
                }
            } while (changed);

            var reserved = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(skin => skin.GetBlendshapeNames()).ToHashSet();
            var usedNames = new HashSet<string>();
            var ftMeshes = drivers.Keys.Select(shape => shape.skin)
                .Concat(meshes).Where(skin => skin != null).Distinct().ToArray();
            var names = new Dictionary<FtBlendshapeRef, string>();
            foreach (var group in drivers.GroupBy(pair => pair.Value, HashSet<FtBlendshapeMapping>.CreateSetComparer())) {
                // Identical drivers can share a name across meshes, but two shapes on one mesh need separate names.
                var aliases = new List<(string name, HashSet<SkinnedMeshRenderer> skins)>();
                foreach (var (shape, values) in group.Select(pair => (pair.Key, pair.Value))) {
                    var alias = aliases.FirstOrDefault(entry => !entry.skins.Contains(shape.skin));
                    if (alias.skins == null) {
                        var preferred = values.Where(mapping => mapping.preserveName).Select(mapping => mapping.name).FirstOrDefault(name => !string.IsNullOrEmpty(name));
                        // Keep native names unless an unrelated undriven shape would receive that mapping too.
                        var keepNative = preferred != null && !usedNames.Contains(preferred)
                            && ftMeshes.All(skin => !skin.HasBlendshape(preferred) || drivers.ContainsKey(new FtBlendshapeRef(skin, preferred)));
                        var name = keepNative ? preferred : ("VF_FT_" + shape.name).MakeUnique(reserved);
                        reserved.Add(name);
                        usedNames.Add(name);
                        alias = (name, new HashSet<SkinnedMeshRenderer>());
                        aliases.Add(alias);
                    }
                    alias.skins.Add(shape.skin);
                    names[shape] = alias.name;
                    foreach (var mapping in values) finalNames[mapping].Add(alias.name);
                }
            }

            return names;
        }

        private (List<FtSet> sets, Dictionary<string, string[]> expansions) BuildSets(
            PendingFtBlendshapeSet[] activeSets, IReadOnlyDictionary<FtBlendshapeMapping, HashSet<string>> finalNames, ICollection<string> warnings
        ) {
            var reserved = ReservedSetNames();
            var expansions = new Dictionary<string, string[]>();
            var output = new List<FtSet>();
            foreach (var pending in activeSets) {
                var resolved = pending.mappings.ToDictionary(mapping => mapping, mapping => {
                    if (string.IsNullOrEmpty(mapping.name)) return Array.Empty<string>();
                    var names = finalNames[mapping].OrderBy(name => name, StringComparer.Ordinal).ToArray();
                    if (names.Length == 0) {
                        var key = mapping.slot >= FaceTrackingUtils.FaceTrackingCount ? ((VRC_AvatarDescriptor.Viseme)(mapping.slot - FaceTrackingUtils.FaceTrackingCount)).ToString()
                            : ((VRCAvatarDescriptor.FaceTrackingKey)mapping.slot).ToString();
                        warnings.Add(Tr(
                            "faceTrackingService.setBlendshapeWasNot",
                            pending.name,
                            key,
                            mapping.name
                        ));
                    }
                    return names;
                });
                var count = resolved.Values.Select(names => names.Length).Append(1).Max();
                var setNames = new List<string>();
                for (var copyIndex = 0; copyIndex < count; copyIndex++) {
                    var name = copyIndex == 0 ? pending.name : (pending.name + "_" + (copyIndex + 1)).MakeUnique(reserved, FaceTrackingUtils.MaxSetNameLength);
                    reserved.Add(name);
                    var copy = FaceTrackingUtils.CreateBlendshapeSet(name);
                    copy.setWeight = pending.weight;
                    foreach (var (mapping, names) in resolved) {
                        var visemes = mapping.slot >= FaceTrackingUtils.FaceTrackingCount;
                        var index = visemes ? mapping.slot - FaceTrackingUtils.FaceTrackingCount : mapping.slot;
                        (visemes ? copy.visemeBlendshapeNames : copy.faceTrackingBlendshapeNames)[index] = names.ElementAtOrDefault(copyIndex) ?? "";
                        (visemes ? copy.visemeBlendshapeMultipliers : copy.faceTrackingBlendshapeMultipliers)[index] = mapping.multiplier;
                    }
                    output.Add(copy);
                    setNames.Add(copy.setName);
                }
                expansions.Add(pending.name, setNames.ToArray());
            }
            if (output.Count > FaceTrackingUtils.MaxBlendshapeSets)
                throw new VRCFBuilderException(Tr(
                    "faceTrackingService.faceTrackingSupportsAt2",
                    FaceTrackingUtils.MaxBlendshapeSets
                ));
            return (output, expansions);
        }

        private List<FtBehavior> BuildBehaviors(
            IReadOnlyDictionary<string, string[]> expansions, IReadOnlyDictionary<FtBlendshapeMapping, HashSet<string>> finalNames, ICollection<string> warnings
        ) {
            var output = new List<FtBehavior>();
            foreach (var (settings, targets) in behaviors) {
                var names = FaceTrackingUtils.TargetsBlendshape(settings) ? finalNames[targets].OrderBy(name => name, StringComparer.Ordinal).ToArray()
                    : settings.targetMode == VRCAvatarDescriptor.ParameterBehaviorTargetMode.ApplyBlendSetWeight
                        && expansions.TryGetValue(settings.targetBlendSetName ?? "", out var expanded) ? expanded : new[] { settings.targetBlendSetName };
                if (FaceTrackingUtils.TargetsBlendshape(settings) && names.Length == 0 && !string.IsNullOrEmpty(settings.targetBlendshapeName))
                    warnings.Add(Tr(
                        "faceTrackingService.parameterBehaviorBlendshapeWas",
                        settings.targetBlendshapeName
                    ));
                foreach (var name in names) {
                    var copy = UnitySerializationUtils.CloneSerializable(settings);
                    if (FaceTrackingUtils.TargetsBlendshape(settings)) copy.targetBlendshapeName = name;
                    else if (settings.targetMode == VRCAvatarDescriptor.ParameterBehaviorTargetMode.ApplyBlendSetWeight) copy.targetBlendSetName = name;
                    if (expansions.TryGetValue(settings.weightBlendSetName ?? "", out var weights)) copy.weightBlendSetName = weights[0];
                    output.Add(copy);
                }
            }
            if (output.Count > FaceTrackingUtils.MaxParameterBehaviors)
                throw new VRCFBuilderException(Tr(
                    "faceTrackingService.faceTrackingSupportsAt",
                    FaceTrackingUtils.MaxParameterBehaviors
                ));
            return output;
        }

    }
}
#endif
