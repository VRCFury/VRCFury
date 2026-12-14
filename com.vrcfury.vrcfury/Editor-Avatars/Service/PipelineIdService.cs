using static VF.Localization.VFLocale;
using JetBrains.Annotations;
using VF.Exceptions;
using VF.Hooks;
using VF.Injector;
using VF.Utils;
using VRC.Core;

namespace VF.Service {
    [VFService]
    internal class PipelineIdService {
        private readonly VFGameObject avatarObject;

        public PipelineIdService(VFGameObject avatarObject) {
            this.avatarObject = avatarObject;
        }

        [CanBeNull]
        public string Get() {
            var id = avatarObject.GetComponent<PipelineManager>().NullSafe()?.blueprintId;
            if (!string.IsNullOrWhiteSpace(id)) return id;
            if (IsActuallyUploadingHook.IsPublishing()) {
                throw new VRCFBuilderException(
                    Tr("pipelineIdService.cannotPublishBecauseIts", avatarObject.name)
                );
            }
            return null;
        }
    }
}
