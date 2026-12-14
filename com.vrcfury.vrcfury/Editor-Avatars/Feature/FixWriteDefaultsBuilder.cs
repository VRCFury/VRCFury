using static VF.Localization.VFLocale;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Feature {
    [FeatureTitle("fixWriteDefaultsBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class FixWriteDefaultsBuilder : FeatureBuilder<FixWriteDefaults> {

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var container = new VisualElement();
            container.Add(VRCFuryEditorUtils.Info(
                Tr("fixWriteDefaultsBuilder.thisFeatureAttemptsTo")));
            container.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("mode"), Tr("fixWriteDefaultsBuilder.fixMode")));
            container.Add(VRCFuryEditorUtils.Info(
                Tr("fixWriteDefaultsBuilder.autoWillForceAll")));
            
            var avatar = avatarObject.GetComponent<VRCAvatarDescriptor>();
            if (avatar == null) {
                container.Add(VRCFuryEditorUtils.DebugBox(Tr("fixWriteDefaultsBuilder.noAvatarDescriptor")));
            } else {
                var analysis = FixWriteDefaultsService.DetectExistingWriteDefaults(avatar);
                var output = new List<string> {
                    Tr(
                        "fixWriteDefaultsBuilder.autoMode",
                        (analysis.shouldBeOnIfWeAreInControl ? "WD on" : "WD off")
                    ),
                    Tr(
                        "fixWriteDefaultsBuilder.disabledComplianceMode",
                        (analysis.shouldBeOnIfWeAreNotInControl ? "WD on" : "WD off")
                    ),
                    "",
                    Tr("fixWriteDefaultsBuilder.debugInfo", analysis.debugInfo)
                };
                if (analysis.isBroken) {
                    output.Add("");
                    output.Add(Tr("fixWriteDefaultsBuilder.avatarBaseHasBroken"));
                    output.Add(Tr("fixWriteDefaultsBuilder.hereAreTheStates"));
                    output.Add(analysis.weirdStates.JoinWithMore(20));
                }
                container.Add(VRCFuryEditorUtils.DebugBox(output.Join('\n')));
            }
            
            return container;
        }
    }
}
