using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class BlockScriptImportsMenuItem {
        private const string Key = "com.vrcfury.blockScriptImports";

        public static bool Get() {
            return SessionState.GetBool(Key, false);
        }

        internal static void Click() {
            if (!Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("blockScriptImportsMenuItem.warning"),
                    Tr("blockScriptImportsMenuItem.thisWillBlockUnitypackage"),
                    Tr("blockScriptImportsMenuItem.blockScriptImportsUntil"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            SessionState.SetBool(Key, !Get());
        }
    }
}
