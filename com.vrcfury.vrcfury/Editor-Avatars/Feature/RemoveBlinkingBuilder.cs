using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("removeBlinkingBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class RemoveBlinkingBuilder : FeatureBuilder<RemoveBlinking> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Info(
                Tr("removeBlinkingBuilder.thisFeatureWillDisable"));
        }
    }
}
