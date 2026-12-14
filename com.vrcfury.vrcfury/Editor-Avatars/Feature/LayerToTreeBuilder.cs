using static VF.Localization.VFLocale;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("layerToTreeBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class LayerToTreeBuilder : FeatureBuilder<DirectTreeOptimizer> {
        [FeatureEditor]
        public static VisualElement Editor() {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(
                Tr("layerToTreeBuilder.thisFeatureWillAutomatically")
            ));
            return content;
        }
    }
}
