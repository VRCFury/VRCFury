using static VF.Localization.VFLocale;
using com.vrcfury.udon.Components;
using UnityEditor;
using UnityEngine.UIElements;

namespace VF.Inspector {
    [CustomEditor(typeof(UdonDiRegister), true)]
    internal class UdonDiRegisterEditor : VRCFuryComponentEditor<UdonDiRegister> {
        protected override VisualElement CreateEditor(SerializedObject serializedObject, UdonDiRegister target) {
            var c = new VisualElement();
            c.Add(VRCFuryEditorUtils.Info(
                Tr("udonDiRegisterEditor.theUdonComponentOn")));
            c.Add(VRCFuryEditorUtils.Prop(
                serializedObject.FindProperty("registeredName"),
                Tr("udonDiRegisterEditor.registeredIdLeaveEmpty")
            ));
            return c;
        }
    }
}
