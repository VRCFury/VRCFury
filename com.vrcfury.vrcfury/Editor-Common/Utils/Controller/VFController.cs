using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;
using VF.Utils;

namespace VF.Utils.Controller {
    internal class VFController {
        private string _name;
        private UnityEngine.Object sourceAsset;
        private readonly List<string> workLog = new List<string>();
        private readonly Dictionary<string, VFAParam> parametersByName = new Dictionary<string, VFAParam>();
        private List<VFLayer> _layers;

        public static VFController Create(string name = null) {
            return new VFController {
                _name = name ?? "New Animator Controller",
                sourceAsset = null,
                _layers = new List<VFLayer>()
            };
        }

        protected VFController(VFController source, bool takeOwnership = false) {
            if (source == null) throw new ArgumentNullException(nameof(source));
            _name = source._name;
            sourceAsset = source.sourceAsset;
            workLog.AddRange(source.workLog);
            if (takeOwnership) {
                _layers = source._layers;
                source._layers = new List<VFLayer>();
                foreach (var layer in _layers) layer?.ReassignController(this);
                foreach (var parameter in source.parametersByName.Values) AddOrMergeParam(parameter);
                source.parametersByName.Clear();
                return;
            }
            SetParameters(source.parameters.Select(p => p.Clone(this)));
            var context = new VFCloneContext();
            _layers = source._layers.Select(layer => layer?.Clone(this, context)).ToList();
        }

        /**
         * Drops invalid parameter types, which can break the VRChat mirror clone.
         * https://feedback.vrchat.com/bug-reports/p/invalid-parameter-type-within-a-controller-breaks-mirror-clone-and-spams-output
         */
        private VFController(
            AnimatorController ctrl,
            AnimatorControllerParameter[] rawParameters,
            VFLoadContext context
        ) {
            if (ctrl == null) throw new ArgumentNullException(nameof(ctrl));
            _name = ctrl.name;
            sourceAsset = ctrl;
            // Ignore invalid declarations before resolving duplicate names; the first valid entry wins.
            foreach (var parameter in rawParameters) {
                if (parameter.name == null || !VRCFEnumUtils.IsValid(parameter.type)) continue;
                if (!parametersByName.ContainsKey(parameter.name)) AddOrMergeParam(VFAParam.Load(parameter));
            }
            var rawLayers = ctrl.layers;
            _layers = Enumerable.Repeat<VFLayer>(null, rawLayers.Length).ToList();
            var loading = new HashSet<int>();
            for (var i = 0; i < rawLayers.Length; i++) {
                _layers[i] = LoadLayer(rawLayers, i, context, loading);
            }
        }

        private VFLayer LoadLayer(
            AnimatorControllerLayer[] rawLayers,
            int layerIndex,
            VFLoadContext context,
            ISet<int> loading
        ) {
            var existing = _layers[layerIndex];
            if (existing != null) {
                return existing;
            }

            var rawLayer = rawLayers[layerIndex];
            if (rawLayer == null) {
                return null;
            }

            if (!loading.Add(layerIndex)) {
                var layer = VFLayer.Load(this, rawLayer, context);
                layer.syncedLayerIndex = -1;
                return layer;
            }

            try {
                var syncedLayerIndex = rawLayer.syncedLayerIndex;
                if (syncedLayerIndex >= 0 && syncedLayerIndex != layerIndex && syncedLayerIndex < rawLayers.Length) {
                    return _layers[layerIndex] = LoadSyncedLayer(rawLayers, layerIndex, context, loading);
                }

                var clearSyncedLayerIndex = syncedLayerIndex == layerIndex;
                if (syncedLayerIndex >= rawLayers.Length) {
                    var layer = VFLayer.LoadWithoutStateMachine(this, rawLayer, context);
                    layer.syncedLayerIndex = -1;
                    layer.ReplaceStateMachine(VFStateMachine.Create(layer, layer.name));
                    return _layers[layerIndex] = layer;
                }

                var unsyncedLayer = VFLayer.Load(this, rawLayer, context);
                if (clearSyncedLayerIndex) {
                    unsyncedLayer.syncedLayerIndex = -1;
                }
                return _layers[layerIndex] = unsyncedLayer;
            } finally {
                loading.Remove(layerIndex);
            }
        }

