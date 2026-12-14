using static VF.Localization.VFLocale;
using System.Linq;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    /**
     * If an AAP is marked as "synced" in the VRCSDK parameters list, it will break things:
     * 1. The parameter compressor will always think the parameter has changed, because the diff will be comparing the
     * current AAP with the last synced value (which is not the aap)
     * 2. It wastes parameter space because the value will always be overridden by 
     */
    [VFService]
    internal class DisableSyncForAapsService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly WorkLogService workLog;
        private VFAvatarController fx => controllers.GetFx();
        [VFAutowired] private readonly ExpressionParamsService expressionParams;

        [FeatureBuilderAction(FeatureOrder.DisableSyncForAaps)]
        public void Apply() {
            var vrcfDrivenAaps = new AnimatorIterator.Clips().From(fx)
                .SelectMany(clip => clip.GetAnimatedParameters())
                .ToHashSet();

            foreach (var param in expressionParams) {
                if (vrcfDrivenAaps.Contains(param.name)) {
                    workLog.AddNote(Tr("disableSyncForAapsService.disabledNetworkSyncFor", param.name));
                    param.Unsynced();
                }
            }
        }
    }
}
