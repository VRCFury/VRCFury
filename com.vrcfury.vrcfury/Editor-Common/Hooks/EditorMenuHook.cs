using static VF.Localization.VFLocale;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VF.Component;
using VF.Menu;
using VF.Utils;

namespace VF.Hooks {
    internal static class EditorMenuHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly MethodInfo MenuChangedAddHandler = typeof(UnityEditor.Menu)
                .VFEvent("menuChanged")
                ?.GetAddMethod(true);

            public delegate void RemoveMenuItem_(string path);
            public delegate void AddMenuItem_(string path, string shortcut, bool @checked, int priority, Action execute, Func<bool> validate);
            public delegate IEnumerable GetMenuItems_(string path, bool includeSeparators, bool localized);
            public static readonly RemoveMenuItem_ RemoveMenuItem = typeof(UnityEditor.Menu).GetMatchingDelegate<RemoveMenuItem_>("RemoveMenuItem");
            public static readonly AddMenuItem_ AddMenuItem = typeof(UnityEditor.Menu).GetMatchingDelegate<AddMenuItem_>("AddMenuItem");
            public static readonly GetMenuItems_ GetMenuItems = typeof(UnityEditor.Menu).GetMatchingDelegate<GetMenuItems_>("GetMenuItems");
            public static readonly Action UpdateAllMenus = typeof(EditorUtility).GetMatchingDelegate<Action>("Internal_UpdateAllMenus");
        }

        private static readonly Dictionary<Type, string> componentTitleKeys = new();
        private static readonly HashSet<string> componentMenuPaths = new(StringComparer.Ordinal);
        private static readonly List<string> commandMenuPaths = new();
        private static bool addedThisFrame = false;

        internal static event Action<List<(string titleKey, Action execute)>> CollectComponentEntries;
        internal static event Action<MenuBuilder> AddProjectTools;

        internal static void RegisterComponent<T>(string titleKey) where T : VRCFuryComponent {
            componentTitleKeys.Add(typeof(T), titleKey);
        }

        internal static string GetComponentTitle(Type type) => componentTitleKeys.TryGetValue(type, out var titleKey)
            ? Tr(titleKey)
            : ObjectNames.NicifyVariableName(type.Name);
        
        [VFInit]
        private static void Init() {
            ScheduleMenuRefresh();
            LanguageChanged += ScheduleMenuRefresh;
            if (Reflection.MenuChangedAddHandler != null) {
                Action onMenuChange = () => {
                    if (!addedThisFrame) ScheduleMenuRefresh();
                };
                Reflection.MenuChangedAddHandler.Invoke(null, new object[] { onMenuChange });
            }
        }

        private static void ScheduleMenuRefresh() {
            EditorApplication.delayCall -= RefreshMenus;
            EditorApplication.delayCall += RefreshMenus;
        }

        private static void Add(
            string path,
            int priority,
            Action execute,
            Func<bool> validate = null,
            bool isChecked = false
        ) => Reflection.AddMenuItem?.Invoke(path, "", isChecked, priority, execute, validate);
        internal static void Remove(string path) => Reflection.RemoveMenuItem?.Invoke(path);
        internal static IList<string> List(string path) {
            if (Reflection.GetMenuItems == null) return null;
            var l = Reflection.GetMenuItems(path, false, false);
            return l.OfType<object>()
                .Select(o => o.GetType().VFProperty("path")?.GetValue(o))
                .NotNull()
                .OfType<string>()
                .ToList();
        }

        private static void ResetAddedThisFrame() {
            addedThisFrame = false;
        }

        internal static void RefreshMenus() {
            addedThisFrame = true;
            EditorApplication.delayCall -= ResetAddedThisFrame;
            EditorApplication.delayCall += ResetAddedThisFrame;

            RefreshComponentMenus();
            RefreshCommandMenus();
        }

        private static void RefreshComponentMenus() {
            var entries = new List<(string titleKey, Action execute)>();
            foreach (var (type, titleKey) in componentTitleKeys) {
                entries.Add((titleKey, () => {
                    foreach (var obj in Selection.gameObjects) {
                        if (obj != null) Undo.AddComponent(obj, type);
                    }
                }));
            }
            CollectComponentEntries?.Invoke(entries);

            string MenuPath(string title) => $"Component/VRCFury/{title} (VRCFury)";
            var menuItems = new Dictionary<string, Action>(StringComparer.Ordinal);
            var current = Current;
            var english = English;
            foreach (var (titleKey, execute) in entries) {
                menuItems[MenuPath(current.Format(titleKey))] = execute;
            }
            if (current != english) {
                // Localized entries take precedence if an English title already matches a menu path.
                foreach (var (titleKey, execute) in entries) {
                    menuItems.TryAdd(MenuPath(english.Format(titleKey)), execute);
                }
            }

            foreach (var path in componentMenuPaths.Except(menuItems.Keys).ToArray()) {
                Remove(path);
                componentMenuPaths.Remove(path);
            }

            foreach (var (path, execute) in menuItems) {
                Add(path, 0, execute);
                componentMenuPaths.Add(path);
            }
        }

        internal static void RefreshCommandMenus() {
            if (Reflection.AddMenuItem == null || Reflection.RemoveMenuItem == null) return;

            foreach (var path in commandMenuPaths) Remove(path);
            commandMenuPaths.Clear();
            MenuItems.AddCommonCommands();
            // Flush dynamic registrations after updating the menu registry.
            // This must be called after any calls to AddMenuItem at least on linux
            // (although it somehow still works without it on win/mac)
            Reflection.UpdateAllMenus?.Invoke();
        }

        internal static void AddHierarchyCommand(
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

        internal sealed class MenuBuilder {
            internal string GroupKey { get; }
            private readonly string menuRoot;
            private int nextPriority;

            internal MenuBuilder(string menuRoot, int firstPriority, string groupKey = null) {
                this.menuRoot = menuRoot;
                GroupKey = groupKey;
                nextPriority = firstPriority;
            }

            internal bool AddProjectItems() {
                var count = commandMenuPaths.Count;
                AddProjectTools?.Invoke(this);
                return commandMenuPaths.Count > count;
            }

            // Unity sorts a submenu by its first entry. Its children get their own sequence.
            internal MenuBuilder AddSubmenu(string groupKey) =>
                new(menuRoot + Tr(groupKey) + "/", nextPriority++, groupKey);

            // Unity draws a separator when adjacent priorities differ by more than 10.
            internal void AddSeparator() => nextPriority += 10;

            internal void Add(string labelKey, Action execute, Func<bool> validate = null) =>
                AddPath(menuRoot + Tr(labelKey), execute, validate);

            internal void AddToggle(string labelKey, Action execute, Func<bool> isChecked) {
                var path = menuRoot + Tr(labelKey);
                bool Validate() {
                    UnityEditor.Menu.SetChecked(path, isChecked());
                    return true;
                }

                AddPath(path, execute, Validate, isChecked());
            }

            private void AddPath(string path, Action execute, Func<bool> validate, bool isChecked = false) {
                EditorMenuHook.Add(path, nextPriority++, execute, validate, isChecked);
                commandMenuPaths.Add(path);
            }
        }
    }
}

