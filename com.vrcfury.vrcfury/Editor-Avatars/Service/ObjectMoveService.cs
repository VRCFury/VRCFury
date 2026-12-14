using static VF.Localization.VFLocale;
using System;
using System.Linq;
using VF.Builder;
using VF.Injector;
using VF.Utils;

namespace VF.Service {
    /** This builder is responsible for moving objects for other builders. */
    [VFService]
    internal class ObjectMoveService {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly VRCFArmatureCache armatureCache;

        public void Move(
            VFGameObject obj,
            VFGameObject newParent = null,
            string newName = null,
            bool worldPositionStays = true,
            bool removeFromPhysbones = true
        ) {
            if (armatureCache.IsNonEyeBoneParent(obj)) {
                throw new Exception(
                    Tr("objectMoveService.vrcfuryIsTryingTo", obj.name));
            }

            if (newParent != null) {
                if (!newParent.IsSameOrChildOf(avatarObject)) {
                    throw new Exception(
                        Tr(
                            "objectMoveService.vrcfuryCannotMoveOutside",
                            obj.GetDebugPath(),
                            newParent.GetDebugPath(),
                            obj.name
                        ));
                }

                obj.SetParent(newParent, worldPositionStays);
            }

            if (newName != null)
                obj.name = newName;
            obj.EnsureAnimationSafeName();
            if (removeFromPhysbones) PhysboneUtils.RemoveFromPhysbones(obj, true);
        }
    }
}
