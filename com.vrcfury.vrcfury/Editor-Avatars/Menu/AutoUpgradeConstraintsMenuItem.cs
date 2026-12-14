using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class AutoUpgradeConstraintsMenuItem {
        private const string EditorPref = "com.vrcfury.autoUpgradeConstraints";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        internal static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("autoUpgradeConstraintsMenuItem.warning"),
                    Tr("autoUpgradeConstraintsMenuItem.disablingThisOptionCan"),
                    Tr("autoUpgradeConstraintsMenuItem.yesDisableConstraintConversion"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }
    }
}