        private VFLayer LoadSyncedLayer(
            AnimatorControllerLayer[] rawLayers,
            int layerIndex,
            VFLoadContext context,
            ISet<int> loading
        ) {
            var rawLayer = rawLayers[layerIndex];
            var sourceLayer = LoadLayer(rawLayers, rawLayer.syncedLayerIndex, context, loading);
            var syncedLayer = VFLayer.LoadWithoutStateMachine(this, rawLayer, context);
            syncedLayer.syncedLayerIndex = -1;
            if (sourceLayer?.stateMachine == null) {
                syncedLayer.ReplaceStateMachine(VFStateMachine.Create(syncedLayer, syncedLayer.name));
                return syncedLayer;
            }

            var clone = new VFCloneContext();
            var clonedStateMachine = sourceLayer.stateMachine.Clone(syncedLayer, clone);
            syncedLayer.ReplaceStateMachine(clonedStateMachine);
            ApplySyncedLayerOverrides(sourceLayer, clone.States, rawLayer, context);
            return syncedLayer;
        }


        private static void ApplySyncedLayerOverrides(
            VFLayer sourceLayer,
            IReadOnlyDictionary<VFState, VFState> clonedStates,
            AnimatorControllerLayer rawLayer,
            VFLoadContext context
        ) {
            if (rawLayer == null || clonedStates == null) {
                return;
            }

            foreach (var sourceState in sourceLayer.allStates) {
                var rawState = sourceState.GetSourceAsset();
                if (rawState == null) continue;
                var wrappedState = clonedStates.GetOrDefault(sourceState);
                if (wrappedState == null) continue;

                var overrideMotion = rawLayer.GetOverrideMotion(rawState);
                wrappedState.motion = VFMotion.Load(overrideMotion, context);

                var overrideBehaviours = VFBehaviourContainer.GetRawOverrideBehaviours(rawLayer, rawState);
                wrappedState.behaviours.ReplaceWith(overrideBehaviours.Select(behaviour => VFBehaviour.Load(behaviour, context)));
            }
        }

        private VFController() {
        }

        //public static implicit operator VFController(AnimatorController d) => VFController.Load(d);
        //public static implicit operator bool(VFController d) => d != null;
        public static bool operator ==(VFController a, VFController b) => a?.Equals(b) ?? b?.Equals(null) ?? true;
        public static bool operator !=(VFController a, VFController b) => !(a == b);
        public override bool Equals(object other) {
            return other is VFController a && ReferenceEquals(this, a);
        }
        public override int GetHashCode() => base.GetHashCode();

        public string name {
            get => _name;
            set => _name = value;
        }

        public UnityEngine.Object GetSourceAsset() {
            return sourceAsset;
        }

        public void WorkLog(string item) {
            if (string.IsNullOrEmpty(item)) return;
            workLog.Add(item);
        }

        internal void ReplaceLayers(IEnumerable<VFLayer> layers) {
            _layers = layers.ToList();
        }

        internal int GetLayerId(VFLayer layer) {
            return _layers.IndexOf(layer);
        }

        protected virtual string NewLayerName(string name) {
            return name;
        }

        protected virtual VFLayer.LayerSource NewLayerSource(string name) => new(name);

        public VFLayer NewLayer(string name, int insertAt = -1) {
            var source = NewLayerSource(name);
            name = NewLayerName(name);

            // Unity breaks if name contains .
            name = name.Replace(".", "");

            var layer = VFLayer.Create(this, name, source);
            _layers.Add(layer);
            if (insertAt >= 0) {
                layer.Move(insertAt);
            }
            layer.weight = 1;
            return layer;
        }

