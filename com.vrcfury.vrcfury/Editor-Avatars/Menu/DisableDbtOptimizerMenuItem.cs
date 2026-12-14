using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class DisableDbtOptimizerMenuItem {
        private const string Key = "com.vrcfury.disableDbt";

        public static bool Get() {
            return SessionState.GetBool(Key, false);
        }

        [MenuItem(MenuItems.disableDbtMerging, priority = MenuItems.disableDbtMergingPriority)]
        private static void Click() {
            if (!Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("disableDbtOptimizerMenuItem.warning"),
                    Tr("disableDbtOptimizerMenuItem.enablingThisOptionWill"),
                    Tr("disableDbtOptimizerMenuItem.yesDisableDbtMerging"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            SessionState.SetBool(Key, !Get());
        }

        [MenuItem(MenuItems.disableDbtMerging, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.disableDbtMerging, Get());
            return true;
        }
    }
}
