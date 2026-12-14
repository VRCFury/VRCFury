using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Builder;
using VF.Injector;
using VF.Utils;
using VRC.Dynamics;

namespace VF.Service {
    [VFService]
    internal class FindAnimatedTransformsService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VFGameObject avatarObject;
        
        public class AnimatedTransforms {
            public readonly HashSet<VFGameObject> scaleIsAnimated = new HashSet<VFGameObject>();
            public readonly HashSet<VFGameObject> positionIsAnimated = new HashSet<VFGameObject>();
            public readonly HashSet<VFGameObject> rotationIsAnimated = new HashSet<VFGameObject>();
            public readonly HashSet<VFGameObject> physboneRoot = new HashSet<VFGameObject>();
            public readonly HashSet<VFGameObject> physboneChild = new HashSet<VFGameObject>();
            public readonly HashSet<VFGameObject> activated = new HashSet<VFGameObject>();
            private readonly VFMultimapSet<VFGameObject, string> debugSources = new VFMultimapSet<VFGameObject, string>();

            public void AddDebugSource(VFGameObject t, string source) {
                debugSources.Put(t,source);
            }

            public ICollection<string> GetDebugSources(VFGameObject t) {
                return debugSources.Get(t);
            }
        }

        public AnimatedTransforms Find(bool saveDebugInfo) {
            var output = new AnimatedTransforms();
            
            // Physbones
            foreach (var physBone in avatarObject.GetComponentsInSelfAndChildren<VRCPhysBoneBase>()) {
                var root = physBone.GetRootTransform().asVf();
                var nonIgnoredChildren = root.Children()
                    .Where(child => !physBone.IsIgnored(child))
                    .ToArray();

                var includesRoot = !physBone.IsIgnored(root);
                if (includesRoot) output.physboneRoot.Add(root);
                output.physboneChild.UnionWith(nonIgnoredChildren);
                if (saveDebugInfo) {
                    var path = physBone.owner().GetPath(avatarObject);
                    if (includesRoot) output.AddDebugSource(root, Tr("findAnimatedTransformsService.physboneRootIn", path));
                    foreach (var r in nonIgnoredChildren) output.AddDebugSource(r, Tr("findAnimatedTransformsService.physboneChildIn", path));
                }
            }

            // Animation clips
            foreach (var clip in controllers.GetAllUsedControllers().SelectMany(c => c.GetClips()).Distinct()) {
                foreach (var binding in clip.GetAllBindings()) {
                    if (binding.type == typeof(Transform)) {
                        var transform = binding.target;
                        if (transform == null) continue;
                        var lower = binding.propertyName.ToLower();
                        if (lower.Contains("scale"))
                            output.scaleIsAnimated.Add(transform);
                        else if (lower.Contains("euler"))
                            output.rotationIsAnimated.Add(transform);
                        else if (lower.Contains("position"))
                            output.positionIsAnimated.Add(transform);
                        if (saveDebugInfo) output.AddDebugSource(transform, Tr("findAnimatedTransformsService.transformAnimatedIn", clip.name));
                    } else if (binding.type == typeof(GameObject)) {
                        var transform = binding.target;
                        if (transform == null) continue;
                        output.activated.Add(transform);
                    }
                }
            }

            return output;
        }
    }
}
