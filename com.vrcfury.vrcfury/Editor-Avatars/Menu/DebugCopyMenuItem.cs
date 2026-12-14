using static VF.Localization.VFLocale;
using UnityEditor;
using System;
using VF.Utils;

namespace VF.Menu {
    internal static class DebugCopyMenuItem {
        private const string Key = "com.vrcfury.createDebugCopy";
        private static bool forceEnabled;
        private static bool IsEnabled => SessionState.GetBool(Key, false);

        public static bool Get() {
            return forceEnabled || IsEnabled;
        }

        public static T WithDebugCopies<T>(Func<T> build) {
            var previous = forceEnabled;
            forceEnabled = true;
            try {
                return build();
            } finally {
                forceEnabled = previous;
            }
        }

        [MenuItem(MenuItems.debugCopy, priority = MenuItems.debugCopyPriority)]
        private static void Click() {
            if (!IsEnabled) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("debugCopyMenuItem.warning"),
                    Tr("debugCopyMenuItem.enablingThisOptionBacks"),
                    Tr("debugCopyMenuItem.createExtraDebugCopies"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            SessionState.SetBool(Key, !IsEnabled);
        }

        [MenuItem(MenuItems.debugCopy, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.debugCopy, IsEnabled);
            return true;
        }
    }
}
