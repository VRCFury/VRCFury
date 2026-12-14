using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("gizmoBuilder.title")]
    internal class GizmoBuilder : FeatureBuilder<Gizmo> {
        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(Tr("gizmoBuilder.thisAddsAnEditor")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rotation"), Tr("gizmoBuilder.rotation")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("text"), Tr("gizmoBuilder.text")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("sphereRadius"), Tr("gizmoBuilder.sphereRadius")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("arrowLength"), Tr("gizmoBuilder.arrowLength")));
            return content;
        }
    }
}
