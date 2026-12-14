using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {

    [FeatureTitle("avatarScaleBuilder.title")]
    [FeatureRootOnly]
    [FeatureHideInMenu]
    internal class AvatarScaleBuilder : FeatureBuilder<AvatarScale2> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Error(
                Tr("avatarScaleBuilder.thisAvatarScaleFeature")
            );
        }
    }

}
