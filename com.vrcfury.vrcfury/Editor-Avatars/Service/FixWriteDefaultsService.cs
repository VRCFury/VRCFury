using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;
using VF.Feature;
using VF.Feature.Base;
using VF.Injector;
using VF.Model.Feature;
using VF.PlayMode;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;

namespace VF.Service {
    [VFService]
    internal class FixWriteDefaultsService {

        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly OriginalAvatarService originalAvatar;
        [VFAutowired] private readonly AvatarBindingStateService bindingStateService;
        [VFAutowired] private readonly FullBodyEmoteService fullBodyEmoteService;
        [VFAutowired] private readonly ClipFactoryService clipFactory;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly WorkLogService workLog;
        private VFAvatarController fx => controllers.GetFx();

        public void RecordDefaultNow(VFBinding binding, bool isFloat, bool force = false) {
            if (binding.IsAnimatorBinding()) return;
            if (GetDefaultClip().HasCurve(binding, isFloat)) return;

            var shouldRecord = force;
            if (!shouldRecord) {
                // We must avoid recording our own defaults when WD is on, because a unity bug with WD on can cause our
                // defaults to override lower layers even though the lower layers should be higher priority.
                var settings = GetBuildSettings();
                shouldRecord = !settings.useWriteDefaults;
            }

            FloatOrObject value = null;
            if (!shouldRecord) {
                // If our calculated default value doesn't match unity's default value, we record the default even if we're using WD on
                // because if we don't, unity will use its own default value which will be wrong.
                if (!bindingStateService.Get(binding, isFloat, out value)) return;
                var found = bindingStateService.Get(binding, isFloat, out var valueDeterminedByUnity, true);
                shouldRecord = !found || value != valueDeterminedByUnity;
            }

            if (shouldRecord) {
                if (value == null && !bindingStateService.Get(binding, isFloat, out value)) return;
                GetDefaultClip().SetCurve(binding, value);
            }
        }

        private VFLayer _defaultLayer = null;
        private VFClip _defaultClip = null;
        public VFClip GetDefaultClip() {
            if (_defaultClip == null) {
                _defaultClip = clipFactory.NewClip("Defaults");
                _defaultLayer = fx.NewLayer("Defaults", 0);
                _defaultLayer.NewState("Defaults").WithAnimation(_defaultClip);
            }
            if (_defaultLayer == null) {
                throw new Exception(Tr("fixWriteDefaultsService.defaultsLayerDisappearedDuring"));
            }
            return _defaultClip;
        }

        [CanBeNull] public VFLayer GetDefaultLayer() {
            return _defaultLayer;
        }

        [FeatureBuilderAction(FeatureOrder.PositionDefaultsLayer)]
        public void PositionDefaultsLayer() {
            if (_defaultLayer != null && _defaultLayer.Exists()) {
                _defaultLayer.Move(0);
            }
        }

        [FeatureBuilderAction(FeatureOrder.RecordAllDefaults)]
        public void RecordAllDefaults() {
            var states = GetMaintainedLayers(fx).SelectMany(layer => layer.allStates).Where(state => state.writeDefaultValues);
            var bindings = new AnimatorIterator.Clips().FromStates(states)
                .SelectMany(clip => clip.GetBindingTypes())
                .Where(pair => !pair.binding.IsAnimatorBinding())
                .ToHashSet();
            if (bindings.Count == 0) return;

            foreach (var c in controllers.GetAllUsedControllers()) {
                if (c.GetType() == VRCAvatarDescriptor.AnimLayerType.FX) continue;
                // Full body emotes also animate these properties in their FX layer.
                var layers = c.GetLayers().Where(layer => !fullBodyEmoteService.DidAddLayer(layer));
                foreach (var clip in c.GetClips(layers)) {
                    foreach (var binding in clip.GetAllBindings()) {
                        if (binding.IsAnimatorBinding()) continue;
                        bindings.Remove((binding, true));
                        bindings.Remove((binding, false));
                    }
                }
            }

            foreach (var (binding, isFloat) in bindings) {
                RecordDefaultNow(binding, isFloat);
            }
        }

        [FeatureBuilderAction(FeatureOrder.AdjustWriteDefaults)]
        public void AdjustWriteDefaults() {
            var settings = GetBuildSettings();

            foreach (var controller in controllers.GetAllUsedControllers()) {
                foreach (var layer in GetMaintainedLayers(controller)) {
                    // Direct blend trees break with wd off 100% of the time, so they are a rare case where the layer
                    // absolutely must use wd on.
                    var useWriteDefaultsForLayer = settings.useWriteDefaults;
                    useWriteDefaultsForLayer |= new AnimatorIterator.Trees().From(layer)
                        .Any(tree => tree.blendType == BlendTreeType.Direct);
                    useWriteDefaultsForLayer |= layer.blendingMode == AnimatorLayerBlendingMode.Additive
                        || controller.GetType() == VRCAvatarDescriptor.AnimLayerType.Additive;

                    foreach (var state in new AnimatorIterator.States().From(layer)) {
                        // Avoid calling this if not needed, since it internally invalidates the controller cache every time
                        if (state.writeDefaultValues != useWriteDefaultsForLayer) {
                            state.writeDefaultValues = useWriteDefaultsForLayer;
                        }
                    }
                }
            }
        }

