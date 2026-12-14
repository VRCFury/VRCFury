using static VF.Localization.VFLocale;
using System.Linq;
using UnityEngine;
using VF.Builder;
using VF.Component;
using VF.Exceptions;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VRC.Dynamics;

namespace VF.Service {
    /**
     * Many of these checks are copied from or modified from the validation checks in the VRCSDK
     */
    [VFService]
    internal class FinalValidationService {
        [VFAutowired] private readonly ExceptionService excService;
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        [VFAutowired] private readonly VFGameObject avatarObject;

        [FeatureBuilderAction(FeatureOrder.Validation)]
        public void Apply() {
            CheckParams();
            CheckContacts();
        }

        private void CheckParams() {
            var count = expressionParams.Count();
            if (count > 8192) {
                excService.ThrowIfActuallyUploading(new SneakyException(
                    Tr("finalValidationService.yourAvatarIsUsing3", count)));
            }
        }

        /**
         * Checks the contact limit after VRCFury has finished generating contacts.
         * https://feedback.vrchat.com/sdk-bug-reports/p/avatar-contact-hard-limit-is-not-documented-or-sdk-enforced
         */
        private void CheckContacts() {
            var contacts = avatarObject.GetComponentsInSelfAndChildren<ContactBase>().ToArray();
            var contactLimit = 256;
            if (contacts.Length > contactLimit) {
                // var contactPaths = contacts
                //     .Select(c => c.owner().GetPath(avatarObject))
                //     .OrderBy(path => path);
                // Debug.Log("Contact report:\n" + contactPaths.Join('\n'));
                var usesSps = avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticPlug>().Any()
                              || avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>().Any();
                if (usesSps) {
                    excService.ThrowIfActuallyUploading(new SneakyException(
                        Tr(
                            "finalValidationService.yourAvatarIsUsing2",
                            contacts.Length,
                            contactLimit
                        )));
                } else {
                    excService.ThrowIfActuallyUploading(new SneakyException(
                        Tr(
                            "finalValidationService.yourAvatarIsUsing",
                            contacts.Length,
                            contactLimit
                        )));
                }
            }
        }
    }
}
