using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VF.Component;
using VF.Feature.Base;
using VF.Hooks;
using VF.Inspector;
using VF.Model;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace VF.Builder {

    internal class VRCFuryBuilder {
        private static readonly Dictionary<Type, (MethodInfo method, FeatureBuilderActionAttribute attribute)[]> actionMethodsByType = new();
        internal static void RunMain(VFGameObject avatarObject) {
            var timings = new StepTimings();
            timings.StartStep(Tr("vrcFuryBuilder.enteringBuildContext"));
            var context = new VRCFuryBuildContext();
            WorkLogService workLog;
            try {
                MaterialLocker.injectedAvatarObject = avatarObject;
                workLog = Run(avatarObject, timings);
            } finally {
                MaterialLocker.injectedAvatarObject = null;
                timings.StartStep(Tr("vrcFuryBuilder.closingBuildContextAnd"));
                context.Dispose();
            }
            if (workLog != null) timings.WriteTo(workLog);
        }

        internal static bool ShouldRun(VFGameObject avatarObject) {
            if (avatarObject
                .GetComponentsInSelfAndChildren<VRCFuryComponent>()
                .Any(c => c is not VRCFuryDebugInfo && !EditorOnlyUtils.IsInsideEditorOnly(c.owner(), avatarObject))) {
                // There's a vrcfury component
                return true;
            }
            return false;
        }

        private static WorkLogService Run(VFGameObject avatarObject, StepTimings timings) {
            timings.StartStep(Tr("vrcFuryBuilder.preparingTheAvatar"));
            EditorOnlyUtils.RemoveEditorOnlyObjects(avatarObject);

            if (!ShouldRun(avatarObject)) {
                // Debug.Log("VRCFury components not found in avatar. Skipping.");
                return null;
            }
            
            /*
             * We call SaveAssets here for two reasons:
             * 1. If the build crashes unity for some reason, the user won't lose changes
             * 2. If we don't call this here, the first time we call AssetDatabase.CreateAsset can randomly
             *   fail with "Global asset import parameters have been changed during the import. Importing is restarted."
             *   followed by "Unable to import newly created asset..."
             */
            timings.StartStep(Tr("vrcFuryBuilder.savingPendingAssetsBefore"));
            AssetDatabase.SaveAssets();

            timings.StartStep(Tr("vrcFuryBuilder.openingTheBuildProgress"));
            var progress = Application.isBatchMode ? null : VRCFProgressWindow.Create();

            try {
                var workLog = ApplyFuryConfigs(
                    avatarObject,
                    progress,
                    timings
                );

                timings.StartStep(Tr("vrcFuryBuilder.markingTheBuiltAvatar"));
                if (avatarObject.GetComponent<VRCFuryTest>() == null) {
                    avatarObject.AddComponent<VRCFuryTest>();
                }
                return workLog;
            } finally {
                timings.StartStep(Tr("vrcFuryBuilder.closingTheBuildProgress"));
                progress?.Close();
            }
        }

        private static WorkLogService ApplyFuryConfigs(
            VFGameObject avatarObject,
            VRCFProgressWindow progress,
            StepTimings timings
        ) {
            timings.StartStep(Tr("vrcFuryBuilder.settingUpBuildServices"));
            var currentServiceNumber = 0;
            var currentServiceGameObject = avatarObject;

            // Actions can enqueue more actions. CompareTo ties on equal priority and offset because it
            // uses the same service number on both sides, so we use the insertion order as the "tie breaker".
            var actions = new SortedSet<(FeatureBuilderAction action, int insertionOrder)>();
            var totalActionCount = 0;
            var totalServiceCount = 0;
            var collectedBuilders = new List<FeatureBuilder>();

            var avatar = avatarObject.GetComponent<VRCAvatarDescriptor>();
            if (avatar == null) {
                throw new Exception(Tr("vrcFuryBuilder.failedToFindVrcavatardescriptor"));
            }

            var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
            injector.Set("componentObject", new Func<VFGameObject>(() => currentServiceGameObject));

            var globals = injector.GetService<GlobalsService>();
            var describeOwners = !IsActuallyUploadingHook.Get();
            globals.addOtherFeature = (feature) => AddComponent(feature, currentServiceGameObject, currentServiceNumber);
            globals.allBuildersInRun = collectedBuilders;
            
            foreach (var service in injector.GetServices<object>()) {
                AddActionsFromObject(service, avatarObject);
            }

            void AddComponent(FeatureModel component, VFGameObject configObject, int? serviceNumOverride = null) {
                var builder = BuildScope.Run(
                    Tr(
                        "vrcFuryBuilder.loadingVrcfuryComponentOn",
                        configObject.GetDebugPath()
                    ),
                    () => FeatureFinder.GetBuilder(component, configObject, injector)
                );

                if (builder == null) return;
                AddActionsFromObject(builder, configObject, serviceNumOverride);
            }

            void AddActionsFromObject(object service, VFGameObject configObject, int? serviceNumOverride = null) {
                var serviceNum = serviceNumOverride ?? ++totalServiceCount;
                if (service is FeatureBuilder builder) {
                    builder.uniqueModelNum = serviceNum;
                    builder.featureBaseObject = configObject;
                    collectedBuilders.Add(builder);
                }

                var type = service.GetType();
                if (!actionMethodsByType.TryGetValue(type, out var actionMethods)) {
                    actionMethodsByType[type] = actionMethods = type.GetMethods()
                        .Select(m => (m, m.GetCustomAttribute<FeatureBuilderActionAttribute>()))
                        .Where(tuple => tuple.Item2 != null)
                        .ToArray();
                }
                foreach (var (method, attr) in actionMethods) {
                    var action = new FeatureBuilderAction(attr, method, service, serviceNum, configObject);
                    actions.Add((action, totalActionCount++));
                }
            }

            var scheduling = Tr("vrcFuryBuilder.schedulingBuildSteps");

            void UpdateProgress(float percent, string message) {
                timings.StartStep(Tr("vrcFuryBuilder.updatingTheBuildProgress"));
                progress?.Progress(percent, message);
            }

            void ApplyRestingState(FeatureOrder phase) {
                timings.StartStep(Tr("vrcFuryBuilder.applyingRestingStatesBetween"));
                injector.GetService<RestingStateService>().OnPhaseChanged(phase);
                timings.StartStep(scheduling);
            }

            var collectMessage = Tr("vrcFuryBuilder.collectingVrcfuryComponents");
            UpdateProgress(0, collectMessage);
            timings.StartStep(collectMessage);
            foreach (var c in avatarObject.GetComponentsInSelfAndChildren<VRCFuryComponent>()) {
                c.Upgrade();
            }
            var externalReferences = new List<string>();
            foreach (var component in avatarObject.GetComponentsInSelfAndChildren<VRCFuryComponent>()) {
                MutableManager.ForEachChildObjectReference(component, (path, target, set) => {
                    var targetObject = target switch {
                        GameObject gameObject => gameObject.asVf(),
                        UnityEngine.Component targetComponent => targetComponent.owner(),
                        _ => null
                    };
                    if (targetObject == null) return;
                    if (targetObject.IsSameOrChildOf(avatarObject)) return;

                        var targetPath = EditorUtility.IsPersistent(target)
                            ? target.GetPathAndName()
                            : targetObject.GetDebugPath();
                        externalReferences.Add(
                            $"{component.owner().GetDebugPath()} -> {targetPath}"
                        );
                });
            }
            if (externalReferences.Count > 0) {
                throw new Exception(
                    Tr("vrcFuryBuilder.oneOfYourVrcfury", externalReferences.JoinWithMore(10))
                );
            }

            foreach (var vrcFury in avatarObject.GetComponentsInSelfAndChildren<VRCFury>()) {
                var configObject = vrcFury.owner();
                if (VRCFuryEditorUtils.IsInRagdollSystem(configObject)) {
                    continue;
                }

                if (vrcFury.content == null) {
                    continue;
                }

                AddComponent(vrcFury.content, configObject);
            }

            foreach (var type in collectedBuilders.Select(builder => builder.GetType()).ToImmutableHashSet()) {
                var buildersOfType = collectedBuilders.Where(builder => builder.GetType() == type).ToArray();
                if (buildersOfType.Length > 1) {
                    var first = buildersOfType[0];
                    if (first.GetType().GetCustomAttribute<FeatureOnlyOneAllowedAttribute>() != null) {
                        var title = first.GetType().GetCustomAttribute<FeatureTitleAttribute>().Title;
                        throw new Exception(
                            Tr(
                                "vrcFuryBuilder.thisAvatarContainsMultiple",
                                title,
                                string.Join("\n", buildersOfType.Select(builder => builder.featureBaseObject.GetDebugPath()))
                            )
                        );
                    }
                }
            }

            timings.StartStep(scheduling);
            FeatureOrder? lastPriority = null;
            while (actions.Count > 0) {
                var next = actions.Min;
                actions.Remove(next);
                var action = next.action;
                var service = action.GetService();
                if (action.configObject == null) {
                    var statusSkipMessage = Tr(
                        "vrcFuryBuilder.skippedObjectNoLonger",
                        service.GetType().Name,
                        currentServiceNumber
                    );
                    UpdateProgress(1 - (actions.Count / (float)totalActionCount), statusSkipMessage);
                    timings.StartStep(scheduling);
                    continue;
                }

                var priority = action.GetPriorty();
                if (lastPriority != priority) {
                    if (lastPriority.HasValue) {
                        ApplyRestingState(lastPriority.Value);
                    }
                    lastPriority = priority;
                }

                globals.currentMenuSortPosition = globals.currentFeatureNum = currentServiceNumber = action.serviceNum;
                var objectName = action.configObject.GetDebugPath();
                var actionId = $"{service.GetType().Name}.{action.GetName()}";
                var actionName = $"{actionId} on {objectName}";
                currentServiceGameObject = action.configObject;

                var statusMessage = Tr(
                    "vrcFuryBuilder.buildActionProgress",
                    actionId,
                    objectName,
                    currentServiceNumber
                );
                UpdateProgress(1 - (actions.Count / (float)totalActionCount), statusMessage);

                timings.StartStep(statusMessage);
                var scope = BuildScope.Capture(
                    actionName,
                    action.configObject,
                    describeOwners && service is FeatureBuilder feature ? globals.DescribeFeature(feature) : actionName
                );
                BuildScope.Run(scope, action.Call);
                timings.StartStep(scheduling);
            }

            if (lastPriority.HasValue) {
                ApplyRestingState(lastPriority.Value);
            }

            return injector.GetService<WorkLogService>();
        }

        internal sealed class StepTimings {
            private readonly Dictionary<string, long> elapsedTicks = new();
            private string currentStep;
            private long started;

            public void StartStep(string nextStep) {
                var now = Stopwatch.GetTimestamp();
                if (currentStep != null) {
                    elapsedTicks.TryGetValue(currentStep, out var previous);
                    elapsedTicks[currentStep] = previous + now - started;
                }
                currentStep = nextStep;
                started = now;
            }

            public void WriteTo(WorkLogService workLog) {
                StartStep(null);
                workLog.AddSection(Tr("stepTimings.packages"), VRCFPackageUtils.GetInstalledPackageVersions().Join('\n'));
                var callbacks = LogAvatarPreprocessorsHook.GetRegisteredCallbacks().ToArray();
                workLog.AddSection(
                    Tr("stepTimings.vrchatAvatarPreprocessors"),
                    callbacks.Length == 0 ? Tr("stepTimings.theSdkCallbackList") : callbacks.Join('\n')
                );
                var lines = elapsedTicks.OrderByDescending(step => step.Value)
                    .Select(step => Tr("stepTimings.ms", step.Value * 1000.0 / Stopwatch.Frequency, step.Key));
                workLog.AddSection(
                    Tr("stepTimings.buildStepTiming"),
                    Tr(
                        "stepTimings.mainVrcfuryBuildTime",
                        string.Join(Environment.NewLine, lines),
                        elapsedTicks.Values.Sum() * 1000.0 / Stopwatch.Frequency
                    )
                );
            }
        }
    }

}
