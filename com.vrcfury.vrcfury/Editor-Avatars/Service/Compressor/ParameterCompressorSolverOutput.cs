using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service.Compressor {
    internal class ParameterCompressorSolverOutput {
        public OptimizationDecision decision = new OptimizationDecision();
        public ParameterCompressorSolverService.ParamSelectionOptions options = new ParameterCompressorSolverService.ParamSelectionOptions();
        public IList<VRCExpressionParameters.Parameter> warnUnusedParams = new List<VRCExpressionParameters.Parameter>();
        public IList<VRCExpressionParameters.Parameter> warnContactParams = new List<VRCExpressionParameters.Parameter>();
        public IList<VRCExpressionParameters.Parameter> warnButtonParams = new List<VRCExpressionParameters.Parameter>();
        public IList<VRCExpressionParameters.Parameter> warnOscOnlyParams = new List<VRCExpressionParameters.Parameter>();

        public string FormatWarnings(int? maxCount = null) {
            var lines = new [] {
                FormatWarnings(Tr("parameterCompressorSolverOutput.theseParamsAreTotally"), warnUnusedParams, maxCount),
                FormatWarnings(Tr("parameterCompressorSolverOutput.theseParamsAreGenerated"), warnContactParams, maxCount),
                FormatWarnings(Tr("parameterCompressorSolverOutput.theseParamsAreUsed"), warnButtonParams, maxCount),
                FormatWarnings(Tr("parameterCompressorSolverOutput.theseParamsCanOnly"), warnOscOnlyParams, maxCount),
            }.NotNull().Join("\n\n");
            if (!string.IsNullOrEmpty(lines)) {
                return Tr("parameterCompressorSolverOutput.wantToImprovePerformance", lines);
            }
            return "";
        }

        [CanBeNull]
        private static string FormatWarnings(string title, IList<VRCExpressionParameters.Parameter> list, int? maxCount) {
            if (list.Count == 0) return null;
            var entries = list.Select(p => $"{p.name} ({ParameterCompressorService.FormatBitsPlural(p.TypeCost())})");
            return title + "\n" + (maxCount.HasValue ? entries.JoinWithMore(maxCount.Value) : entries.Join('\n'));
        }
    }
}
