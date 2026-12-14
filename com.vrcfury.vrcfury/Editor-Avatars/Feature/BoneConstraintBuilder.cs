using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model;
using VF.Model.Feature;
using VF.Service;

namespace VF.Feature {

    [FeatureTitle("boneConstraintBuilder.title")]
    [FeatureHideInMenu]
    internal class BoneConstraintBuilder : FeatureBuilder<BoneConstraint> {
        [VFAutowired] private readonly GlobalsService globals;

        [FeatureBuilderAction]
        public void Link() {
            globals.addOtherFeature(new ArmatureLink {
                propBone = model.obj,
                linkTo = { new ObjectReference { bone = model.bone }},
                alignPosition = true,
                alignRotation = true,
                alignScale = true,
                recursive = false
            });
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var container = new VisualElement();
            
            container.Add(VRCFuryEditorUtils.Error(
                Tr("boneConstraintBuilder.thisFeatureIsDeprecated")));
            
            container.Add(VRCFuryEditorUtils.Info(
                Tr("boneConstraintBuilder.addsAParentConstraint")));
            
            container.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("obj"), Tr("boneConstraintBuilder.objectInProp")));
            container.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("bone"), Tr("boneConstraintBuilder.avatarBone")));
            return container;
        }

    }
}
