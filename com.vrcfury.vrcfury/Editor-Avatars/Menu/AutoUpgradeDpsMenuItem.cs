using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class AutoUpgradeDpsMenuItem {
        private const string EditorPref = "com.vrcfury.autoUpgradeDps";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        [MenuItem(MenuItems.dpsAutoUpgrade, priority = MenuItems.dpsAutoUpgradePriority)]
        private static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("autoUpgradeDpsMenuItem.warning"),
                    Tr("autoUpgradeDpsMenuItem.disablingThisOptionWill"),
                    Tr("autoUpgradeDpsMenuItem.yesNeverUpgradeDps"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }

        [MenuItem(MenuItems.dpsAutoUpgrade, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.dpsAutoUpgrade, Get());
            return true;
        }
    }
}
