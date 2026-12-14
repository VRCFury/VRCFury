using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Feature {
    [FeatureTitle("applyDuringUploadBuilder.title")]
    internal class ApplyDuringUploadBuilder : FeatureBuilder<ApplyDuringUpload> {
        [VFAutowired] private readonly RestingStateService restingState;
        [VFAutowired] private readonly ActionClipService actionClipService;
        
        [FeatureBuilderAction(FeatureOrder.ApplyDuringUpload)]
        public void Apply() {
            var clip = actionClipService.LoadStateAdv("applyDuringUpload", model.action);
            restingState.ApplyClipToRestingState(
                clip.onClip.EvaluateMotion(1).FlattenToClip(VFMotionFlattenMode.DefaultVisibleClips)
            );
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();

            content.Add(VRCFuryEditorUtils.Info(
                Tr("applyDuringUploadBuilder.theFollowingActionsWill")));
            
            content.Add(VRCFuryEditorUtils.Info(
                Tr("applyDuringUploadBuilder.noteTurnOnToggles")));

            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("action")));

            return content;
        }
    }
}