        /**
         * BEWARE: This consumes the ENTIRE asset file containing "other"
         * The animator controller (and its sub-assets) should be owned by vrcfury, and should
         * be the ONLY THING in that file!!!
         */
        public void TakeOwnershipOf(VFController other, bool putOnTop = false, bool prefix = true) {
            WorkLog(
                Tr(
                    "vfController.mergedInLayersAnd",
                    other.GetLayers().Count,
                    other.parameters.Length,
                    other.GetSourceAsset()?.GetPathAndName() ?? Tr("objectExtensions.generated")
                )
            );
            var movedLayers = other._layers.ToList();

            // Merge Layers
            if (prefix) {
                foreach (var layer in movedLayers) {
                    layer.name = NewLayerName(layer.name);
                }
            }
            foreach (var layer in movedLayers) {
                layer.ReassignController(this);
            }

            if (putOnTop) {
                ReplaceLayers(movedLayers.Concat(_layers));
            } else {
                ReplaceLayers(_layers.Concat(movedLayers));
            }

            other._layers.Clear();

            // Merge Params. Ownership moves with each parameter; existing names keep their defaults.
            foreach (var parameter in other.parameters) {
                AddOrMergeParam(parameter);
            }

            other.parametersByName.Clear();
        }

        public void RemoveParameter(string name) {
            parametersByName.Remove(name);
        }

        public VFAParam GetOrCreateFloat(string name, FloatOrBool def = null) =>
            GetOrCreateParam(name, AnimatorControllerParameterType.Float, def);
        public VFAParam GetOrCreateInt(string name, FloatOrBool def = null) =>
            GetOrCreateParam(name, AnimatorControllerParameterType.Int, def);
        public VFAParam GetOrCreateBool(string name, FloatOrBool def = null) =>
            GetOrCreateParam(name, AnimatorControllerParameterType.Bool, def);

        private VFAParam GetOrCreateParam(string name, AnimatorControllerParameterType type, FloatOrBool def = null) {
            var parameter = new VFAParam(name, type);
            parameter.SetDefault(def);
            return AddOrMergeParam(parameter);
        }

        // Existing defaults are preserved; requested types establish the minimum storage type.
        public VFAParam AddOrMergeParam(VFAParam input) {
            if (!TryGetParam(input.name, out var parameter)) {
                parameter = input;
                parameter.Controller = this;
                parametersByName.Add(parameter.name, parameter);
            }
            parameter.UpgradeType(input.type);
            return parameter;
        }

        public bool TryGetParam(string name, out VFAParam parameter) {
            return parametersByName.TryGetValue(name, out parameter);
        }

        public IList<VFLayer> GetLayers() {
            return _layers.ToArray();
        }
        public IList<VFLayer> layers => GetLayers();

        [CanBeNull]
        public VFLayer GetLayer(int index) {
            return _layers.GetOrDefault(index);
        }

        public VFAParam[] parameters => parametersByName.Values.ToArray();

        private void SetParameters(IEnumerable<VFAParam> parameters) {
            var entries = parameters.ToArray();
            parametersByName.Clear();
            foreach (var parameter in entries) {
                AddOrMergeParam(parameter);
            }
        }

        [CanBeNull]
        public static VFController Load(
            RuntimeAnimatorController ctrl,
            VFLoadContext context
        ) {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (ctrl == null) return null;

            // Collect any override controllers wrapping the main controller
            var overrides = new List<AnimatorOverrideController>();
            while (ctrl is AnimatorOverrideController ov) {
                overrides.Add(ov);
                ctrl = ov.runtimeAnimatorController;
            }

            // Bail if we hit a dead end
            if (!(ctrl is AnimatorController ac)) {
                return null;
            }

            var previousRewriteMotion = context.RewriteMotion;
            context.RewriteMotion = motion => {
                var current = previousRewriteMotion?.Invoke(motion) ?? motion;
                foreach (var overrideController in overrides) {
                    if (current == null) return null;
                    if (current is AnimationClip clip) {
                        current = overrideController[clip] ?? current;
                    }
                }
                return current;
            };

            var rawParameters = ac.parameters;
            var output = new VFController(ac, rawParameters, context);
            output.FixNullStateMachines();
            output.FixBadTransitions();

            output.RemoveDuplicateStateMachines();

            output.FixLayer0Weight();
            var firstFloat = rawParameters.FirstOrDefault(p => p.name != null && p.type == AnimatorControllerParameterType.Float)?.name;
            output.RemoveWrongParamTypes(firstFloat);
            return output;
        }

