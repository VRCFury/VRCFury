using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using VF.Hooks;

namespace VF.Menu {
    internal static class MenuItems {
        private const string ToolsRoot = "Tools/VRCFury/";
        internal const string Sps = "menuItems.sps";
        internal const string Utilities = "menuItems.utilities";
        internal const string Settings = "menuItems.settings";
        private static readonly List<string> toolsPaths = new();

        internal static event Action<ToolsMenu> AddProjectTools;

        internal static void RefreshToolsMenu() {
            if (!AddComponentHook.CanEditMenus) return;

            foreach (var path in toolsPaths) AddComponentHook.Remove(path);
            toolsPaths.Clear();

            var root = new ToolsMenu(null, 1310);
            AddProjectTools?.Invoke(root);
            if (toolsPaths.Count > 0) root.AddSeparator();

            root.AddSubmenu(Sps, menu => {
                menu.Add("menuItems.createSocket", SpsMenuItem.RunSocket);
                menu.Add("menuItems.createPlug", SpsMenuItem.RunPlug);
            });

            root.AddSubmenu(Settings, menu => {
                menu.AddToggle("menuItems.playMode", PlayModeMenuItem.Click, PlayModeMenuItem.Get);
                menu.AddToggle("menuItems.uploadMode", UseInUploadMenuItem.Click, UseInUploadMenuItem.Get);
            });

            root.AddSubmenu(Utilities, menu => {
                menu.Add("menuItems.reserialize", ReserializeAllMenuItem.Reserialize);
                menu.Add("menuItems.recompileAll", RecompileAll);
                menu.AddToggle("menuItems.blockScriptImports", BlockScriptImportsMenuItem.Click, BlockScriptImportsMenuItem.Get);
                menu.AddToggle("menuItems.spsDevMode", SpsDevModeMenuItem.Click, SpsDevModeMenuItem.Get);
                menu.AddToggle("menuItems.sceneDirtyLogger", SceneDirtyLoggerMenuItem.Click, SceneDirtyLoggerMenuItem.Get);
                menu.AddToggle("menuItems.logVfInitTimings", VfInitTimingLoggerMenuItem.Click, VfInitTimingLoggerMenuItem.Get);
            });
        }

        internal static string GetToolsPath(string groupKey, string labelKey) =>
            ToolsRoot + (groupKey == null ? "" : Tr(groupKey) + "/") + Tr(labelKey);

        internal sealed class ToolsMenu {
            internal string GroupKey { get; }
            private int nextPriority;

            internal ToolsMenu(string groupKey, int firstPriority) {
                GroupKey = groupKey;
                nextPriority = firstPriority;
            }

            internal void AddSubmenu(string groupKey, Action<ToolsMenu> addSharedTools) {
                // Unity sorts a submenu by its first entry. Its children get their own sequence.
                var submenu = new ToolsMenu(groupKey, nextPriority++);
                addSharedTools(submenu);
                AddProjectTools?.Invoke(submenu);
            }

            // Unity draws a separator when adjacent priorities differ by more than 10.
            internal void AddSeparator() => nextPriority += 10;

            internal void Add(string labelKey, Action execute, Func<bool> validate = null) =>
                AddPath(GetToolsPath(GroupKey, labelKey), execute, validate);

            internal void AddToggle(string labelKey, Action execute, Func<bool> isChecked) {
                var path = GetToolsPath(GroupKey, labelKey);
                bool Validate() {
                    UnityEditor.Menu.SetChecked(path, isChecked());
                    return true;
                }

                AddPath(path, execute, Validate, isChecked());
            }

            private void AddPath(string path, Action execute, Func<bool> validate, bool isChecked = false) {
                AddComponentHook.Add(path, nextPriority++, execute, validate, isChecked);
                toolsPaths.Add(path);
            }
        }

        private static void RecompileAll() {
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }

        public static void AddHierarchyCommand(
            string labelKey,
            Func<GameObject, bool> show,
            Action<GameObject> run
        ) {
            SceneHierarchyHooks.addItemsToGameObjectContextMenu += (menu, obj) => {
                if (obj == null || !show(obj)) return;
                var label = Tr(labelKey);
                menu.AddItem(new GUIContent(Tr("menuItems.vrcfury", label)), false, () => {
                    if (obj != null) run(obj);
                });
            };
        }
    }
}
