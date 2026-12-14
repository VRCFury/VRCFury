using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Feature {
    [FeatureTitle("reorderMenuItemBuilder.title")]
    [FeatureRootOnly]
    internal class ReorderMenuItemBuilder : FeatureBuilder<ReorderMenuItem> {

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(Tr("reorderMenuItemBuilder.thisFeatureWillChange")));

            var pathProp = prop.FindPropertyRelative("path");
            content.Add(MoveMenuItemBuilder.SelectButton(avatarObject, false, pathProp));

            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("position"), Tr("reorderMenuItemBuilder.newPosition"),
                tooltip: Tr("reorderMenuItemBuilder.thisIsThePosition")
            ));
            return content;
        }
    }
}
