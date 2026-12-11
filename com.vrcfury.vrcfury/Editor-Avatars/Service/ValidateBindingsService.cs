using System;
using System.Collections.Generic;
using System.Linq;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    /**
     * This service can determine if an animation binding is "valid" (can actually do something) or not
     */
    [VFService]
    internal class ValidateBindingsService {
        public bool HasValidBinding(VFMotion motion, VFGameObject bindingRoot) {
            return new AnimatorIterator.Clips().From(motion).Any(clip => HasValidBinding(clip, bindingRoot));
        }

        public bool HasValidBinding(VFClip clip, VFGameObject bindingRoot) {
            return clip.GetAllBindings().Any(binding => IsValid(binding, bindingRoot));
        }

        public bool HasValidBinding(VFLayer layer, Func<VFBinding, bool> isValid) {
            return new AnimatorIterator.Clips().From(layer).Any(clip => clip.GetAllBindings().Any(isValid));
        }

        public bool IsValid(VFBinding binding, VFGameObject bindingRoot) {
            var obj = binding.target;
            if (binding.type == null) return false;
            if (binding.IsAnimatorBinding()) return true;

            return AnimationBindingUtils.IsValidResolvedTarget(obj, binding.type, bindingRoot);
        }

        /** All properties on one component share a validity check while the hierarchy stays put. */
        public Func<VFBinding, bool> ForUnchangingHierarchy(VFGameObject root) {
            var validTargets = new Dictionary<(VFGameObject target, Type type), bool>();
            return binding => {
                var type = binding.type;
                if (type == null) return false;
                if (binding.IsAnimatorBinding()) return true;
                return validTargets.GetOrCreate(
                    (binding.target, type),
                    root,
                    static (key, bindingRoot) => AnimationBindingUtils.IsValidResolvedTarget(key.target, key.type, bindingRoot)
                );
            };
        }
    }
}
