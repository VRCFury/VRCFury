using static VF.Localization.VFLocale;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Utils;

namespace VF.Inspector {

    [CustomPropertyDrawer(typeof(VF.Model.StateAction.Action))]
    internal class VRCFuryActionDrawer : PropertyDrawer {
        public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
            var el = new VisualElement();
            el.AddToClassList("vfAction");
            el.Add(Render(prop));
            return el;
        }

        private static VisualElement Render(SerializedProperty prop) {
            var col = new VisualElement();
            
            var el = RenderInner(prop);
            col.Add(el);
            
            var desktopActive = prop.FindPropertyRelative("desktopActive");
            var androidActive = prop.FindPropertyRelative("androidActive");
            col.AddManipulator(new ContextualMenuManipulator(e => {
                var desktopOnly = Tr("vrcFuryActionDrawer.desktopOnly");
                if (e.menu.MenuItems().OfType<DropdownMenuAction>().Any(i => i.name == desktopOnly)) {
                    return;
                }
                if (e.menu.MenuItems().Count > 0) {
                    e.menu.AppendSeparator();
                }
                e.menu.AppendAction(desktopOnly, a => {
                    desktopActive.boolValue = !desktopActive.boolValue;
                    androidActive.boolValue = false;
                    prop.serializedObject.ApplyModifiedProperties();
                }, desktopActive.boolValue ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
                e.menu.AppendAction(Tr("vrcFuryActionDrawer.questAndroidIosOnly"), a => {
                    androidActive.boolValue = !androidActive.boolValue;
                    desktopActive.boolValue = false;
                    prop.serializedObject.ApplyModifiedProperties();
                }, androidActive.boolValue ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }));
            
            col.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var row = new VisualElement().Row().FlexWrap();

                void AddFlag(string tag) {
                    var flag = new Label(tag);
                    flag.style.width = StyleKeyword.Auto;
                    flag.style.backgroundColor = new Color(1f, 1f, 1f, 0.1f);
                    flag.style.borderTopRightRadius = 5;
                    flag.style.marginRight = 5;
                    flag.Padding(2, 4);
                    row.Add(flag);
                }
                
                if (desktopActive.boolValue) AddFlag(Tr("vrcFuryActionDrawer.desktopOnly"));
                if (androidActive.boolValue) AddFlag(Tr("vrcFuryActionDrawer.questAndroidIosOnly"));

                return row;
            }, desktopActive, androidActive));

            return col;
        }
        
        private static VisualElement RenderInner(SerializedProperty prop) {
            return FeatureFinder.RenderFeatureEditor(prop, (title, body, builderType) => {
                var output = new VisualElement();
                if (builderType?.GetCustomAttribute<FeatureHideTitleInEditorAttribute>() == null)
                    output.Add(Title(title));
                output.Add(body);
                return output;
            });
        }

        public static VisualElement Title(string title) {
            return new Label(title).Bold();
        }
    }

}
