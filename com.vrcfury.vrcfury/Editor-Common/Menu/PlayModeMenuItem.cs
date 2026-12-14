using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class PlayModeMenuItem {
        private const string EditorPref = "com.vrcfury.playMode";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        [MenuItem(MenuItems.playMode, priority = MenuItems.playModePriority)]
        private static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("playModeMenuItem.warning"),
                    Tr("playModeMenuItem.disablingThisOptionWill"),
                    Tr("playModeMenuItem.yesDoNotRun"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }

        [MenuItem(MenuItems.playMode, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.playMode, Get());
            return true;
        }
    }
}
