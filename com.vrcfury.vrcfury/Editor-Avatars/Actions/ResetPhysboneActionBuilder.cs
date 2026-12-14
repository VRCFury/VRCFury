using static VF.Localization.VFLocale;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("resetPhysboneActionBuilder.title")]
    [FeatureHideTitleInEditor]
    internal class ResetPhysboneActionBuilder : ActionBuilder<ResetPhysboneAction> {
        [VFAutowired] [CanBeNull] private readonly PhysboneResetService physboneResetService;

        public VFClip Build(ResetPhysboneAction model, string actionName) {
            var onClip = NewClip();
            if (model.physBone != null && physboneResetService != null) {
                var param = physboneResetService.CreatePhysBoneResetter(model.physBone.owner(), actionName);
                onClip.SetAap(param, 1);
            }
            return onClip;
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var row = new VisualElement().Row();
            row.Add(VRCFuryActionDrawer.Title(Tr("resetPhysboneActionBuilder.resetPhysbone")).FlexBasis(100));
            row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("physBone")).FlexGrow(1));
            return row;
        }
    }
}
