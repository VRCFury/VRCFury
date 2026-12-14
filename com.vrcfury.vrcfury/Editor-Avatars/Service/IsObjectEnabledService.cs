using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Builder;
using VF.Feature.Base;
using VF.Hooks;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    [VFService]
    internal class IsObjectEnabledService {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly DbtLayerService dbtLayerService;
        [VFAutowired] private readonly AllClipsService allClipsService;
        private VFAvatarController fx => controllers.GetFx();

        private readonly Dictionary<VFGameObject, VFAParam> hierarchyEnabled =
            new Dictionary<VFGameObject, VFAParam>();

        public VFAParam Get(VFGameObject obj) {
            return hierarchyEnabled.GetOrCreate(
                obj,
                () => fx.CreateUniqueFloat($"Object Enabled/{GetParameterPath(obj)}/Hierarchy")
            );
        }

        private IEnumerable<VFGameObject> GetSelfAndParentsUnderAvatar(VFGameObject obj) {
            var output = new List<VFGameObject>();
            var current = obj;
            while (current != null && current != avatarObject) {
                output.Add(current);
                current = current.parent;
            }
            output.Reverse();
            return output;
        }

        private string GetParameterPath(VFGameObject obj) {
            return obj == avatarObject ? "Avatar Root" : obj.GetPath(avatarObject);
        }

        [FeatureBuilderAction(FeatureOrder.IsObjectEnabled)]
        public void Apply() {
            if (hierarchyEnabled.Count == 0) return;

            var animatedActiveObjects = new HashSet<VFGameObject>();
            var animatedOnObjects = new HashSet<VFGameObject>();
            var activeCurves = new List<(VFClip clip, VFGameObject target, AnimationCurve curve)>();
            foreach (var clip in allClipsService.GetAllClips()) {
                foreach (var (binding, curve) in clip.GetFloatCurves(
                    b => b.type == typeof(GameObject) && b.propertyName == "m_IsActive"
                )) {
                    var animatedObject = binding.target;
                    if (animatedObject == null) continue;
                    activeCurves.Add((clip, animatedObject, curve));
                    animatedActiveObjects.Add(animatedObject);
                    if (curve.keys.Any(key => key.value > 0)) {
                        animatedOnObjects.Add(animatedObject);
                    }
                }
            }

            var directTree = dbtLayerService.Create("IsObjectEnabledService");
            var math = dbtLayerService.GetMath(directTree);
            var rewrites = new Dictionary<string, string>();
            var selfEnabled = new Dictionary<VFGameObject, VFAParam>();
            VFAParam GetSelf(VFGameObject obj) {
                return selfEnabled.GetOrCreate(
                    obj,
                    () => fx.CreateUniqueFloat($"IsObjectEnabledService/{GetParameterPath(obj)}/SelfDelta")
                );
            }
            BlendtreeMath.Condition IsEnabled(VFGameObject obj) {
                return BlendtreeMath.GreaterThan(GetSelf(obj), obj.active ? -1 : 0);
            }

            foreach (var pair in hierarchyEnabled.ToArray()) {
                var obj = pair.Key;
                var output = pair.Value;

                var toggledObjects = new List<VFGameObject>();
                var alwaysOff = false;
                foreach (var current in GetSelfAndParentsUnderAvatar(obj)) {
                    var animated = animatedActiveObjects.Contains(current);
                    if (!current.active && !animatedOnObjects.Contains(current)) {
                        alwaysOff = true;
                        break;
                    }

                    if (current.active && !animated) continue;
                    toggledObjects.Add(current);
                }

                if (alwaysOff) {
                    continue;
                }
                if (toggledObjects.Count == 0) {
                    output.SetDefault(true);
                    continue;
                }
                if (toggledObjects.Count == 1 && !toggledObjects[0].active) {
                    rewrites[output.name] = GetSelf(toggledObjects[0]).name;
                    continue;
                }

                var condition = toggledObjects.Select(IsEnabled)
                    .Aggregate(BlendtreeMath.True(), (a, b) => a.And(b));
                math.SetValueWithConditions(
                    (output.MakeSetter(1), condition),
                    (output.MakeSetter(0), null)
                );
            }

            foreach (var (clip, animatedObject, curve) in activeCurves) {
                if (!selfEnabled.TryGetValue(animatedObject, out var enabled)) continue;

                // Store changes from the initial state, so a zero-weight animation means
                // "unchanged" even after AAP weight protection adds its zero setter.
                // In particular, an inactive PhysBone reset must not disable an initially-on object.
                var delta = curve.Clone();
                if (animatedObject.active) {
                    delta.MutateKeys(key => {
                        key.value -= 1;
                        return key;
                    });
                }
                clip.SetAap(enabled.name, delta);
            }

            if (rewrites.Count > 0) {
                fx.RewriteParameters(name => rewrites.TryGetValue(name, out var rewrite) ? rewrite : name, includeWrites: false);
                foreach (var oldName in rewrites.Keys) {
                    fx.RemoveParameter(oldName);
                }
            }
        }
    }
}