        public AnimatorController Save(
            VFGameObject bindingRoot,
            SaveAssetsSession saveSession,
            bool reuseSourceAssets = true,
            Action<VFClip, string> reportBindingChange = null,
            bool allowSeparateClipFile = true
        ) {
            if (bindingRoot == null) throw new ArgumentNullException(nameof(bindingRoot));
            var context = new VFSaveContext(bindingRoot, reuseSourceAssets) { ReportBindingChange = reportBindingChange };

            var finalizedRaw = new AnimatorController();
            finalizedRaw.name = _name;
            finalizedRaw.parameters = parameters.OrderBy(p => p.name).Select(p => p.Save()).ToArray();
            var savedLayers = GetLayers().Select(layer => layer.Save(context)).ToArray();
            finalizedRaw.layers = savedLayers;
            finalizedRaw = VrcfObjectFactory.Register(finalizedRaw);
            foreach (var item in workLog) {
                finalizedRaw.WorkLog(item);
            }
            saveSession.SaveControllerAndChildren(
                finalizedRaw,
                context.NewAssets,
                context.OtherAssets,
                context.NewClipKeyCount,
                allowSeparateClipFile
            );
            return finalizedRaw;
        }

        /**
         * Some people have corrupt controller layers containing no state machine.
         * The simplest fix for this is for us to just stuff an empty state machine into it.
         * We can't just delete it because it would interfere with the layer index numbers.
         */
        private void FixNullStateMachines() {
            ReplaceLayers(_layers.Select(layer => {
                if (layer.stateMachine == null) {
                    layer.stateMachine = VFStateMachine.Create(layer, layer.name);
                }
                return layer;
            }));
        }

        /**
         * Layer 0 is always treated as fully weighted by unity, regardless of its actually setting.
         * This can do weird things when we move that layer around, so we always ensure that the
         * setting of the base layer is properly set to 1.
         */
        private void FixLayer0Weight() {
            var layer0 = GetLayer(0);
            if (layer0 == null) return;
            layer0.weight = 1;
        }

        private void FixBadTransitions() {
            foreach (var layer in layers) {
                // layer.RewriteTransitions will automatically fix if the transitions array is null
                layer.RewriteTransitions(t => {
                    // Remove any transitions that are null
                    if (t == null) return null;
                    // Fix conditions arrays that are null
                    if (t.conditions == null) {
                        t.conditions = new AnimatorCondition[] { };
                    }
                    // Remove non-exit transitions that no longer point anywhere.
                    if (!t.isExit && t.destinationState == null && t.destinationStateMachine == null) {
                        return null;
                    }
                    // Remove any transitions that are missing required conditions
                    if (t is VFTransition st && !st.hasExitTime && !t.conditions.Any()) {
                        return null;
                    }
                    return t;
                });
            }
        }

        /**
         * Some systems (modular avatar) can improperly add multiple layers with the same state machine.
         * This wrecks havoc, as making changes to one of the layers can impact both, while typically there is
         * expected to be no cross-talk. Since there's basically no legitimate reason for the same state machine
         * to be used more than once in the same controller, we can just nuke the copies.
         */
        private void RemoveDuplicateStateMachines() {
            var seenStateMachines = new HashSet<AnimatorStateMachine>();
            ReplaceLayers(_layers.Select(layer => {
                var source = layer.stateMachine?.GetSourceAsset();
                if (source != null) {
                    if (seenStateMachines.Contains(source)) {
                        return null;
                    }
                    seenStateMachines.Add(source);
                }
                return layer;
            }).NotNull());
        }

