using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Model.Feature;

namespace VF.Feature {
    [FeatureTitle("worldConstraintBuilder.title")]
    [FeatureFailWhenAdded(
        "worldConstraintBuilder.unavailable"
    )]
    internal class WorldConstraintBuilder : FeatureBuilder<WorldConstraint> {
        [FeatureEditor]
        public static VisualElement Editor() {
            return new VisualElement();
        }
    }
}