        public bool IsStillBroken() {
            return GetBuildSettings().ignoredBroken;
        }

        private class BuildSettings {
            public bool applyToUnmanagedLayers;
            public bool useWriteDefaults;
            public bool ignoredBroken;
        }
        private BuildSettings _buildSettings;

        [FeatureBuilderAction(FeatureOrder.DetermineWriteDefaultsStrategy)]
        public void DetermineWriteDefaultsStrategy() {
            var analysis = DetectExistingWriteDefaults(avatar);
            var fixSetting = globals.allBuildersInRun.OfType<FixWriteDefaultsBuilder>().FirstOrDefault()?.model;
            var mode = FixWriteDefaults.FixWriteDefaultsMode.Disabled;

            if (globals.allBuildersInRun.Any(builder => builder is MmdCompatibilityBuilder)) {
                mode = FixWriteDefaults.FixWriteDefaultsMode.ForceOn;
            } else if (fixSetting != null) {
                mode = fixSetting.mode;
            } else if (analysis.isBroken) {
                var ask = DialogUtils.DisplayDialogComplex(Tr("common.vrcfury"),
                    Tr(
                        "fixWriteDefaultsService.vrcfuryHasDetectedA",
                        analysis.debugInfo,
                        Tr(
                            analysis.shouldBeOnIfWeAreInControl
                                ? "fixWriteDefaultsService.writeDefaultsOn"
                                : "fixWriteDefaultsService.writeDefaultsOff"
                        )
                    ),
                    Tr("fixWriteDefaultsService.autoFix"),
                    Tr("fixWriteDefaultsService.skip"),
                    Tr("fixWriteDefaultsService.skipAndStopAsking"));
                if (ask == 0) {
                    mode = FixWriteDefaults.FixWriteDefaultsMode.Auto;
                }
                // Save the choice
                if (ask == 0 || ask == 2) {
                    var auto = ask == 0;
                    if (Application.isPlaying) {
                        FixWriteDefaultsLater.SaveLater(originalAvatar.GetOriginalName() ?? avatarObject.name, auto);
                    } else {
                        FixWriteDefaultsLater.SaveNow(originalAvatar.GetOriginal() ?? avatarObject, auto);
                    }
                }
            }

            bool applyToUnmanagedLayers;
            bool useWriteDefaults;
            if (mode == FixWriteDefaults.FixWriteDefaultsMode.Auto) {
                applyToUnmanagedLayers = true;
                useWriteDefaults = analysis.shouldBeOnIfWeAreInControl;
            } else if (mode == FixWriteDefaults.FixWriteDefaultsMode.ForceOff) {
                applyToUnmanagedLayers = true;
                useWriteDefaults = false;
            } else if (mode == FixWriteDefaults.FixWriteDefaultsMode.ForceOn) {
                applyToUnmanagedLayers = true;
                useWriteDefaults = true;
            } else {
                applyToUnmanagedLayers = false;
                useWriteDefaults = analysis.shouldBeOnIfWeAreNotInControl;
            }
            
            var modeName = mode.ToString();
            var writeDefaultsLabel = useWriteDefaults
                ? Tr("fixWriteDefaultsService.writeDefaultsOn")
                : Tr("fixWriteDefaultsService.writeDefaultsOff");
            var layersLabel = applyToUnmanagedLayers
                ? Tr("fixWriteDefaultsService.allLayers")
                : Tr("fixWriteDefaultsService.managedLayers");
            var report = new List<string> {
                Tr(
                    "fixWriteDefaultsService.modeSetWriteDefaults",
                    FixWriteDefaultsBuilder.GetModeLabel(modeName) ?? modeName,
                    writeDefaultsLabel,
                    layersLabel
                )
            };
            if (analysis.controllerCounts.Count > 0) {
                report.Add(Tr(
                    "fixWriteDefaultsService.originalStateCounts",
                    analysis.controllerCounts.Select(count => $"* {count}").Join('\n')
                ));
            }
            if (analysis.weirdStates.Count > 0) {
                report.Add(Tr(
                    "fixWriteDefaultsService.inconsistentStates",
                    analysis.weirdStates.Select(state => $"* {state}").Join('\n')
                ));
            }
            workLog.AddSection(Tr("fixWriteDefaultsService.writeDefaultsReport"), report.Join("\n\n"));

            _buildSettings = new BuildSettings {
                applyToUnmanagedLayers = applyToUnmanagedLayers,
                useWriteDefaults = useWriteDefaults,
                ignoredBroken = analysis.isBroken && mode == FixWriteDefaults.FixWriteDefaultsMode.Disabled
            };
        }

