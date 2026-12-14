using static VF.Localization.VFLocale;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("poiyomiUVTileActionBuilder.title")]
    internal class PoiyomiUVTileActionBuilder : ActionBuilder<PoiyomiUVTileAction> {

        public VFClip Build(PoiyomiUVTileAction model) {
            return MakeClip(model, 0);
        }
        public VFClip BuildOff(PoiyomiUVTileAction model) {
            return MakeClip(model, 1);
        }

        private VFClip MakeClip(PoiyomiUVTileAction model, int value) {
            var clip = NewClip();
            var renderer = model.renderer;
            if (renderer == null) return clip;
            if (model.row > 3 || model.row < 0 || model.column > 3 || model.column < 0) {
                throw new ArgumentException(Tr("poiyomiUVTileActionBuilder.poiyomiUvTileRows"));
            }
            var matProp = model.dissolve ? "_UVTileDissolveAlpha_Row" : "_UDIMDiscardRow";
            matProp += $"{model.row}_{(model.column)}";
            if (model.renamedMaterial != "")
                matProp += $"_{model.renamedMaterial}";
            var propertyName = $"material.{matProp}";
            clip.SetCurve(renderer, propertyName, value);
            return clip;
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();

            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("renderer"), Tr("poiyomiUVTileActionBuilder.renderer")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("row"), Tr("poiyomiUVTileActionBuilder.row")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("column"), Tr("poiyomiUVTileActionBuilder.column")));

            var adv = new Foldout {
                text = Tr("poiyomiUVTileActionBuilder.advancedUvTileOptions"),
                value = false
            };
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("dissolve"), Tr("poiyomiUVTileActionBuilder.useUvTileDissolve")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("renamedMaterial"), Tr("poiyomiUVTileActionBuilder.renamedMaterial"), tooltip: Tr("poiyomiUVTileActionBuilder.materialSuffixWhenUsing")));
            content.Add(adv);
            return content;
        }
    }
}
