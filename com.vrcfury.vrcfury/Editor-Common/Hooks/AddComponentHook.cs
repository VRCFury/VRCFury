using static VF.Localization.VFLocale;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using VF.Component;
using VF.Menu;
using VF.Utils;

namespace VF.Hooks {
    internal static class AddComponentHook {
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
        }

        private static readonly Dictionary<Type, string> componentTitleKeys = new();
        private static readonly HashSet<string> componentMenuPaths = new(StringComparer.Ordinal);
        private static bool addedThisFrame = false;

        internal static event Action<List<(string titleKey, Action execute)>> CollectEntries;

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
            EditorApplication.delayCall -= AddToMenu;
            EditorApplication.delayCall += AddToMenu;
        }

        internal static bool CanEditMenus =>
            Reflection.AddMenuItem != null && Reflection.RemoveMenuItem != null;

        internal static void Add(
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

        private static void AddToMenu() {
            addedThisFrame = true;
            EditorApplication.delayCall -= ResetAddedThisFrame;
            EditorApplication.delayCall += ResetAddedThisFrame;

            var entries = new List<(string titleKey, Action execute)>();
            foreach (var (type, titleKey) in componentTitleKeys) {
                entries.Add((titleKey, () => {
                    foreach (var obj in Selection.gameObjects) {
                        if (obj != null) Undo.AddComponent(obj, type);
                    }
                }));
            }
            CollectEntries?.Invoke(entries);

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

            MenuItems.RefreshToolsMenu();
        }
    }
}

