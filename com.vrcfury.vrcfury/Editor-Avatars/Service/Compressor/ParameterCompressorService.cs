using static VF.Localization.VFLocale;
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
                        Tr(
                            "parameterCompressorService.updatedExpressionParametersWhile",
                            mutated.Count
                        )
                    );
                }
            }

            var decision = decisionWithInfo.decision;
            if (!decision.compress.Any()) {
                saveAssetsService.SaveCompressionChanges();
                return;
            }

            var originalCost = expressionParams.CalcTotalCost();

            layerService.BuildLayer(decision, actionController);
            actionController.WorkLog(
                Tr(
                    "parameterCompressorService.addedParameterCompressionLogic",
                    decision.compress.Count
                )
            );
            
            var compressNames = decision.compress.Select(p => p.name).ToImmutableHashSet();
            foreach (var param in expressionParams.Where(p => compressNames.Contains(p.name))) {
                param.Unsynced();
            }
            var newCost = expressionParams.CalcTotalCost();
            expressionParams.WorkLog(
                Tr(
                    "parameterCompressorService.compressedExpressionParametersTo",
                    decision.compress.Count,
                    originalCost,
                    newCost
                )
            );
            actionController.UpgradeWrongParamTypes();
            expressionParams.Dirty();
            ReportCompression(decisionWithInfo, originalCost, newCost);
            saveAssetsService.SaveCompressionChanges(actionController);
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
                Tr(
                    "parameterCompressorService.vrcfuryCompressedTheParameters",
                    FormatBitsPlural(originalCost),
                    FormatBitsPlural(newCost),
                    string.IsNullOrEmpty(types) ? "" : "\n" + Tr("parameterCompressorService.compressedControlTypes", types),
                    minSyncTime.ToString("N1"),
                    maxSyncTime.ToString("N1"),
                    decision.boolSlots,
                    decision.numberSlots,
                    batchCount
                );

            string IncludeWarnings(int? maxCount = null) {
                var warnings = decisionWithInfo.FormatWarnings(maxCount);
                return string.IsNullOrEmpty(warnings) ? summary : $"{summary}\n\n{warnings}";
            }

            var debug = avatarObject.AddComponent<VRCFuryDebugInfo>();
            debug.title = Tr("parameterCompressorService.parameterCompressor");
            debug.debugInfo = IncludeWarnings(100);
            debug.warn = true;

            workLog.AddSection(
                Tr("parameterCompressorService.parameterCompression"),
                Tr(
                    "parameterCompressorService.parametersSentThroughThe",
                    IncludeWarnings(),
                    decision.compress.Where(p => !p.name.StartsWith(ParameterPlatformAlignmentService.MissingDesktopParameterPrefix, System.StringComparison.Ordinal))
                    .Select(p => $"* {p.name} ({p.valueType}, {FormatBitsPlural(p.TypeCost())})").Join('\n')
                )
            );
        }

        public static string FormatBitsPlural(int numBits) {
            return Tr("parameterCompressorService.bitCount", numBits);
        }
    }
}
