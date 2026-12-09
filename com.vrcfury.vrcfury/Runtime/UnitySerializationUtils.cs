using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using JetBrains.Annotations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VF {
    internal static class UnitySerializationUtils {
        private static readonly ConcurrentDictionary<Type, IList<FieldInfo>> serializableFields = new();
        public readonly struct IterateVisit {
            [CanBeNull] public readonly FieldInfo field;
            [CanBeNull] public readonly object value;
            public readonly bool outgoingLink;

            public IterateVisit(object value, FieldInfo field, bool isRoot) {
                this.value = value;
                this.field = field;
                outgoingLink = !isRoot && value is Object;
            }
        }
        public enum IterateResult {
            Skip,
            Continue
        }
        public static void Iterate([CanBeNull] object obj, Func<IterateVisit,IterateResult> forEach) {
            Iterate_(obj, null, true, forEach);
        }

        private static void Iterate_(
            object value,
            FieldInfo field,
            bool isRoot,
            Func<IterateVisit,IterateResult> forEach
        ) {
            if (forEach(new IterateVisit(value, field, isRoot)) == IterateResult.Skip) return;
            if (!isRoot && !SerializionEnters(value)) return;
            if (value is IList list) {
                for (var i = 0; i < list.Count; i++) {
                    Iterate_(list[i], field, false, forEach);
                }
            } else if (value != null) {
                foreach (var child in GetAllSerializableFields(value.GetType())) {
                    Iterate_(child.GetValue(value), child, false, forEach);
                }
            }
        }

        public static T CloneSerializable<T>(T from) where T : new() {
            var copy = new T();
            CloneSerializable(from, copy);
            return copy;
        }

        public static void CloneSerializable(object from, object to) {
            if (from == null) throw new Exception("From cannot be null");
            if (to == null) throw new Exception("To cannot be null");
            var objType = from.GetType();
            if (objType != to.GetType()) throw new Exception($"Types do not match: {objType.Name} {to.GetType().Name}");

            foreach (var field in GetAllSerializableFields(objType)) {
                field.SetValue(to, CloneValue(field.GetValue(from)));
            }
        }

        private static object CloneValue(object value) {
            if (!SerializionEnters(value)) {
                return value;
            }

            var type = value.GetType();
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) {
                var list = (IList)value;
                var copy = (IList)Activator.CreateInstance(type);
                foreach (var item in list) {
                    copy.Add(CloneValue(item));
                }
                return copy;
            } else if (type.BaseType == typeof(Array)) {
                var list = (IList)value;
                var copy = (IList)Array.CreateInstance(type.GetElementType(), list.Count);
                var i = 0;
                foreach (var item in list) {
                    copy[i++] = CloneValue(item);
                }
                return copy;
            } else if (value is IList) {
                throw new Exception("Unknown type of IList: " + type);
            } else {
                var copy = Activator.CreateInstance(value.GetType());
                CloneSerializable(value, copy);
                return copy;
            }
        }

        private static bool SerializionEnters(object obj) {
            if (obj == null || obj is Object || obj is string || obj.GetType().IsPrimitive) {
                return false;
            }
            return true;
        }

        // https://docs.unity3d.com/6000.0/Documentation/Manual/script-serialization-rules.html
        private static IList<FieldInfo> GetAllSerializableFields(Type objType) =>
            serializableFields.GetOrAdd(objType, FindSerializableFields);

        private static IList<FieldInfo> FindSerializableFields(Type objType) {
            var output = new List<FieldInfo>();

            for (var current = objType; current != null; current = current.BaseType) {
                var privateFields =
                    current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                foreach (var field in privateFields) {
                    if (field.DeclaringType != current) continue; // will get caught in another pass of this loop
                    if (field.IsInitOnly) continue; // readonly
                    if (field.IsLiteral) continue;
                    if (!field.IsPublic && field.GetCustomAttribute<SerializeField>() == null) continue;
                    if (field.GetCustomAttribute<NonSerializedAttribute>() != null) continue;
                    output.Add(field);
                }
            }

            return output;
        }
    }
}
