using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Feature {
    [FeatureTitle("advancedColliderBuilder.title")]
    [FeatureRootOnly]
    internal class AdvancedColliderBuilder : FeatureBuilder<AdvancedCollider> {
        private abstract class Reflection : ReflectionHelper {
            public static readonly FieldInfo[] ColliderFields = typeof(VRCAvatarDescriptor).GetFields()
                .Where(f => f.FieldType == typeof(VRCAvatarDescriptor.ColliderConfig))
                .ToArray();
        }

        [VFAutowired] private AvatarColliderService avatarColliderService;
        
        private static readonly List<string> availableColliders = Reflection.ColliderFields
            .Select(f => f.Name.Replace("collider_", ""))
            .ToList();

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var c = new VisualElement();
            c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("radius"), Tr("advancedColliderBuilder.radius")));
            c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("height"), Tr("advancedColliderBuilder.height")));
            c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rootTransform"), Tr("advancedColliderBuilder.transform")));
            var row = new VisualElement().Row();
            var nameProp = prop.FindPropertyRelative("colliderName");
            row.Add(VRCFuryEditorUtils.Prop(nameProp, Tr("advancedColliderBuilder.collider")).FlexGrow(1));
            var button = new Button(() => {
                var menu = new GenericMenu();
                foreach (var name in availableColliders) {
                    menu.AddItem(new GUIContent(name), false, () => {
                        nameProp.stringValue = name;
                        nameProp.serializedObject.ApplyModifiedProperties();
                    });
                }
                menu.ShowAsContext();
            }) {
                text = Tr("advancedColliderBuilder.select")
            };
            row.Add(button);
            c.Add(row);

            var fingerWarning = VRCFuryEditorUtils.Warn(
                Tr("advancedColliderBuilder.ifYouAreTrying")
            );
            c.Add(fingerWarning);
            void UpdateFingerWarning() {
                fingerWarning.SetVisible(nameProp.stringValue.Contains("finger"));
            }
            UpdateFingerWarning();
            c.Add(VRCFuryEditorUtils.OnChange(nameProp, UpdateFingerWarning));

            return c;
        }

        [FeatureBuilderAction(FeatureOrder.AdvancedColliders)]
        public void Apply() {
            if (model.rootTransform == null) {
                throw new Exception(Tr("advancedColliderBuilder.transformFieldIsNot"));
            }
            avatarColliderService.CustomizeCollider(
                "collider_" + model.colliderName,
                model.rootTransform,
                model.radius,
                model.height,
                allowGlobalCollider: false
            );
        }
    }
}
