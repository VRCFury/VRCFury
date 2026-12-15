using static VF.Localization.VFLocale;
using VF.Builder;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class ExpressionParamsService : IEnumerable<VRCExpressionParameters.Parameter> {
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly GlobalsService globals;
        
        private VRCExpressionParameters _asset;
        private (int cost, VRCExpressionParameters.Parameter[] parameters)? beforeBuild;
        private readonly Dictionary<string, string> parameterSources = new(StringComparer.Ordinal);
        private VRCExpressionParameters asset => _asset != null ? _asset : (_asset = MakeParams());

        public VRCExpressionParameters.Parameter AddOrMerge(VRCExpressionParameters.Parameter parameter) {
            var existing = asset.FindParameter(parameter.name);
            if (existing != null) {
                if (parameter.valueType != existing.valueType) {
                    throw new Exception(Tr(
                        "expressionParamsService.vrcfTriedToCreate",
                        parameter.name,
                        parameter.valueType,
                        existing.valueType
                    ));
                }
                if (!parameter.HasSameNetworkEncoding(existing)) {
                    throw new Exception(Tr("expressionParamsService.vrcfTriedToMerge2", parameter.name));
                }
                if (!parameter.HasSameInterpolation(existing)) {
                    throw new Exception(Tr("expressionParamsService.vrcfTriedToMerge", parameter.name));
                }
                return existing;
            }
            SetParameters(asset.parameters.Append(parameter));
            if (!string.IsNullOrEmpty(parameter.name)) {
                var source = BuildScope.CurrentDescription;
                if (string.IsNullOrEmpty(source)) parameterSources.Remove(parameter.name);
                else parameterSources[parameter.name] = source;
            }
            return parameter;
        }

        public string GetSource(string name) => parameterSources.TryGetValue(name, out var source) ? source : null;

        public void SetParameters(IEnumerable<VRCExpressionParameters.Parameter> parameters) {
            var entries = parameters.ToArray();
            asset.parameters = entries;
            asset.Dirty();
        }

        public void WorkLog(string message) {
            if (!globals.useOriginalAssets) asset.WorkLog(message);
        }
        public void Dirty() => asset.Dirty();

        public IEnumerator<VRCExpressionParameters.Parameter> GetEnumerator() =>
            ((IEnumerable<VRCExpressionParameters.Parameter>)asset.parameters).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private IEnumerable<VRCExpressionParameters.Parameter> ReadOnlyParameters =>
            VRCAvatarUtils.GetAvatarParams(avatar)?.parameters ?? Array.Empty<VRCExpressionParameters.Parameter>();

        // Independent copies of all entries, without cloning or assigning an avatar asset.
        public VRCExpressionParameters.Parameter[] GetSnapshot() => ReadOnlyParameters
            .Select(p => p.Clone()).ToArray();

        public bool IsSameAs(IEnumerable<VRCExpressionParameters.Parameter> other) =>
            ReadOnlyParameters.Select(p => JsonUtility.ToJson(p))
                .SequenceEqual(other.Select(p => JsonUtility.ToJson(p)));

        public int CalcTotalCost() => VRCAvatarUtils.GetAvatarParams(avatar)?.CalcTotalCost() ?? 0;

        [FeatureBuilderAction(FeatureOrder.CaptureInitialState)]
        public void CaptureBeforeBuild() {
            if (beforeBuild != null) return;
            var parameters = GetSnapshot();
            beforeBuild = (CalcTotalCost(), parameters);
            var avatarDescriptor = Tr("common.avatarDescriptor");
            foreach (var parameter in parameters) {
                if (!string.IsNullOrEmpty(parameter.name)) parameterSources.TryAdd(parameter.name, avatarDescriptor);
            }
        }

        public void WriteBuildReport(WorkLogService workLog) {
            if (beforeBuild == null) return;
            var (beforeCost, before) = beforeBuild.Value;
            beforeBuild = null;
            var after = ReadOnlyParameters.ToArray();
            if (before.Length == 0 && after.Length == 0) return;

            var lines = new List<string> {
                Tr("expressionParamsService.beforeProcessingSyncedBits", beforeCost),
                Tr("expressionParamsService.afterProcessingSyncedBits", CalcTotalCost()),
                Tr("expressionParamsService.availableBudgetBits", GetMaxCost())
            };
            var byName = after.ToLookup(p => p.name);
            foreach (var original in before.GroupBy(p => p.name).Select(group => group.First()).OrderBy(p => p.name)) {
                var final = byName[original.name].FirstOrDefault();
                if (final == null) {
                    if (original.IsNetworkSynced()) lines.Add(Tr("expressionParamsService.removedWasSynced", original.name));
                    continue;
                }
                if (original.IsNetworkSynced() == final.IsNetworkSynced()
                    && original.HasSameNetworkEncoding(final)) continue;
                lines.Add($"* {original.name}: {Describe(original)} → {Describe(final)}");
            }
            workLog.AddSection(Tr("expressionParamsService.expressionParameters"), lines.Join('\n'));

            static string Describe(VRCExpressionParameters.Parameter parameter) {
                var sync = parameter.IsNetworkSynced() ? "synced" : "local";
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
                if (parameter.valueType != VRCExpressionParameters.ValueType.Bool) {
                    var representation = parameter.flippedRepresentation ? Tr("expressionParamsService.flippedRepresentation") : Tr("expressionParamsService.standardRepresentation");
                    return $"{parameter.valueType}, {sync} ({parameter.TypeCost()} bits, {representation})";
                }
#endif
                return parameter.IsNetworkSynced()
                    ? $"{parameter.valueType}, {sync} ({parameter.TypeCost()} bits)"
                    : $"{parameter.valueType}, {sync}";
            }
        }

        public static int GetMaxCost() {
            var maxBits = VRCExpressionParameters.MAX_PARAMETER_COST;
            if (maxBits > 9999) {
                // Some modified versions of the VRChat SDK have a broken value for this.
                maxBits = 256;
            }
            if (DexProtectUtils.IsDexProtectPresent()) maxBits -= 19;
            return maxBits;
        }

        public bool Contains(string name) {
            return VRCAvatarUtils.GetAvatarParams(avatar)?.FindParameter(name) != null;
        }

        private VRCExpressionParameters MakeParams() {
            var origParams = VRCAvatarUtils.GetAvatarParams(avatar);
            if (globals.useOriginalAssets && origParams != null) return origParams;
            VRCExpressionParameters prms;
            if (VrcfObjectFactory.DidCreate(origParams) && !origParams.IsSaved()) {
                prms = origParams;
            } else if (origParams != null) {
                prms = origParams.Clone();
                prms.WorkLog(Tr(
                    "expressionParamsService.loadedExpressionParametersFor",
                    origParams.GetPathAndName(),
                    origParams.parameters.Length
                ));
            } else {
                prms = VrcfObjectFactory.Create<VRCExpressionParameters>();
                prms.parameters = new VRCExpressionParameters.Parameter[] { };
            }
            VRCAvatarUtils.SetAvatarParams(avatar, prms);
            prms.parameters = prms.parameters.GroupBy(p => p.name).Select(group => group.First()).ToArray();
            return prms;
        }

        public void ClearCache() {
            _asset = null;
        }

    }
}