        public void RewriteParameters(Func<string, string> rewriteParamNameNullUnsafe, bool includeWrites = true, ICollection<VFLayer> limitToLayers = null) {
            string RewriteParamName(string str) {
                if (string.IsNullOrEmpty(str)) return str;
                return rewriteParamNameNullUnsafe(str);
            }
            var affectsLayers = GetLayers()
                .Where(l => limitToLayers == null || limitToLayers.Contains(l))
                .ToArray();

            // Params
            if (includeWrites && limitToLayers == null) {
                SetParameters(parameters.Select(p => p.WithName(RewriteParamName(p.name))));
            }

            // States
            foreach (var state in new AnimatorIterator.States().From(affectsLayers)) {
                if (state.speedParameterActive) {
                    state.speedParameter = RewriteParamName(state.speedParameter);
                }
                if (state.cycleOffsetParameterActive) {
                    state.cycleOffsetParameter = RewriteParamName(state.cycleOffsetParameter);
                }
                if (state.mirrorParameterActive) {
                    state.mirrorParameter = RewriteParamName(state.mirrorParameter);
                }
                if (state.timeParameterActive) {
                    state.timeParameter = RewriteParamName(state.timeParameter);
                }
            }

            foreach (var behaviour in affectsLayers.SelectMany(layer => layer.allBehaviours)) {
                behaviour.RewriteParameters(RewriteParamName, includeWrites);
            }

            // Parameter Animations
            if (includeWrites) {
                var rewrite = AnimationRewriter.RewriteBinding(
                    binding => binding.WithPropertyName(RewriteParamName(binding.propertyName)),
                    binding => binding.GetPropType() == EditorCurveBindingType.Aap
                );
                foreach (var clip in GetClips(affectsLayers)) {
                    clip.Rewrite(rewrite);
                }
            }

            // Blend trees
            foreach (var tree in GetTrees(affectsLayers)) {
                tree.RewriteParameters(RewriteParamName);
            }

            // Transitions
            foreach (var layer in affectsLayers) {
                layer.RewriteConditions(cond => {
                    cond.parameter = RewriteParamName(cond.parameter);
                    return cond;
                });
            }
        }

        public virtual VFController Clone() {
            return new VFController(this);
        }

        public IEnumerable<VFClip> GetClips(IEnumerable<VFLayer> layerList = null) {
            foreach (var clip in new AnimatorIterator.Clips().From(layerList ?? layers)) yield return clip;
        }

        public IEnumerable<VFTree> GetTrees(IEnumerable<VFLayer> layerList = null) {
            foreach (var tree in new AnimatorIterator.Trees().From(layerList ?? layers)) yield return tree;
        }

