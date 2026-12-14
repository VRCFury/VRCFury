using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VF.Utils;

namespace VF.Menu {
    internal static class SceneDirtyLoggerMenuItem {
        private const string EditorPref = "com.vrcfury.sceneDirtyLogger";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, false);
        }

        [MenuItem(MenuItems.sceneDirtyLogger, priority = MenuItems.sceneDirtyLoggerPriority)]
        private static void Click() {
            var enabling = !Get();
            if (enabling) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("sceneDirtyLoggerMenuItem.warning"),
                    Tr("sceneDirtyLoggerMenuItem.thisWillLogTo"),
                    Tr("sceneDirtyLoggerMenuItem.yesEnableLogging"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }

            EditorPrefs.SetBool(EditorPref, !Get());
        }

        [MenuItem(MenuItems.sceneDirtyLogger, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.sceneDirtyLogger, Get());
            return true;
        }

        //

        private static readonly Queue<string> RecentChanges = new Queue<string>();

        private static void Log(string msg) {
            Debug.LogWarning(
                Tr(
                    "sceneDirtyLoggerMenuItem.vrcfurySceneDirtyLogger",
                    msg,
                    string.Join("\n", RecentChanges)
                )
            );
        }

        [VFInit]
        private static void Init() {
            EditorSceneManager.sceneDirtied += scene => {
                if (!Get()) return;
                Log(Tr("sceneDirtyLoggerMenuItem.sceneDirtied", scene.path));
            };

            Undo.postprocessModifications += mods => {
                if (!Get()) return mods;
                foreach (var mod in mods) {
                    var target = mod.currentValue?.target;
                    if (!IsSceneObject(target)) continue;
                    var path = mod.currentValue?.propertyPath;
                    Remember(Tr("sceneDirtyLoggerMenuItem.undoModification", target, path));
                }
                return mods;
            };

#if UNITY_2020_2_OR_NEWER
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream stream) => {
                if (!Get()) return;
                Remember(Tr("sceneDirtyLoggerMenuItem.objectchangeeventsChanges", stream.length));
            };
#endif
        }

        public class Processor : UnityEditor.AssetModificationProcessor {
            private static string[] OnWillSaveAssets(string[] paths) {
                if (!Get()) return paths;
                Log(Tr("processor.assetsSaving", string.Join("\n", paths)));
                return paths;
            }
        }

        private static void Remember(string msg) {
            RecentChanges.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg);
            while (RecentChanges.Count > 30) {
                RecentChanges.Dequeue();
            }
        }

        private static bool IsSceneObject(UnityEngine.Object obj) {
            if (obj is UnityEngine.Component c) return c.gameObject.scene.IsValid();
            if (obj is GameObject go) return go.scene.IsValid();
            return false;
        }
    }
}
