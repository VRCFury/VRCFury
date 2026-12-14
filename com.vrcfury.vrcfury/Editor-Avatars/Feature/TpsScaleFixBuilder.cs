using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("tpsScaleFixBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    [FeatureHideInMenu]
    internal class TpsScaleFixBuilder : FeatureBuilder<TpsScaleFix> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Error(Tr("tpsScaleFixBuilder.thisFeatureIsDeprecated"));
        }
    }
}
