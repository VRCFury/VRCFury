using System;
using System.Collections.Generic;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;

namespace VF.Utils.Controller {
    internal sealed class VFLoadContext {
        public string SourcePlayableLayer;
        public BuildScope.Snapshot LayerScope;
        public VFGameObject OwnerObject;
        public VFGameObject AnimatorObject;
        public bool RootBindingsApplyToAvatar;
        public bool AdjustRootScale;
        public bool SkipAnimationClips;
        public VRCFObjectPathCache ObjectPaths;
        public bool ReverseObjectPaths;
        public Func<string, string> RewritePath;
        public Func<Motion, Motion> RewriteMotion;
        public Dictionary<AnimatorStateMachine, VFStateMachine> StateMachines = new Dictionary<AnimatorStateMachine, VFStateMachine>();
        public HashSet<AnimatorStateMachine> LinkedStateMachines = new HashSet<AnimatorStateMachine>();
        public Dictionary<AnimatorState, VFState> States = new Dictionary<AnimatorState, VFState>();
        public Dictionary<Motion, VFMotion> Motions = new Dictionary<Motion, VFMotion>();
        // A controller load resolves many curves against the same hierarchy.
        private readonly Dictionary<(string path, Type type), VFGameObject> resolvedTargets = new();
        // Clips in the same controller often animate the same muscles and parameters.
        private readonly Dictionary<string, VFBinding> animatorBindings = new();

        public VFBinding GetAnimatorBinding(string property) {
            if (animatorBindings.TryGetValue(property, out var binding)) return binding;
            return animatorBindings[property] = VFBinding.MakeAnimatorBinding(property);
        }

        public VFGameObject ResolveTarget(string path, Type type) => resolvedTargets.GetOrCreate(
            (path, type),
            this,
            static (key, context) => AnimationBindingUtils.ResolveTarget(context, key.path, key.type)
        );
    }
}
