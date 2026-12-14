using static VF.Localization.VFLocale;
using com.vrcfury.udon.Components;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Builder.Haptics;
using VF.Component;
using VF.Hooks;
using VF.Utils;

namespace VF.Inspector {
    [CustomEditor(typeof(UdonDiInjectField), true)]
    internal class UdonDiInjectFieldEditor : VRCFuryComponentEditor<UdonDiInjectField> {
        [VFInit]
        private static void Init() {
            AddComponentHook.RegisterComponent<UdonDiInjectField>(() => Tr("udonDiInjectFieldEditor.title"));
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, UdonDiInjectField target) {
            var c = new VisualElement();
            c.Add(VRCFuryEditorUtils.Info(
                Tr("udonDiInjectFieldEditor.theGivenTargetField")));
            c.Add(VRCFuryEditorUtils.Prop(
                serializedObject.FindProperty("targetField"),
                Tr("udonDiInjectFieldEditor.fieldOnThisObject")
            ));
            var matchAllProp = serializedObject.FindProperty("matchAll");
            var sourceMode = new RadioButtonGroup(Tr("udonDiInjectFieldEditor.componentSource")) {
                choices = new List<string> {
                    Tr("udonDiInjectFieldEditor.udondiRegisteredComponentsOnly"),
                    Tr("udonDiInjectFieldEditor.allComponentsOfType")
                }
            };
            sourceMode.SetValueWithoutNotify(matchAllProp.boolValue ? 1 : 0);

            var registeredName = VRCFuryEditorUtils.Prop(
                serializedObject.FindProperty("registeredName"),
                Tr("udonDiInjectFieldEditor.idOfRegisteredComponent")
            );
            registeredName.style.display = matchAllProp.boolValue ? DisplayStyle.None : DisplayStyle.Flex;

            sourceMode.RegisterValueChangedCallback(evt => {
                matchAllProp.boolValue = evt.newValue == 1;
                serializedObject.ApplyModifiedProperties();
                registeredName.style.display = matchAllProp.boolValue ? DisplayStyle.None : DisplayStyle.Flex;
            });

            c.Add(sourceMode);
            c.Add(registeredName);
            return c;
        }
    }
}
