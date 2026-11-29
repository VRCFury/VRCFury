using System.Collections.Immutable;
using System.Linq;
using VF.Injector;
using VF.Model;
using VF.Utils;

namespace VF.Service.Compressor {
    /**
     * Main entrypoint for compressing parameters to get them under the VRC limit
     */
    [VFService]
    internal class ParameterCompressorService {
        [VFAutowired] private readonly ControllersService controllers;
        private VFAvatarController actionController => controllers.GetAction();
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ParameterCompressorSolverService solverService;
        [VFAutowired] private readonly ParameterCompressorLayerService layerService;
        [VFAutowired] private readonly ParameterPlatformAlignmentService platformAlignmentService;
        [VFAutowired] private readonly SaveAssetsService saveAssetsService;
        [VFAutowired] private readonly WorkLogService workLog;

        public const float BATCH_TIME = 0.1f;

        public void Apply() {
            ParameterCompressorSolverOutput decisionWithInfo;
            {
                var mutated = expressionParams.GetSnapshot()
                    .GroupBy(p => p.name).Select(group => group.First()).ToList();
                if (BuildTargetUtils.IsDesktop()) {
                    decisionWithInfo = solverService.GetParamsToOptimize();
                    platformAlignmentService.SaveToDiskAfterBuild(decisionWithInfo.decision, mutated);
                } else {
                    decisionWithInfo = platformAlignmentService.AlignForMobile(mutated);
                    if (decisionWithInfo == null) {
                        decisionWithInfo = solverService.GetParamsToOptimize();
                    }
                }
                if (!expressionParams.IsSameAs(mutated)) {
                    expressionParams.SetParameters(mutated);
                    expressionParams.WorkLog(
                        $"Updated {mutated.Count} expression parameters while preparing parameter compression"
                    );
                }
            }

            var decision = decisionWithInfo.decision;
            if (!decision.compress.Any()) {
                saveAssetsService.Run(Enumerable.Empty<VFAvatarController>());
                return;
            }

            var originalCost = expressionParams.CalcTotalCost();

            layerService.BuildLayer(decision, actionController);
            actionController.WorkLog(
                $"Added parameter compression logic to Action controller for {decision.compress.Count} parameters"
            );
            
            var compressNames = decision.compress.Select(p => p.name).ToImmutableHashSet();
            foreach (var param in expressionParams.Where(p => compressNames.Contains(p.name))) {
                param.Unsynced();
            }
            var newCost = expressionParams.CalcTotalCost();
            expressionParams.WorkLog(
                $"Compressed {decision.compress.Count} expression parameters to fit VRChat limits ({originalCost} bits to {newCost} bits)"
            );
            actionController.UpgradeWrongParamTypes();
            expressionParams.Dirty();
            ReportCompression(decisionWithInfo, originalCost, newCost);
            saveAssetsService.Run(new[] { actionController });
        }

        private void ReportCompression(ParameterCompressorSolverOutput decisionWithInfo, int originalCost, int newCost) {
            var options = decisionWithInfo.options;
            var decision = decisionWithInfo.decision;
            var types = options.FormatTypes();

            var batchCount = decision.GetBatchCount();
            // account for the extra frame hack needed in the layer generator, which can add half a frame per batch. Assume 30fps.
            var minSyncTime = batchCount * (BATCH_TIME + (1 / 30f) * 0.5f);
            // Assume we just missed to the batch, so it has to do 2 full loops
            var maxSyncTime = minSyncTime * 2;

            var summary =
                "VRCFury compressed the parameters on this avatar to make them fit VRC's limit."
                + $"\n\nOld Total: {FormatBitsPlural(originalCost)}"
                + $"\nNew Total: {FormatBitsPlural(newCost)}"
                + (!string.IsNullOrEmpty(types) ? $"\nCompressed types: {types}" : "")
                + $"\nSync delay: {minSyncTime.ToString("N1")} - {maxSyncTime.ToString("N1")} seconds"
                + $"\nBools per batch: {decision.boolSlots}"
                + $"\nNumbers per batch: {decision.numberSlots}"
                + $"\nBatches per sync: {batchCount}";

            string IncludeWarnings(int? maxCount = null) {
                var warnings = decisionWithInfo.FormatWarnings(maxCount);
                return string.IsNullOrEmpty(warnings) ? summary : $"{summary}\n\n{warnings}";
            }

            var debug = avatarObject.AddComponent<VRCFuryDebugInfo>();
            debug.title = "Parameter Compressor";
            debug.debugInfo = IncludeWarnings(100);
            debug.warn = true;

            workLog.AddSection(
                "Parameter Compression",
                IncludeWarnings()
                + "\n\nParameters sent through the compressor:\n"
                + decision.compress.Where(p => !p.name.StartsWith(ParameterPlatformAlignmentService.MissingDesktopParameterPrefix, System.StringComparison.Ordinal))
                    .Select(p => $"* {p.name} ({p.valueType}, {p.TypeCost()} bits)").Join('\n')
            );
        }

        public static string FormatBitsPlural(int numBits) {
            return numBits + " bit" + (numBits != 1 ? "s" : "");
        }
    }
}