        public void RemoveWrongParamTypes([CanBeNull] string firstFloat) {
            var invalidParam = new Lazy<string>(() => GetOrCreateFloat("InvalidParam".MakeUnique(parameters.Select(p => p.name))));
            var badThreshold = new Lazy<string>(() => GetOrCreateFloat("BadIntThreshold".MakeUnique(parameters.Select(p => p.name)), def: 1));
            AnimatorCondition InvalidCondition() => new AnimatorCondition {
                mode = AnimatorConditionMode.Greater,
                parameter = invalidParam.Value,
                threshold = 0,
            };
            AnimatorCondition BadThresholdCondition() => new AnimatorCondition {
                mode = AnimatorConditionMode.Greater,
                parameter = badThreshold.Value,
                threshold = 0,
            };

            var paramTypes = parametersByName.Values.ToDictionary(p => p.name, p => p.type);
            foreach (var layer in GetLayers()) {
                layer.RewriteConditions(condition => {
                    var mode = condition.mode;

                    if (!paramTypes.TryGetValue(condition.parameter, out var type)) {
                        return InvalidCondition();
                    }

                    if (type == AnimatorControllerParameterType.Bool || type == AnimatorControllerParameterType.Trigger) {
                        // When you use a bool with an incorrect mode, the editor just always says "True",
                        // so let's just actually make it do that instead of converting it to InvalidParamType
                        if (mode != AnimatorConditionMode.If && mode != AnimatorConditionMode.IfNot) {
                            condition.mode = AnimatorConditionMode.If;
                            return condition;
                        }
                    } else if (type == AnimatorControllerParameterType.Int) {
                        if (mode != AnimatorConditionMode.Equals
                            && mode != AnimatorConditionMode.NotEqual
                            && mode != AnimatorConditionMode.Greater
                            && mode != AnimatorConditionMode.Less) {
                            return InvalidCondition();
                        }

                        // When you use an int with a float threshold, the editor shows the floor value,
                        // but evaluates the condition using the original value. Let's fix that so the editor
                        // value is actually the one that is used.
                        var floored = (int)Math.Floor(condition.threshold);
                        if (condition.threshold != floored) {
                            condition.threshold = floored;
                            return AnimatorConditionExtensions.Rewritten.And(
                                condition,
                                BadThresholdCondition()
                            );
                        }
                    } else if (type == AnimatorControllerParameterType.Float) {
                        if (mode != AnimatorConditionMode.Greater && mode != AnimatorConditionMode.Less) {
                            return InvalidCondition();
                        }
                    }

                    return condition;
                });
            }

            bool Exists(string p) =>
                p != null && paramTypes.ContainsKey(p);
            bool IsFloat(string p) =>
                p != null && paramTypes.TryGetValue(p, out var type) && type == AnimatorControllerParameterType.Float;

            // Bad tree weights are weird.
            // * If the parameter doesn't exist, the value is always 0
            // * Otherwise, if the parameter is not a float, it uses the first float in the controller
            //   If there is no other float, the value is always 0
            foreach (var tree in GetTrees()) {
                tree.RewriteParameters(p => {
                    if (paramTypes.TryGetValue(p, out var type)) {
                        if (type == AnimatorControllerParameterType.Float) {
                            // It's valid
                            return p;
                        } else {
                            // It exists but isn't a float, use the first float in the controller
                            return firstFloat ?? invalidParam.Value;
                        }
                    } else {
                        // It doesn't exist
                        return invalidParam.Value;
                    }
                });
            }

            // Fix bad state fields
            // Unity treats bad state fields very strangely.
            // * If the parameter doesn't exist, it's as if the checkbox isn't even checked
            // * Otherwise, if the parameter is the wrong type, its value gets used anyways
            foreach (var state in new AnimatorIterator.States().From(this)) {
                if (state.mirrorParameterActive && !Exists(state.mirrorParameter)) {
                    state.mirrorParameterActive = false;
                }
                if (state.speedParameterActive && !Exists(state.speedParameter)) {
                    state.speedParameterActive = false;
                }
                if (state.timeParameterActive && !Exists(state.timeParameter)) {
                    state.timeParameterActive = false;
                }
                if (state.cycleOffsetParameterActive && !Exists(state.cycleOffsetParameter)) {
                    state.cycleOffsetParameterActive = false;
                }
            }

            bool RemoveBinding(VFBinding binding) =>
                binding.GetPropType() == EditorCurveBindingType.Aap && !IsFloat(binding.propertyName);
            foreach (var clip in GetClips()) clip.RemoveBindings(RemoveBinding);
            onRewriteClips?.Invoke(this, AnimationRewriter.RewriteBinding(binding => RemoveBinding(binding) ? null : binding));
        }

