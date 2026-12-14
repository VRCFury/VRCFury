using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("overrideMenuSettingsBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class OverrideMenuSettingsBuilder : FeatureBuilder<OverrideMenuSettings> {

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var c = new VisualElement();
            c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("nextText"), Tr("overrideMenuSettingsBuilder.nextText")));
            c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("nextIcon"), Tr("overrideMenuSettingsBuilder.nextIcon")));
            return c;
        }
    }
}
