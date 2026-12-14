using static VF.Localization.VFLocale;
using com.vrcfury.udon.Components;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Hooks;
using VF.Utils;

namespace VF.Inspector {
    [CustomEditor(typeof(UdonDiRegister), true)]
    internal class UdonDiRegisterEditor : VRCFuryComponentEditor<UdonDiRegister> {
        [VFInit]
        private static void Init() {
            AddComponentHook.RegisterComponent<UdonDiRegister>(() => Tr("udonDiRegisterEditor.title"));
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, UdonDiRegister target) {
            var c = new VisualElement();
            c.Add(VRCFuryEditorUtils.Info(
                Tr("udonDiRegisterEditor.theUdonComponentOn", AddComponentHook.GetComponentTitle(typeof(UdonDiInjectField)))));
            c.Add(VRCFuryEditorUtils.Prop(
                serializedObject.FindProperty("registeredName"),
                Tr("udonDiRegisterEditor.registeredIdLeaveEmpty")
            ));
            return c;
        }
    }
}
