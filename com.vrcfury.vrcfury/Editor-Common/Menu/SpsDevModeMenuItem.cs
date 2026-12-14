using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class SpsDevModeMenuItem {
        private const string Key = "com.vrcfury.spsDevMode";

        public static bool Get() {
            return SessionState.GetBool(Key, false);
        }

        [MenuItem(MenuItems.spsDevMode, priority = MenuItems.spsDevModePriority)]
        private static void Click() {
            if (!Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("spsDevModeMenuItem.warning"),
                    Tr("spsDevModeMenuItem.thisWillCauseSps"),
                    Tr("spsDevModeMenuItem.enableInternalDevMode"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            SessionState.SetBool(Key, !Get());
        }

        [MenuItem(MenuItems.spsDevMode, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.spsDevMode, Get());
            return true;
        }
    }
}
