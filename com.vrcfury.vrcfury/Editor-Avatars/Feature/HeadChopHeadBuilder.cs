using static VF.Localization.VFLocale;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Feature {
    [FeatureTitle("headChopHeadBuilder.title")]
    internal class HeadChopHeadBuilder : FeatureBuilder<HeadChopHead> {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly Func<VFGameObject> componentObject;
        [VFAutowired] private readonly VRCFArmatureCache armatureCache;

        [FeatureBuilderAction]
        public void Apply() {
#if VRCSDK_HAS_HEAD_CHOP
            var chop = componentObject().GetComponent<VRCHeadChop>();
            if (chop == null) {
                throw new Exception(Tr("headChopHeadBuilder.objectDoesNotContain"));
            }
            if (chop.targetBones.Length != 1) {
                throw new Exception(Tr("headChopHeadBuilder.vrcHeadChopComponent"));
            }

            chop.targetBones[0].transform =
                armatureCache.FindBoneOnArmatureOrException(HumanBodyBones.Head);
#else
            throw new Exception(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired);
#endif
        }

        [FeatureEditor]
        public static VisualElement Builder(SerializedProperty prop) {
            return VRCFuryEditorUtils.Info(
                Tr("headChopHeadBuilder.thisComponentForcesA"));
        }
    }
}
