using static VF.Localization.VFLocale;
using System;
using UnityEditor;
using VF.Hooks;
using VF.Injector;

namespace VF.Service {
    [VFService]
    internal class ExceptionService {
        [VFAutowired] private readonly GlobalsService globals;

        public void ThrowIfActuallyUploading(Exception e) {
            if (IsActuallyUploadingHook.Get()) {
                throw e;
            }
            
            EditorUtility.DisplayDialog(
                Tr("exceptionService.warning"),
                Tr(
                    "exceptionService.avatarWouldHaveFailed",
                    globals.avatarObject.name,
                    e.Message
                ),
                Tr("common.ok")
            );
        }
    }
}
