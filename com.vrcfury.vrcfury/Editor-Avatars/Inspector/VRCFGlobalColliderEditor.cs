using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Component;
using VF.Hooks;
using VF.Utils;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryGlobalCollider), true)]
    internal class VRCFGlobalColliderEditor : VRCFuryComponentEditor<VRCFuryGlobalCollider> {
        [VFInit]
        private static void Init() {
            AddComponentHook.RegisterComponent<VRCFuryGlobalCollider>("vrcfGlobalColliderEditor.globalCollider");
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.Active | GizmoType.InSelectionHierarchy)]
        static void DrawGizmo(VRCFuryGlobalCollider collider, GizmoType gizmoType) {
            var transform = collider.GetTransform();
            var worldHeight = collider.height * transform.lossyScale.x;
            var worldRadius = collider.radius * transform.lossyScale.x;

            VRCFuryGizmoUtils.DrawCapsule(
                transform.position,
                transform.rotation * Quaternion.Euler(90,0,0),
                worldHeight,
                worldRadius,
                Color.blue
            );
            VRCFuryGizmoUtils.DrawText(
                transform.position,
                Tr("vrcfGlobalColliderEditor.globalCollider"),
                Color.blue,
                true
            );
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, VRCFuryGlobalCollider target) {
            var container = new VisualElement();
            
            container.Add(VRCFuryEditorUtils.Info(
                Tr("vrcfGlobalColliderEditor.thisWillAddA")
            ));
            
            container.Add(VRCFuryEditorUtils.Prop(serializedObject.FindProperty("rootTransform"), Tr("vrcfGlobalColliderEditor.rootTransformOverride")));
            container.Add(VRCFuryEditorUtils.Prop(serializedObject.FindProperty("radius"), Tr("vrcfGlobalColliderEditor.radius")));
            container.Add(VRCFuryEditorUtils.Prop(serializedObject.FindProperty("height"), Tr("vrcfGlobalColliderEditor.height")));

            return container;
        }
    }
}
