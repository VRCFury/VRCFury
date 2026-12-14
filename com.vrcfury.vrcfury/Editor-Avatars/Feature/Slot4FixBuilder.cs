using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("slot4FixBuilder.title")]
    [FeatureHideInMenu]
    internal class Slot4FixBuilder : FeatureBuilder<Slot4Fix> {

        [FeatureEditor]
        public static VisualElement Editor() {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Error(Tr("slot4FixBuilder.thisFeatureIsDeprecated")));
            return content;
        }
    }
}
