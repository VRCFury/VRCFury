using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("changeSpsTagActionBuilder.title")]
    [FeatureHideInMenu]
    internal class ChangeSpsTagActionBuilder : ActionBuilder<ChangeSpsTagAction> {
        public VFClip Build(ChangeSpsTagAction model, bool debugMode) => NewClip();

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) => VRCFuryEditorUtils.Warn(
            Tr("changeSpsTagActionBuilder.thisLegacyActionHas"));
    }
}
