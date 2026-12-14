using static VF.Localization.VFLocale;
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Utils;

namespace VF.Inspector {
    internal static class SpsMaterialEditor {
        private const string FoldoutKey = "VF.SPS.MaterialProperties";

        [VFInit]
        private static void Init() => Editor.finishedDefaultHeaderGUI += DrawHeader;

        internal static bool ShouldDraw(Editor editor) => editor is MaterialEditor && editor.targets.Length > 0
            && editor.targets.All(target => target is Material material && material.HasProperty("_SPS_Bake"));

        internal static void DrawHeader(Editor editor) {
            if (!ShouldDraw(editor)) return;
            var materialEditor = (MaterialEditor)editor;

            using (new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins)) {
                var expanded = EditorGUILayout.Foldout(SessionState.GetBool(FoldoutKey, false), Tr("spsMaterialEditor.spsProperties"), true);
                SessionState.SetBool(FoldoutKey, expanded);
                if (!expanded) return;

                using (new EditorGUI.IndentLevelScope()) {
                    var properties = MaterialEditor.GetMaterialProperties(editor.targets);
                    MaterialEditor.PrepareMaterialPropertiesForAnimationMode(properties, GUI.enabled);
                    EditorGUI.BeginChangeCheck();
                    foreach (var property in properties
                                 .Where(property => property.name.StartsWith("_SPS_", StringComparison.Ordinal))) {
                        DrawProperty(materialEditor, property);
                    }
                    if (EditorGUI.EndChangeCheck()) materialEditor.PropertiesChanged();
                }
            }
        }

        private static void DrawProperty(MaterialEditor editor, MaterialProperty property) {
            var heading = property.name switch {
                "_SPS_BlendshapeVertCount" => Tr("spsMaterialEditor.spsBlendshapes"),
                "_SPS_Enabled" => Tr("spsMaterialEditor.spsBake"),
                _ => null
            };
            var label = PropertyLabel(property);
            if (heading == null) {
                editor.ShaderProperty(property, label);
                return;
            }

            // Draw the translated heading here. DefaultShaderProperty skips the shader's English [Header].
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(heading, EditorStyles.boldLabel);
            var position = EditorGUILayout.GetControlRect();
            editor.BeginAnimatedCheck(position, property);
            try {
                editor.DefaultShaderProperty(position, property, label);
            } finally {
                editor.EndAnimatedCheck();
            }
        }

        private static string PropertyLabel(MaterialProperty property) => property.name switch {
            "_SPS_BlendshapeVertCount" => Tr("spsMaterialEditor.vertexCount"),
            "_SPS_BlendshapeCount" => Tr("spsMaterialEditor.blendshapeCount"),
            "_SPS_Enabled" => Tr("spsMaterialEditor.enabled"),
            "_SPS_ObjectEnabled" => Tr("spsMaterialEditor.objectEnabled"),
            "_SPS_BakedLength" => Tr("spsMaterialEditor.bakedLength"),
            "_SPS_BakedRadius" => Tr("spsMaterialEditor.bakedRadius"),
            "_SPS_RadiusProfileSamples" => Tr("spsMaterialEditor.radiusProfileSamples"),
            "_SPS_BaseActivationRadiusOverride" => Tr("spsMaterialEditor.baseActivationRadiusOverride"),
            "_SPS_OthersChannelTagCount" => Tr("spsMaterialEditor.othersChannelTagCount"),
            "_SPS_OthersLegacyTags" => Tr("spsMaterialEditor.othersLegacyTags"),
            "_SPS_UseLegacyLights" => Tr("spsMaterialEditor.useLegacyLights"),
            "_SPS_Bake" => Tr("spsMaterialEditor.bakedData"),
            "_SPS_DisableShadows" => Tr("spsMaterialEditor.disableShadows"),
            "_SPS_DisableDepth" => Tr("spsMaterialEditor.disableDepth"),
            _ => property.displayName
        };
    }
}
