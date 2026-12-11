using System.Linq;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace VF.Service {
    /**
     * This builder handles conflicts between multiple controllers that all try to use PlayableLayerControl
     * on the action layer, clobbering each other. It does this by forcing Action to always be on,
     * and turning each PlayableLayerControl into a AnimatorLayerControl that only affects the layers
     * belonging to the caller.
     */
    [VFService]
    internal class ActionConflictResolverService {
        [VFAutowired] private readonly AnimatorLayerControlOffsetService animatorLayerControlManager;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly InitBehavioursService initBehavioursService;
        [VFAutowired] private readonly ValidateBindingsService validateBindingsService;
        [VFAutowired] private readonly VFGameObject avatarObject;

        [FeatureBuilderAction(FeatureOrder.ActionConflictResolver)]
        public void Apply() {
            var usedControllers = controllers.GetAllUsedControllers();
            var action = usedControllers.FirstOrDefault(controller => controller.vrcType == VRCAvatarDescriptor.AnimLayerType.Action);
            if (action == null) return;

            var isValid = validateBindingsService.ForUnchangingHierarchy(avatarObject);
            var animatedLayersByOwner = action.GetLayers()
                .Where(layer => layer.hasDefaultState && validateBindingsService.HasValidBinding(layer, isValid))
                .ToLookup(action.GetLayerOwner);

            foreach (var controller in usedControllers) {
                foreach (var layer in controller.GetLayers()) {
                    var layerOwner = controller.GetLayerOwner(layer);
                    layer.RewriteBehaviours<VRCPlayableLayerControl>((behaviour, playableControl) => {
                        if (playableControl.layer != VRC_PlayableLayerControl.BlendableLayer.Action) return behaviour;
                        if (!animatedLayersByOwner.Contains(layerOwner)) return null;
                        if (animatedLayersByOwner.Count == 1) return behaviour;

                        return animatedLayersByOwner[layerOwner].Select(drivesLayer => {
                            var layerControl = new VFBehaviourContainer().AddBehaviour<VRCAnimatorLayerControl>(control => {
                                control.playable = VRC_AnimatorLayerControl.BlendableLayer.Action;
                                control.goalWeight = playableControl.goalWeight;
                                control.blendDuration = 0;
                                control.debugString = playableControl.debugString;
                            });
                            animatorLayerControlManager.Register(layerControl, drivesLayer);
                            return layerControl;
                        }).ToArray();
                    });
                }
            }

            if (animatedLayersByOwner.Count <= 1) return;

            // The base layer's weight cannot be controlled.
            action.EnsureEmptyBaseLayer();
            var enable = initBehavioursService.GetState();
            enable.behaviours.AddBehaviour<VRCPlayableLayerControl>(enableControl => {
                enableControl.layer = VRC_PlayableLayerControl.BlendableLayer.Action;
                enableControl.goalWeight = 1;
            });
            foreach (var layer in animatedLayersByOwner.SelectMany(group => group)) {
                layer.weight = 0;
            }
        }
    }
}
