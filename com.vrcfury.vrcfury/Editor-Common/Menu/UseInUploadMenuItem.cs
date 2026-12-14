using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Utils;

namespace VF.Menu {
    internal static class UseInUploadMenuItem {
        private const string Key = "com.vrcfury.useInUpload";

        public static bool Get() {
            return SessionState.GetBool(Key, true);
        }

        internal static void Click() {
            if (Get()) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("useInUploadMenuItem.warning"),
                    Tr("useInUploadMenuItem.disablingThisOptionWill"),
                    Tr("useInUploadMenuItem.disableVrcfuryCompletelyUntil"),
                    Tr("common.cancel")
                );
                if (!ok) return;
            }
            SessionState.SetBool(Key, !Get());
        }
    }
}
