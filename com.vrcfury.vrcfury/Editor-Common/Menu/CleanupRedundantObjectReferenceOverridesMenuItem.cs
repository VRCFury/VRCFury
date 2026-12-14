using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VF.Hooks;
using VF.Utils;
using static VF.Localization.VFLocale;

namespace VF.Menu {
    internal static class CleanupRedundantObjectReferenceOverridesMenuItem {
        [VFInit]
        private static void InitHierarchyMenu() {
            EditorMenuHook.AddHierarchyCommand(
                "cleanupRedundantObjectReferenceOverridesMenuItem.cleanupRedundantObjectReference",
                obj => PrefabUtility.IsPartOfPrefabInstance(obj),
                obj => Run(obj)
            );
        }

        private static void Run(VFGameObject root) {
            VRCFuryBuildContext.Run(() => {
                if (!DialogUtils.DisplayDialog(
                        Tr("cleanupRedundantObjectReferenceOverridesMenuItem.cleanupRedundantObjectReference"),
                        Tr("cleanupRedundantObjectReferenceOverridesMenuItem.thisUtilityWillRevert"),
                        Tr("common.yes"),
                        Tr("common.cancel")
                    )) return;

                var reverted = Cleanup(root);

                DialogUtils.DisplayDialog(
                    Tr("cleanupRedundantObjectReferenceOverridesMenuItem.cleanupRedundantObjectReference"),
                    Tr("cleanupRedundantObjectReferences.result", reverted),
                    Tr("common.ok")
                );
            });
        }

        private static int Cleanup(VFGameObject root) {
            var reverted = 0;
            foreach (var obj in root.GetSelfAndAllChildren()) {
                foreach (var component in obj.GetComponents<UnityEngine.Component>()) {
                    if (component == null) continue;
                    reverted += Cleanup(component);
                }
            }
            return reverted;
        }

        private static int Cleanup(UnityEngine.Component component) {
            if (!PrefabUtility.IsPartOfPrefabInstance(component)) return 0;

            var sourceComponent = PrefabUtility.GetCorrespondingObjectFromSource(component);
            if (sourceComponent == null) return 0;

            using var so = new SerializedObject(component);
            using var sourceSo = new SerializedObject(sourceComponent);
            var revertPaths = new List<string>();

            foreach (var prop in so.IterateFast()) {
                if (!prop.prefabOverride) continue;
                if (prop.isDefaultOverride) continue;

                var sourceProp = sourceSo.FindProperty(prop.propertyPath);
                if (sourceProp == null) continue;
                if (sourceProp.propertyType != prop.propertyType) continue;
                if (!ValuesMatchUpstream(prop, sourceProp)) continue;

                revertPaths.Add(prop.propertyPath);
            }

            var reverted = 0;
            foreach (var path in revertPaths) {
                using var revertSo = new SerializedObject(component);
                var revertProp = revertSo.FindProperty(path);
                if (revertProp == null) continue;
                if (!revertProp.prefabOverride) continue;
                if (revertProp.isDefaultOverride) continue;
                PrefabUtility.RevertPropertyOverride(revertProp, InteractionMode.AutomatedAction);
                reverted++;
            }

            return reverted;
        }

        private static bool ValuesMatchUpstream(SerializedProperty instanceProp, SerializedProperty sourceProp) {
            switch (instanceProp.propertyType) {
                case SerializedPropertyType.ObjectReference:
                    return ReferencesMatchUpstream(
                        instanceProp.GetObjectReferenceValueSafe(),
                        sourceProp.GetObjectReferenceValueSafe()
                    );
                case SerializedPropertyType.Integer:
                    return instanceProp.intValue == sourceProp.intValue;
                case SerializedPropertyType.Boolean:
                    return instanceProp.boolValue == sourceProp.boolValue;
                case SerializedPropertyType.Float:
                    return FloatsMatch(instanceProp.floatValue, sourceProp.floatValue);
                case SerializedPropertyType.Enum:
                    return instanceProp.enumValueIndex == sourceProp.enumValueIndex;
                case SerializedPropertyType.String:
                    return instanceProp.stringValue == sourceProp.stringValue;
                default:
                    return false;
            }
        }

        private static bool ReferencesMatchUpstream(Object instanceValue, Object sourceValue) {
            if (instanceValue == sourceValue) return true;
            if (instanceValue == null || sourceValue == null) return instanceValue == sourceValue;

            var instanceSource = PrefabUtility.GetCorrespondingObjectFromSource(instanceValue);
            if (instanceSource == sourceValue) return true;

            return false;
        }

        private static bool FloatsMatch(float a, float b) {
            var diff = Mathf.Abs(a - b);
            if (diff < 0.001f) return true;

            var largest = Mathf.Max(Mathf.Abs(a), Mathf.Abs(b));
            if (largest < 0.001f) return true;

            return diff / largest < 0.001f;
        }
    }
}
