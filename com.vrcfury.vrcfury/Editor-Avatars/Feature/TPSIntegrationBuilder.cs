using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("tpsIntegrationBuilder.title")]
    [FeatureRootOnly]
    [FeatureHideInMenu]
    internal class TPSIntegrationBuilder : FeatureBuilder<TPSIntegration2> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Error(Tr("tpsIntegrationBuilder.thisFeatureIsDeprecated"));
        }
    }
}
