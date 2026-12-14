using static VF.Localization.VFLocale;
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;
using VRC.Dynamics;
using Object = UnityEngine.Object;

namespace VF.Feature {
    [FeatureTitle("constraintRetargetBuilder.title")]
    internal class ConstraintRetargetBuilder : FeatureBuilder<ConstraintRetarget> {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly Func<VFGameObject> componentObject;
        [VFAutowired] private readonly VRCFArmatureCache armatureCache;

        [FeatureBuilderAction]
        public void Apply() {
#if VRCSDK_HAS_VRCCONSTRAINTS
            var constraints = componentObject().GetComponents<VRCConstraintBase>();
            if (!constraints.Any()) {
                throw new Exception(Tr("constraintRetargetBuilder.objectDoesNotContain"));
            }

            VFGameObject newTarget;
            if (model.bone == HumanBodyBones.LastBone) {
                newTarget = armatureCache.FindBoneOnArmatureOrNull(HumanBodyBones.Hips)?.parent;
            } else {
                newTarget = armatureCache.FindBoneOnArmatureOrNull(model.bone);
            }

            foreach (var c in constraints) {
                if (newTarget == null) Object.DestroyImmediate(c);
                else c.TargetTransform = newTarget;
            }
#else
            throw new Exception(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired);
#endif
        }

        [FeatureEditor]
        public static VisualElement Builder(SerializedProperty prop) {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(
                Tr("constraintRetargetBuilder.thisComponentMakesA")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("bone"), Tr("constraintRetargetBuilder.boneToTarget")));
            return content;
        }
    }
}
