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

    [FeatureTitle("talkingBuilder.title")]
    internal class TalkingBuilder : FeatureBuilder<Talking> {
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly ControllersService controllers;
        private VFAvatarController fx => controllers.GetFx();

        [FeatureBuilderAction]
        public void Apply() {
            var layer = fx.NewLayer("Talk Glow");
            var clip = actionClipService.LoadState("TalkGlow", model.state);
            var off = layer.NewState("Off");
            var on = layer.NewState("On").WithAnimation(clip);

            off.TransitionsTo(on).When(fx.Viseme().IsGreaterThan(9));
            on.TransitionsTo(off).When(fx.Viseme().IsLessThan(10));
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(Tr("talkingBuilder.thisFeatureWillActivate")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("state")));
            return content;
        }
    }

}
