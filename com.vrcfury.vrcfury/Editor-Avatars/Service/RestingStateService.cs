using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using VF.Component;
using VF.Feature.Base;
using VF.Injector;
using VF.Model;
using VF.Model.Feature;
using VF.Model.StateAction;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    /**
     * This service is in charge of changing the resting state of the avatar for all the other builders.
     * If two builders within a phase (FeatureOrder) make a conflicting decision,
     * something is wrong (perhaps the user gave conflicting instructions?)
     */
    [VFService]
    internal class RestingStateService {

        [VFAutowired] private readonly GlobalsService globals;
        private VFGameObject avatarObject => globals.avatarObject;
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly AvatarBindingStateService bindingstateService;
        [VFAutowired] private readonly AllClipsService allClipsService;
        [VFAutowired] private readonly WorkLogService workLog;
        private readonly List<(VFClip clip, BuildScope.Snapshot scope)> pendingClips = new();

        public void ApplyClipToRestingState(VFClip clip) {
            var copy = clip?.Clone() as VFClip;
            pendingClips.Add((copy, BuildScope.Capture()));
            allClipsService.AddAdditionalManagedClip(copy);
        }

        public void OnPhaseChanged(FeatureOrder finishedPhase) {
            if (pendingClips.Count == 0) return;

            var report = new List<string>();
            foreach (var (clip, scope) in pendingClips) {
                BuildScope.Run(scope, () => {
                    var owner = BuildScope.CurrentDescription;
                    bindingstateService.ApplyClip(clip, owner);
                    foreach (var (binding, value) in clip.GetLastValues()) {
                        report.Add(Tr("restingStateService.via", binding.PrettyString(), value, owner));
                        StoreBinding(binding, value, owner);
                    }
                });
            }
            pendingClips.Clear();
            stored.Clear();

            if (report.Count > 0) {
                workLog.AddSection(Tr("restingStateService.restingStateAfter", finishedPhase), report.Join('\n'));
            }
        }

        [FeatureBuilderAction(FeatureOrder.ApplyImplicitRestingStates)]
        public void ApplyImplicitRestingStates() {
            var skipFields = new Dictionary<FieldInfo, bool>();
            bool ShouldSkip(FieldInfo field) {
                if (field == null) return false;
                if (skipFields.TryGetValue(field, out var skip)) return skip;
                return skipFields[field] = field.IsDefined(typeof(DoNotApplyRestingStateAttribute), false);
            }
            foreach (var component in avatarObject.GetComponentsInSelfAndChildren<VRCFuryComponent>()) {
                var path = component.owner().GetPath(avatarObject, true);
                var description = Tr("restingStateService.on", component.GetType().Name, path);
                var source = component is VRCFury { content: Toggle toggle } && !string.IsNullOrEmpty(toggle.name)
                    ? Tr("restingStateService.on", toggle.name, path)
                    : description;
                BuildScope.Run(BuildScope.Capture(description, component.owner(), source), () => {
                    UnitySerializationUtils.Iterate(component, visit => {
                        if (ShouldSkip(visit.field)) {
                            return UnitySerializationUtils.IterateResult.Skip;
                        }
                        if (visit.value is State action) {
                            var built = actionClipService.BuildOff(action);
                            ApplyClipToRestingState(built);
                        }
                        if (visit.value is FullController fc) {
                            if (!string.IsNullOrWhiteSpace(fc.toggleParam)) {
                                var rootObj = component.owner();
                                if (fc.rootObjOverride != null) rootObj = fc.rootObjOverride;
                                var built = actionClipService.BuildOff(new State {
                                    actions = {
                                        new ObjectToggleAction { obj = rootObj, mode = ObjectToggleAction.Mode.TurnOn }
                                    }
                                });
                                ApplyClipToRestingState(built);
                            }
                        }
                        return UnitySerializationUtils.IterateResult.Continue;
                    });
                });
            }
        }

        private readonly Dictionary<VFBinding, StoredEntry> stored =
            new Dictionary<VFBinding, StoredEntry>();

        private class StoredEntry {
            public string owner;
            public FloatOrObject value;
        }

        public void StoreBinding(VFBinding binding, FloatOrObject value, string owner) {
            binding = binding.Normalize();
            if (stored.TryGetValue(binding, out var otherStored)) {
                if (value != otherStored.value) {
                    throw new Exception(
                        Tr(
                            "restingStateService.vrcfuryWasToldTo",
                            binding.PrettyString(),
                            otherStored.owner,
                            otherStored.value,
                            owner,
                            value
                        ));
                }
            }
            stored[binding] = new StoredEntry() {
                owner = owner,
                value = value
            };
        }
    }
}
