using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using Object = UnityEngine.Object;

namespace VF.Utils {
    internal static class ObjectExtensions {
        private static readonly VFMultimapList<Object, string> workLog
            = new VFMultimapList<Object, string>();

        [VFInit]
        private static void Init() {
            EditorApplication.update += () => {
                workLog.Clear();
            };
        }

        public static Func<Object, Type[]> getExtraRecursiveTypes;

        public static T Clone<T>(this T original, string reason = null, string addPrefix = "", bool recursive = true, bool forceClone = false) where T : Object {
            if (recursive) {
                if (getExtraRecursiveTypes != null) {
                    var types = getExtraRecursiveTypes(original);
                    if (types != null) {
                        return MutableManager.CopyRecursive(original, reason, types, forceCloneRoot: forceClone);
                    }
                }
            }

            var clone = VrcfObjectCloner.Clone(original, forceClone: forceClone);
            if (reason != null) {
                clone.WorkLog(reason);
            }
            return clone;
        }

        public static void MarkClonedFrom(this Object to, Object from) {
            if (from == null || to == null || from == to) return;
            if (workLog.TryGetValue(from, out var originalWorkLog) && originalWorkLog.Count > 0) {
                foreach (var item in originalWorkLog) {
                    workLog.Put(to, item);
                }
            } else {
                workLog.Put(to, Tr("objectExtensions.importedFrom", from.GetPathAndName()));
            }
        }

        public static void WorkLog(this Object obj, string item) {
            if (obj == null || string.IsNullOrEmpty(item)) return;
            if (!VrcfObjectFactory.DidCreate(obj)) {
                throw new Exception(
                    Tr("objectExtensions.attemptedToAddA", obj.name)
                );
            }
            workLog.Put(obj, item);
        }

        public static IList<string> GetWorkLog(this Object obj) {
            return workLog.Get(obj);
        }

        public static bool IsSaved(this Object obj) {
            // The object is persistent as soon as it is saved, even while its path awaits import.
            return obj != null && EditorUtility.IsPersistent(obj);
        }

        public static string GetPathAndName(this Object obj) {
            if (obj == null) return "(null)";
            var path = VRCFuryAssetDatabase.GetAssetPath(obj);
            if (string.IsNullOrEmpty(path)) {
                path = Tr("objectExtensions.generated");
            }
            if (AssetDatabase.IsMainAsset(obj)) {
                return path;
            }
            return $"{path} ({obj.name})";
        }

    }
}
