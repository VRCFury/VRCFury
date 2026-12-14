using static VF.Localization.VFLocale;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Actions;
using VF.Feature.Base;
using VF.Model;
using VF.Model.StateAction;
using VF.Utils;

namespace VF.Inspector {

    [CustomPropertyDrawer(typeof(VF.Model.State))]
    internal class VRCFuryActionSetDrawer : PropertyDrawer {
        public static Func<VFGameObject, State, VisualElement> renderDebugInfo;

        public override VisualElement CreatePropertyGUI(SerializedProperty property) {
            return render(property);
        }

        public static VisualElement render(
            SerializedProperty prop,
            string myLabel = null,
            int labelWidth = 100,
            string tooltip = null,
            bool showDebugInfo = true
        ) {
            var container = new VisualElement();
            container.AddToClassList("vfState");

            var list = prop.FindPropertyRelative("actions");

            void OnPlus() {
                var menu = new GenericMenu();
                foreach (var menuItem in FeatureFinder.GetAllFeaturesForMenu<ActionBuilder>()) {
                    menu.AddItem(new GUIContent(menuItem.title), false, () => {
                        var instance = Activator.CreateInstance(menuItem.modelType);
                        if (instance is BlendShapeAction blendshape) blendshape.allRenderers = false;
                        VRCFuryEditorUtils.AddToList(list, entry => entry.managedReferenceValue = instance);
                    });
                }
                menu.ShowAsContext();
            }

            var body = VRCFuryEditorUtils.List(
                list,
                onPlus: OnPlus,
                emptyAddLabel: Tr("vrcFuryActionSetDrawer.addAction")
            );
            container.Add(VRCFuryEditorUtils.AssembleProp(
                myLabel,
                tooltip,
                body,
                isCheckbox: false,
                forceLabelOnOwnLine: true,
                labelWidth: labelWidth
            ));
            
            if (showDebugInfo && renderDebugInfo != null) {
                container.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                    var actionSet = prop.GetObject() as State;
                    if (actionSet == null) return new VisualElement();
                    var gameObject = prop.serializedObject.GetGameObject();
                    return renderDebugInfo(gameObject, actionSet);
                }));
            }

            return container;
        }
    }

}
