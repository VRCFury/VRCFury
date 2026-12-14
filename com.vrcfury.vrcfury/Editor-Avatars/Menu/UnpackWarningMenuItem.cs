using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class UnpackWarningMenuItem {
        private const string EditorPref = "com.vrcfury.unpackWarning";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        internal static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("unpackWarningMenuItem.warning"),
                    Tr("unpackWarningMenuItem.unpackingPrefabsCanGenuinely"),
                    Tr("unpackWarningMenuItem.iUnderstandTheConsequences"),
                    Tr("unpackWarningMenuItem.keepUnpackWarnings")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }
    }
}
