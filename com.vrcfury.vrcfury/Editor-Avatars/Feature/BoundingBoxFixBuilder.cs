using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("boundingBoxFixBuilder.title")]
    [FeatureFailWhenAdded(
        "boundingBoxFixBuilder.unavailable"
    )]
    internal class BoundingBoxFixBuilder : FeatureBuilder<BoundingBoxFix2> {
        [FeatureEditor]
        public static VisualElement Editor() {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Error(
                Tr("boundingBoxFixBuilder.thisComponentIsDeprecated")));
            return content;
        }
    }
}
