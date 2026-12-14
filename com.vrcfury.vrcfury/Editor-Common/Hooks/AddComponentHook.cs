using static VF.Localization.VFLocale;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using VF.Component;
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

        private static readonly Dictionary<Type, Func<string>> componentTitles = new() {
            [typeof(VRCFuryGlobalCollider)] = () => Tr("vrcfGlobalColliderEditor.globalCollider"),
            [typeof(VRCFuryHapticPlug)] = () => Tr("vrcFuryHapticPlugEditor.spsPlug", ""),
            [typeof(VRCFuryHapticSocket)] = () => Tr("vrcFuryHapticSocketGizmo.spsSocket"),
            [typeof(VRCFuryHapticTouchReceiver)] = () => Tr("vrcFuryHapticTouchReceiverEditor.spsTouchZone"),
            [typeof(VRCFuryHapticTouchSender)] = () => Tr("vrcFuryHapticTouchSenderEditor.touchSender")
        };
        private static readonly HashSet<string> componentMenuPaths = new(StringComparer.Ordinal);
        private static bool addedThisFrame = false;

        internal static event Action<List<(string title, Action execute)>> CollectEntries;

        internal static void RegisterComponent<T>(Func<string> title) where T : VRCFuryComponent {
            componentTitles.Add(typeof(T), title);
        }

        internal static string GetComponentTitle(Type type) => componentTitles.TryGetValue(type, out var title)
            ? title()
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

        internal static void Add(string path, int priority, Action execute) =>
            Reflection.AddMenuItem?.Invoke(path, "", false, priority, execute, null);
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

            var entries = new List<(string title, Action execute)>();
            foreach (var type in componentTitles.Keys) {
                entries.Add((GetComponentTitle(type), () => {
                    foreach (var obj in Selection.gameObjects) {
                        if (obj != null) Undo.AddComponent(obj, type);
                    }
                }));
            }
            CollectEntries?.Invoke(entries);

            var menuItems = entries
                .Select(entry => (path: $"Component/VRCFury/{entry.title} (VRCFury)", entry.execute))
                .ToArray();
            foreach (var path in componentMenuPaths.Except(menuItems.Select(item => item.path)).ToArray()) {
                Remove(path);
                componentMenuPaths.Remove(path);
            }

            foreach (var (path, execute) in menuItems) {
                Add(path, 0, execute);
                componentMenuPaths.Add(path);
            }
        }
    }
}

