using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("ogbIntegrationBuilder.title")]
    [FeatureHideInMenu]
    internal class OGBIntegrationBuilder : FeatureBuilder<OGBIntegration2> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Error(Tr("ogbIntegrationBuilder.thisFeatureIsDeprecated"));
        }
    }
}
