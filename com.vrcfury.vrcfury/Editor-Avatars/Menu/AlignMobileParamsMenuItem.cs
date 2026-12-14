using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class AlignMobileParamsMenuItem {
        private const string EditorPref = "com.vrcfury.alignMobile";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        [MenuItem(MenuItems.alignMobile, priority = MenuItems.alignMobilePriority)]
        private static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("alignMobileParamsMenuItem.warning"),
                    Tr("alignMobileParamsMenuItem.disablingThisOptionMakes"),
                    Tr("alignMobileParamsMenuItem.yesDisableMobileParameter"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }

        [MenuItem(MenuItems.alignMobile, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.alignMobile, Get());
            return true;
        }
    }
}
