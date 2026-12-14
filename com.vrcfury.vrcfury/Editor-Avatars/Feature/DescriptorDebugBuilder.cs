using static VF.Localization.VFLocale;
using System.Linq;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Feature {
    [FeatureTitle("descriptorDebugBuilder.title")]
    internal class DescriptorDebugBuilder : FeatureBuilder<DescriptorDebug> {

        [FeatureEditor]
        public static VisualElement Editor(VFGameObject avatarObject) {
            var output = new VisualElement();
            output.Add(VRCFuryEditorUtils.Info(
                Tr("descriptorDebugBuilder.thisComponentDisplaysVrcfury")
                ));
            
            if (avatarObject != null) {
                var avatar = avatarObject.GetComponent<VRCAvatarDescriptor>();
                if (avatar != null) {
                    var controllers = VRCAvatarUtils.GetAllControllers(avatar)
                        .Select(c => c.controller)
                        .NotNull()
                        .ToList();
                    foreach (var warning in VrcfAnimationDebugInfo.BuildDebugInfo(controllers, avatarObject)) {
                        output.Add(warning);
                    }
                }
            }

            return output;
        }
    }
}
