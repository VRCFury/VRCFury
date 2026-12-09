using System.Collections;
using System.Collections.Generic;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;

namespace VF.Utils {
    internal static class SerializedPropertyExtensions {
        /** Walks a fixed-size serialized array in order. Read or copy the shared cursor before the next iteration. */
        public static IEnumerable<SerializedProperty> IterateArray(this SerializedProperty array) {
            var count = array.arraySize;
            if (count == 0) yield break;

            using var element = array.GetArrayElementAtIndex(0);
            for (var i = 0; i < count; i++) {
                yield return element;
                if (i + 1 < count && !element.Next(false)) yield break;
            }
        }

        // Returns the innermost array index, including for fields inside an array element.
        public static int? GetArrayIndex(this SerializedProperty prop) {
            var path = prop.propertyPath;
            var indexStart = path.LastIndexOf('[') + 1;
            var indexEnd = path.IndexOf(']', indexStart);
            return indexStart > 0 && indexEnd > indexStart
                && int.TryParse(path.Substring(indexStart, indexEnd - indexStart), out var index)
                    ? index : null;
        }

        [CanBeNull]
        public static object GetObject(this SerializedProperty prop) {
            var path = prop.propertyPath.Replace(".Array.data[", ".[");
            object obj = prop.serializedObject.targetObject;

            foreach (var slug in path.Split('.')) {
                if (obj == null) return null;
                if (slug.StartsWith("[")) {
                    if (!(obj is IList e)) return null;
                    if (!int.TryParse(slug.Substring(1, slug.Length - 2), out var index)) return null;
                    if (index < 0 || index >= e.Count) return null;
                    obj = e[index];
                } else {
                    var type = obj.GetType();
                    var f = type.VFField(slug);
                    if (f == null) return null;
                    obj = f.GetValue(obj);
                }
            }
            return obj;
        }

        [CanBeNull]
        public static T GetComponent<T>(this SerializedProperty prop) where T : UnityEngine.Component {
            return (prop.objectReferenceValue as GameObject).NullSafe()?.GetComponent<T>();
        }

        /** For some reason, unity occasionally breaks and return non-Objects from objectReferenceValue somehow. */
        [CanBeNull]
        public static Object GetObjectReferenceValueSafe(this SerializedProperty prop) {
            object value = prop.objectReferenceValue;
            return value is Object reference && reference != null ? reference : null;
        }

        public static bool MayContainReferences(this SerializedProperty prop, SerializedPropertyType type) {
            if (type != SerializedPropertyType.Generic && type != SerializedPropertyType.ManagedReference) return false;
            if (prop.depth <= 1) {
                switch (prop.propertyPath) {
                    case "m_AnimatorParameters":
                    case "m_FloatCurves":
                    case "m_EulerEditorCurves":
                    case "m_EditorCurves":
                    case "m_ClipBindingConstant":
                    case "m_SavedProperties.m_Ints":
                    case "m_SavedProperties.m_Floats":
                    case "m_SavedProperties.m_Colors":
                        return false;
                }
            }

            if (!prop.isArray) return true;
            if (prop.arraySize == 0) return false;
            using var first = prop.GetArrayElementAtIndex(0);
            var firstType = first.propertyType;
            return firstType == SerializedPropertyType.ObjectReference
                || firstType == SerializedPropertyType.ExposedReference
                || firstType == SerializedPropertyType.Generic
                || firstType == SerializedPropertyType.ManagedReference;
        }
    }
}
