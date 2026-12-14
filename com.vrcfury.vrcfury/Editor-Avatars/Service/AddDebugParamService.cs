using static VF.Localization.VFLocale;
using System.Linq;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Utils;

namespace VF.Service {
    [VFService]
    internal class AddDebugParamService {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ExpressionParamsService paramz;
        [VFAutowired] private readonly FixWriteDefaultsService fixWriteDefaultsService;
        [VFAutowired] private readonly WorkLogService workLog;
        
        [FeatureBuilderAction(FeatureOrder.AddDebugVrcParameter)]
        public void Apply() {
            var (report, parts) = VrcfDebugLine.GetBuildInfo(avatarObject, fixWriteDefaultsService.IsStillBroken());
            workLog.AddSection(Tr("addDebugParamService.buildInfo"), report);

            if (!VRCExpressionParameterExtensions.SupportsUnsynced()) {
                return;
            }

            var newParams = parts.Select(part => ExpressionParam.Create("VF " + part).Bool().Unsynced());

            paramz.SetParameters(newParams.Concat(paramz));
        }
    }
}
