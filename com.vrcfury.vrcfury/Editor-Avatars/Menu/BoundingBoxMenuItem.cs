using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class BoundingBoxMenuItem {
        private const string EditorPref = "com.vrcfury.boundingBoxFix";

        public static bool Get() {
            return EditorPrefs.GetBool(EditorPref, true);
        }

        internal static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("boundingBoxMenuItem.warning"),
                    Tr("boundingBoxMenuItem.disablingThisOptionWill"),
                    Tr("boundingBoxMenuItem.yesSmallPropsMay"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            EditorPrefs.SetBool(EditorPref, !Get());
        }
    }
}
