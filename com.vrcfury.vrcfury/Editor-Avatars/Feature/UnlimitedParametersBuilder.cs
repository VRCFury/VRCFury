using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureAlias("unlimitedParametersBuilder.oldTitle")]
    [FeatureTitle("unlimitedParametersBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    [FeatureFailWhenAdded(
        "unlimitedParametersBuilder.unavailable"
    )]
    internal class UnlimitedParametersBuilder : FeatureBuilder<UnlimitedParameters> {
        [FeatureEditor]
        public static VisualElement Editor() {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Error(
                Tr("unlimitedParametersBuilder.thisComponentIsDeprecated")));
            return content;
        }
    }
}