        /**
         * Upgrade storage types from existing definitions and usages.
         * Float usages take precedence over int, bool and trigger requirements.
         */
        private Dictionary<string, AnimatorControllerParameterType> GetRequiredParameterTypes() {
            // Figure out what types each param needs to be (at least)
            var paramTypes = new Dictionary<string, AnimatorControllerParameterType>();
            void UpgradeType(string name, AnimatorControllerParameterType newType) {
                paramTypes[name] = paramTypes.TryGetValue(name, out var existing)
                    ? CombineParameterTypes(existing, newType) : newType;
            }
            foreach (var p in parameters) {
                UpgradeType(p.name, p.type);
            }
            foreach (var condition in layers.SelectMany(layer => layer.allTransitions).SelectMany(transition => transition.conditions)) {
                var mode = condition.mode;
                if (mode == AnimatorConditionMode.Equals || mode == AnimatorConditionMode.NotEqual) {
                    UpgradeType(condition.parameter, AnimatorControllerParameterType.Int);
                }
                if (mode == AnimatorConditionMode.Greater || mode == AnimatorConditionMode.Less) {
                    if (condition.threshold % 1 == 0) {
                        UpgradeType(condition.parameter, AnimatorControllerParameterType.Int);
                    } else {
                        UpgradeType(condition.parameter, AnimatorControllerParameterType.Float);
                    }
                }
            }
            foreach (var tree in GetTrees()) {
                tree.RewriteParameters(p => {
                    UpgradeType(p, AnimatorControllerParameterType.Float);
                    return p;
                });
            }
            foreach (var state in new AnimatorIterator.States().From(this)) {
                if (state.speedParameterActive)
                    UpgradeType(state.speedParameter, AnimatorControllerParameterType.Float);
                if (state.timeParameterActive)
                    UpgradeType(state.timeParameter, AnimatorControllerParameterType.Float);
                if (state.cycleOffsetParameterActive)
                    UpgradeType(state.cycleOffsetParameter, AnimatorControllerParameterType.Float);
            }
            foreach (var clip in GetClips()) {
                foreach (var name in clip.GetAnimatedParameters()) {
                    UpgradeType(name, AnimatorControllerParameterType.Float);
                }
            }

            return paramTypes;
        }

        internal static AnimatorControllerParameterType CombineParameterTypes(
            AnimatorControllerParameterType a, AnimatorControllerParameterType b) {
            if (a == AnimatorControllerParameterType.Float || b == AnimatorControllerParameterType.Float) return AnimatorControllerParameterType.Float;
            if (a == AnimatorControllerParameterType.Int || b == AnimatorControllerParameterType.Int) return AnimatorControllerParameterType.Int;
            if (a == AnimatorControllerParameterType.Bool || b == AnimatorControllerParameterType.Bool) return AnimatorControllerParameterType.Bool;
            return AnimatorControllerParameterType.Trigger;
        }

        public void UpgradeWrongParamTypes() {
            var paramTypes = GetRequiredParameterTypes();
            // Change the param types
            foreach (var p in parameters) {
                if (paramTypes.TryGetValue(p.name, out var type)) {
                    p.UpgradeType(type);
                }
            }

            // Fix all of the usages
            foreach (var layer in GetLayers()) {
                layer.RewriteConditions(c => {
                    if (!paramTypes.TryGetValue(c.parameter, out var type)) {
                        return c;
                    }
                    if (type == AnimatorControllerParameterType.Int || type == AnimatorControllerParameterType.Float) {
                        if (c.mode == AnimatorConditionMode.If) {
                            c.mode = AnimatorConditionMode.NotEqual;
                            c.threshold = 0;
                        }
                        if (c.mode == AnimatorConditionMode.IfNot) {
                            c.mode = AnimatorConditionMode.Equals;
                            c.threshold = 0;
                        }
                    }
                    if (type == AnimatorControllerParameterType.Float) {
                        if (c.mode == AnimatorConditionMode.Equals) {
                            return AnimatorConditionExtensions.Rewritten.And(
                                new AnimatorCondition { parameter = c.parameter, mode = AnimatorConditionMode.Greater, threshold = c.threshold - 0.001f },
                                new AnimatorCondition { parameter = c.parameter, mode = AnimatorConditionMode.Less, threshold = c.threshold + 0.001f }
                            );
                        }
                        if (c.mode == AnimatorConditionMode.NotEqual) {
                            return AnimatorConditionExtensions.Rewritten.Or(
                                new AnimatorCondition { parameter = c.parameter, mode = AnimatorConditionMode.Less, threshold = c.threshold - 0.001f },
                                new AnimatorCondition { parameter = c.parameter, mode = AnimatorConditionMode.Greater, threshold = c.threshold + 0.001f }
                            );
                        }
                    }
                    return c;
                });
            }
        }

        public static Action<VFController,AnimationRewriter> onRewriteClips;
        public void Rewrite(AnimationRewriter rewriter) {
            // Rewrite clips
            foreach (var clip in GetClips()) {
                clip.Rewrite(rewriter);
            }

            onRewriteClips?.Invoke(this,rewriter);
        }
    }
}
