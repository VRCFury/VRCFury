using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("blendshapeActionBuilder.title")]
    internal class BlendshapeActionBuilder : ActionBuilder<BlendShapeAction> {
        [VFAutowired] private readonly VFGameObject avatarObject;

        public VFClip Build(BlendShapeAction model) {
            var onClip = NewClip();
            var foundOne = false;
            foreach (var skin in avatarObject.GetComponentsInSelfAndChildren<SkinnedMeshRenderer>()) {
                if (!model.allRenderers && model.renderer != skin) continue;
                if (!skin.HasBlendshape(model.blendShape)) continue;
                foundOne = true;
                onClip.SetCurve(skin, "blendShape." + model.blendShape, model.blendShapeValue);
            }
            if (!foundOne) {
                //Debug.LogWarning("BlendShape not found: " + blendShape.blendShape);
            }
            return onClip;
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var content = new VisualElement();

            var allRenderersProp = prop.FindPropertyRelative("allRenderers");
            var rendererProp = prop.FindPropertyRelative("renderer");
            content.Add(MaterialPropertyActionBuilder.RendererSelector(allRenderersProp, rendererProp));

            var row = new VisualElement().Row();
            var blendshapeProp = prop.FindPropertyRelative("blendShape");
            row.Add(VRCFuryEditorUtils.Prop(blendshapeProp, Tr("blendshapeActionBuilder.blendshape")).FlexGrow(1));
            var selectButton = new Button(SelectButtonPress) { text = Tr("blendshapeActionBuilder.search") };
            row.Add(selectButton);
            content.Add(row);

            var valueProp = prop.FindPropertyRelative("blendShapeValue");
            var valueField = new FloatField();
            valueField.SetValueWithoutNotify(valueProp.floatValue);
            valueField.TrackProperty(valueProp, p => valueField.SetValueWithoutNotify(p.floatValue));
            valueField.RegisterValueChangedCallback(e => {
                var weight = Mathf.Clamp(e.newValue, 0, 100);
                valueField.SetValueWithoutNotify(weight);
                valueProp.floatValue = weight;
                valueProp.serializedObject.ApplyModifiedProperties();
            });
            content.Add(VRCFuryEditorUtils.Prop(null, Tr("blendshapeActionBuilder.value"), fieldOverride: valueField));

            void SelectButtonPress() {
                var allRenderers = allRenderersProp.boolValue;
                var singleRenderer = rendererProp.objectReferenceValue as Renderer;
                var skins = avatarObject.GetComponentsInSelfAndChildren<SkinnedMeshRenderer>()
                    .Where(skin => allRenderers || skin == singleRenderer)
                    .ToArray();
                ShowBlendshapeSearchWindow(skins, value => {
                    blendshapeProp.stringValue = value;
                    blendshapeProp.serializedObject.ApplyModifiedProperties();
                });
            }

            return content;
        }
        
        public static void ShowBlendshapeSearchWindow(IList<SkinnedMeshRenderer> skins, Action<string> onSelect) {
            var window = new VrcfSearchWindow(Tr("blendshapeActionBuilder.blendshapes"));

            var shapes = new Dictionary<string, string>();
            foreach (var skin in skins) {
                foreach (var bs in skin.GetBlendshapeNames()) {
                    if (shapes.ContainsKey(bs)) {
                        shapes[bs] += ", " + skin.owner().name;
                    } else {
                        shapes[bs] = skin.owner().name;
                    }
                }
            }

            var mainGroup = window.GetMainGroup();
            foreach (var entry in shapes.OrderBy(entry => entry.Key)) {
                mainGroup.Add(entry.Key + " (" + entry.Value + ")", entry.Key);
            }
                    
            window.Open(onSelect);
        }
    }
}
