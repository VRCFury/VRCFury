using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class HapticsToggleMenuItem {
        private const string EditorPref = "com.vrcfury.haptics";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        [MenuItem(MenuItems.hapticToggle, priority = MenuItems.hapticTogglePriority)]
        private static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("hapticsToggleMenuItem.warning"),
                    Tr("hapticsToggleMenuItem.disablingHapticContactsWill"),
                    Tr("hapticsToggleMenuItem.yesDisableAllHaptic"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
            EditorChanges.Changed();
        }

        [MenuItem(MenuItems.hapticToggle, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.hapticToggle, Get());
            return true;
        }
    }
}
