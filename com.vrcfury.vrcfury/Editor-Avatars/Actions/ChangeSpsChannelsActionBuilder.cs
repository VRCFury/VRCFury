using static VF.Localization.VFLocale;
using UnityEditor;
using JetBrains.Annotations;
using UnityEngine.UIElements;
using VF.Component;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("changeSpsChannelsActionBuilder.title")]
    internal class ChangeSpsChannelsActionBuilder : ActionBuilder<ChangeSpsChannelsAction> {
        [VFAutowired] [CanBeNull] private readonly ChangeSpsChannelsService channels;

        public VFClip Build(ChangeSpsChannelsAction model, bool debugMode) {
            return debugMode || channels == null || !BuildTargetUtils.IsDesktop() ? NewClip() : channels.Request(model);
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();
            var target = prop.FindPropertyRelative("target");
            content.Add(VRCFuryEditorUtils.Prop(target, Tr("changeSpsChannelsActionBuilder.socketPlug")));
            content.Add(VRCFuryEditorUtils.Warn(Tr("changeSpsChannelsActionBuilder.warningThisActionAdds")));
            UnityEngine.Component ResolveTarget() {
                var obj = target.objectReferenceValue as UnityEngine.GameObject;
                if (obj == null) return null;
                var plug = obj.GetComponent<VRCFuryHapticPlug>();
                var socket = obj.GetComponent<VRCFuryHapticSocket>();
                if ((plug == null) == (socket == null)) return null;
                return plug != null ? (UnityEngine.Component)plug : socket;
            }

            UnityEngine.Component displayedTarget = null;
            content.Add(VRCFuryEditorUtils.RefreshOnTrigger(() => {
                displayedTarget = ResolveTarget();
                if (displayedTarget == null)
                    return VRCFuryEditorUtils.Info(Tr("changeSpsChannelsActionBuilder.selectAnObjectWith"));
                return VRCFuryHapticPlugEditor.SpsChannelsEditor(
                    displayedTarget,
                    prop.FindPropertyRelative("channelSettings")
                );
            }, prop.serializedObject, out var refresh));
            content.TrackProperty(target, _ => refresh());
            content.TrackEditorChanges(() => {
                if (!ReferenceEquals(displayedTarget, ResolveTarget())) refresh();
            });
            return content;
        }
    }
}