        private BuildSettings GetBuildSettings() {
            if (_buildSettings == null) {
                throw new InvalidOperationException(Tr("fixWriteDefaultsService.writeDefaultsStrategyWas"));
            }
            return _buildSettings;
        }

        private IList<VFLayer> GetMaintainedLayers(VFAvatarController controller) {
            var settings = GetBuildSettings();
            return settings.applyToUnmanagedLayers ? controller.GetLayers() : controller.GetManagedLayers();
        }

        private class ControllerInfo {
            public VRCAvatarDescriptor.AnimLayerType type;
            public List<string> onStates = new List<string>();
            public List<string> offStates = new List<string>();
            public List<string> directOnStates = new List<string>();
            public List<string> directOffStates = new List<string>();
            public List<string> additiveOnStates = new List<string>();
            public List<string> additiveOffStates = new List<string>();
        }

        public class DetectionResults {
            public bool isBroken;
            public bool shouldBeOnIfWeAreInControl;
            public bool shouldBeOnIfWeAreNotInControl;
            public string debugInfo => controllerCounts.Join(", ");
            public IList<string> controllerCounts;
            public IList<string> weirdStates;
        }

        public static DetectionResults DetectExistingWriteDefaults(VRCAvatarDescriptor avatar) {
            var controllerInfos = VRCAvatarUtils.GetAllControllers(avatar)
                .Select(found => {
                    if (found.controller == null) return null;
                    var info = new ControllerInfo { type = found.type };
                    var isAdditiveController = found.type == VRCAvatarDescriptor.AnimLayerType.Additive;
                    foreach (var state in VrcfAnimationDebugInfo.GetWriteDefaultsStates(found.controller)) {
                        List<string> list;
                        if (state.isAdditive || isAdditiveController) {
                            list = state.writeDefaults ? info.additiveOnStates : info.additiveOffStates;
                        } else if (state.isDirect) {
                            list = state.writeDefaults ? info.directOnStates : info.directOffStates;
                        } else {
                            list = state.writeDefaults ? info.onStates : info.offStates;
                        }
                        list.Add(state.name);
                    }
                    return info;
                }).NotNull().ToList();

            var debugList = new List<string>();
            foreach (var info in controllerInfos) {
                var entries = new List<string>();
                if (info.onStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.on", info.onStates.Count));
                if (info.offStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.off", info.offStates.Count));
                if (info.directOnStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.directOn", info.directOnStates.Count));
                if (info.directOffStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.directOff", info.directOffStates.Count));
                if (info.additiveOnStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.additiveOn", info.additiveOnStates.Count));
                if (info.additiveOffStates.Count > 0) entries.Add(Tr("fixWriteDefaultsService.additiveOff", info.additiveOffStates.Count));
                if (entries.Count > 0) {
                    debugList.Add($"{info.type}: {entries.Join(", ")}");
                }
            }

            IList<string> Collect(Func<ControllerInfo, IEnumerable<string>> fn) {
                return controllerInfos.SelectMany(info => fn(info).Select(s => $"{info.type} | {s}")).ToList();
            }
            var onStates = Collect(info => info.onStates);
            var offStates = Collect(info => info.offStates);
            var directOffStates = Collect(info => info.directOffStates);
            var additiveOffStates = Collect(info => info.additiveOffStates);

            var fxInfo = controllerInfos.Find(i => i.type == VRCAvatarDescriptor.AnimLayerType.FX);
            bool shouldBeOnIfWeAreNotInControl;
            if (fxInfo != null && fxInfo.onStates.Count + fxInfo.offStates.Count > 10) {
                shouldBeOnIfWeAreNotInControl = fxInfo.onStates.Count > fxInfo.offStates.Count;
            } else {
                shouldBeOnIfWeAreNotInControl = onStates.Count > offStates.Count;
            }

            var shouldBeOnIfWeAreInControl = shouldBeOnIfWeAreNotInControl;
            var weirdStates = (shouldBeOnIfWeAreNotInControl ? offStates : onStates)
                .Concat(directOffStates)
                .Concat(additiveOffStates)
                .ToList();

            return new DetectionResults {
                isBroken = weirdStates.Count > 0,
                shouldBeOnIfWeAreInControl = shouldBeOnIfWeAreInControl,
                shouldBeOnIfWeAreNotInControl = shouldBeOnIfWeAreNotInControl,
                controllerCounts = debugList,
                weirdStates = weirdStates
            };
        }
    }
}
