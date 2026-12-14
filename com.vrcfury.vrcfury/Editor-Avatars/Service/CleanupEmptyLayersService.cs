using static VF.Localization.VFLocale;
using System;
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
    /**
     * This builder removes animation bindings that do nothing, for cleanliness, to save space,
     * and to avoid including assets (like materials) that are referenced in animations but not actually used
     */
    [VFService]
    internal class CleanupEmptyLayersService {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly AnimatorHolderService animators;
        [VFAutowired] private readonly ValidateBindingsService validateBindingsService;
        [VFAutowired] private readonly WorkLogService workLog;
        private readonly HashSet<VFLayer> layersToRemove = new HashSet<VFLayer>();

        public bool WouldRemove(VFLayer layer) {
            return layersToRemove.Contains(layer);
        }
        
        [FeatureBuilderAction(FeatureOrder.CleanupEmptyLayers)]
        public void Apply() {
            var prunedContent = new List<string>();
            layersToRemove.Clear();
            // All playable layers share the same root and the hierarchy stays put during cleanup.
            var bindingPaths = new Dictionary<VFGameObject, string>();
            var isValid = validateBindingsService.ForUnchangingHierarchy(avatarObject);
            foreach (var c in controllers.GetAllUsedControllers()) {
                var removedBindings = new List<string>();

                // Delete bindings targeting things that don't exist
                foreach (var clip in c.GetClips()) {
                    if (clip.GetUseOriginalUserClip(avatarObject, bindingPaths) != null) {
                        // We haven't touched this clip at all during the build so far,
                        // so go ahead and just leave it as is
                        // so the original file will be used, rather than generating a fresh copy.
                    } else {
                        // Rip out all impossible bindings
                        var clipName = clip.name;
                        clip.Rewrite(AnimationRewriter.RewriteBinding(
                            binding => {
                                removedBindings.Add(Tr("cleanupEmptyLayersService.from", binding.PrettyString(), clipName));
                                return null;
                            },
                            binding => !isValid(binding)
                        ));
                    }
                }

                if (removedBindings.Count > 0) {
                    prunedContent.Add(
                        Tr(
                            "cleanupEmptyLayersService.removedPropertiesFromAnimation",
                            removedBindings.Count,
                            c.GetType(),
                            removedBindings.Join('\n')
                        ));
                }

                // Delete empty layers
                foreach (var (layer, i) in c.GetLayers().Select((l,i) => (l,i))) {
                    var hasNonEmptyClip = validateBindingsService.HasValidBinding(layer, isValid);
                    var hasBehaviour = layer.HasBehaviours();

                    if (!hasNonEmptyClip && !hasBehaviour) {
                        layersToRemove.Add(layer);
                        if (layer.hasDefaultState && !IsActuallyUploadingHook.Get()) {
                            prunedContent.Add(Tr("cleanupEmptyLayersService.layerInHasNo", layer.name, c.GetType()));
                            layer.name += " (NO VALID ANIMATIONS)";
                            var s = layer.NewState(
                                "Warning from VRCFury!\n" +
                                "This layer contains no valid animations," +
                                " and will be removed during a real upload." +
                                " Make sure the animated objects / components" +
                                " actually exist at the paths used in the clips");
                            var entryPos = layer.entryPosition;
                            var warningPos = new Vector2(entryPos.x, entryPos.y - 100);
                            s.SetRawPosition(warningPos);
                        } else {
                            prunedContent.Add(Tr(
                                "cleanupEmptyLayersService.removedLayerFromBecause",
                                layer.name,
                                c.GetType()
                            ));
                            layer.Remove();
                        }
                    } else if (!hasNonEmptyClip) {
                        layer.weight = 0;
                    }
                }
            }

            foreach (var (owner, controller) in animators.GetSubControllers()) {
                var hasValidBinding = controller.GetClips()
                    .Any(clip => validateBindingsService.HasValidBinding(clip, owner));
                var hasValidAnimatorPlayAudio = controller.GetLayers()
                    .SelectMany(layer => layer.allBehaviours)
                    .Any(behaviour => {
                        var target = behaviour.GetObjectPathTarget();
                        return target != null && target.IsSameOrChildOf(owner);
                    });
                if (hasValidBinding || hasValidAnimatorPlayAudio) continue;

                prunedContent.Add(Tr(
                    "cleanupEmptyLayersService.removedAnimatorFromBecause",
                    owner.GetDebugPath()
                ));
                animators.RemoveSubAnimator(owner);
            }

            if (prunedContent.Count > 0) {
                var body = string.Join(Environment.NewLine, prunedContent.Select(message => $"* {message}"));
                workLog.AddSection(Tr("cleanupEmptyLayersService.prunedControllerContent"), body);
            }
        }
    }
}
