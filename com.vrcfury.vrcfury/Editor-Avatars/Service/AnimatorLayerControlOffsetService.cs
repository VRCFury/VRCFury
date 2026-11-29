using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace VF.Service {
    /**
     * This builder is responsible for correcting any AnimatorLayerControl behaviours in
     * the animators which may have been broken by VRCFury adding / deleting layers
     * while doing other things.
     */
    [VFService]
    internal class AnimatorLayerControlOffsetService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly WorkLogService workLog;

        private readonly VFMultimapList<long, VFLayer> mapping
            = new VFMultimapList<long, VFLayer>();
        
        [FeatureBuilderAction(FeatureOrder.AnimatorLayerControlRecordBase)]
        public void RecordBase() {
            RegisterControllerSet(controllers.GetAllUsedControllers()
                .Select(controller => ((VFController)controller, controller.vrcType))
                .ToArray());
        }

        [FeatureBuilderAction(FeatureOrder.AnimatorLayerControlFix)]
        public void Fix() {
            foreach (var c in controllers.GetAllUsedControllers()) {
                var layer0 = c.GetLayer(0);
                if (layer0 != null && mapping.ContainsValue(layer0)) {
                    // Something is trying to drive the base layer!
                    // Since this is impossible, we have to insert another layer above it to take its place
                    c.EnsureEmptyBaseLayer();
                }
            }

            var smToTypeAndNumber = new Dictionary<VFLayer, (VRCAvatarDescriptor.AnimLayerType, int)>();
            foreach (var c in controllers.GetAllUsedControllers()) {
                foreach (var (i,l) in c.GetLayers().Select((l,i) => (i,l))) {
                    smToTypeAndNumber[l] = (c.GetType(), i);
                }
            }

            var debugLog = new List<string>();

            foreach (var c in controllers.GetAllUsedControllers()) {
                foreach (var l in c.GetLayers()) {
                    l.RewriteBehaviours<VRCAnimatorLayerControl>((behaviour, control) => {
                        var targetLayers = mapping.Get(behaviour.Identity);
                        if (targetLayers.Count == 0) {
                            debugLog.Add(
                                $"* Removed layer control on {c.GetType()} / {l.name}\n"
                                + $"  Target {control.playable}:{control.layer} could not be resolved."
                            );
                            return null;
                        }

                        return targetLayers.Select(targetLayer => {
                            if (!smToTypeAndNumber.TryGetValue(targetLayer, out var pair)) {
                                debugLog.Add(
                                    $"* Removed layer control on {c.GetType()} / {l.name}\n"
                                    + $"  Target layer {targetLayer.name} ({control.playable}:{control.layer}) was removed."
                                );
                                return null;
                            }

                            var (newType, newI) = pair;
                            var newCastedType = VRCFEnumUtils.Parse<VRC_AnimatorLayerControl.BlendableLayer>(
                                VRCFEnumUtils.GetName(newType));
                            debugLog.Add(
                                $"* Updated layer control on {c.GetType()} / {l.name}\n"
                                + $"  Previous target: {control.playable}:{control.layer}\n"
                                + $"  New target: {newCastedType}:{newI} ({targetLayer.name})"
                            );
                            var output = targetLayer == targetLayers.First() ? behaviour : new VFBehaviour(control);
                            output.Edit<VRCAnimatorLayerControl>(rewritten => {
                                rewritten.playable = newCastedType;
                                rewritten.layer = newI;
                            });
                            return output;
                        }).NotNull().ToArray();
                    });
                }
            }
            
            if (debugLog.Count > 0) {
                workLog.AddSection("Animator Layer Control Offset Report", debugLog.Join('\n'));
            }
        }

        public void RegisterControllerSet(IReadOnlyList<(VFController controller, VRCAvatarDescriptor.AnimLayerType type)> set) {
            foreach (var (controller, type) in set) {
                foreach (var layer in controller.GetLayers()) {
                    layer.RewriteBehaviours<VRCAnimatorLayerControl>((behaviour, control) => {
                        var playableName = VRCFEnumUtils.GetName(control.playable);
                        var targetController = VRCFEnumUtils.GetName(type) == playableName ? controller
                            : set.FirstOrDefault(other => VRCFEnumUtils.GetName(other.type) == playableName).controller;
                        var targetLayer = targetController?.GetLayer(control.layer);
                        if (targetLayer == null) return null;
                        Register(behaviour, targetLayer);
                        return behaviour;
                    });
                }
            }
        }

        public void Register(VFBehaviour control, VFLayer targetSm) {
            if (!mapping.Get(control.Identity).Contains(targetSm)) {
                mapping.Put(control.Identity, targetSm);
            }
        }

        public void Alias(VFLayer oldTargetSm, VFLayer newTargetSm) {
            foreach (var key in mapping.GetKeys()) {
                if (mapping.Get(key).Contains(oldTargetSm)) {
                    mapping.Put(key, newTargetSm);
                }
            }
        }
        
        public bool IsLayerTargeted(VFLayer sm) {
            return mapping.ContainsValue(sm);
        }
    }
}
