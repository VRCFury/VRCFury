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
        internal static string GetModeLabel(string name) => name switch {
            nameof(FixWriteDefaults.FixWriteDefaultsMode.Auto) => Tr("fixWriteDefaultsBuilder.modeAuto"),
            nameof(FixWriteDefaults.FixWriteDefaultsMode.ForceOn) => Tr("fixWriteDefaultsBuilder.modeForceOn"),
            nameof(FixWriteDefaults.FixWriteDefaultsMode.ForceOff) => Tr("fixWriteDefaultsBuilder.modeForceOff"),
            nameof(FixWriteDefaults.FixWriteDefaultsMode.Disabled) => Tr("fixWriteDefaultsBuilder.modeDisabled"),
            _ => null
        };

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var container = new VisualElement();
            container.Add(VRCFuryEditorUtils.Info(
                Tr("fixWriteDefaultsBuilder.thisFeatureAttemptsTo")));
            container.Add(VRCFuryEditorUtils.Prop(
                prop.FindPropertyRelative("mode"),
                Tr("fixWriteDefaultsBuilder.fixMode"),
                formatEnum: GetModeLabel
            ));
            container.Add(VRCFuryEditorUtils.Info(
                Tr("fixWriteDefaultsBuilder.autoWillForceAll")));
            
            var avatar = avatarObject.GetComponent<VRCAvatarDescriptor>();
            if (avatar == null) {
                container.Add(VRCFuryEditorUtils.DebugBox(Tr("fixWriteDefaultsBuilder.noAvatarDescriptor")));
            } else {
                var analysis = FixWriteDefaultsService.DetectExistingWriteDefaults(avatar);
                string ModeValue(bool enabled) => Tr(
                    enabled ? "fixWriteDefaultsBuilder.writeDefaultsOn" : "fixWriteDefaultsBuilder.writeDefaultsOff"
                );
                var output = new List<string> {
                    Tr(
                        "fixWriteDefaultsBuilder.autoMode",
                        ModeValue(analysis.shouldBeOnIfWeAreInControl)
                    ),
                    Tr(
                        "fixWriteDefaultsBuilder.disabledComplianceMode",
                        ModeValue(analysis.shouldBeOnIfWeAreNotInControl)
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
