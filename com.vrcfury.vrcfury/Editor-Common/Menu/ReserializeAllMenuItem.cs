using static VF.Localization.VFLocale;
using UnityEditor;
using VF.Component;
using VF.Utils;

namespace VF.Menu {
    internal static class ReserializeAllMenuItem {
        [MenuItem(MenuItems.reserialize, priority = MenuItems.reserializePriority)]
        private static void Reserialize() {
            VRCFuryBuildContext.Run(() => {
                var doIt = DialogUtils.DisplayDialog(
                    Tr("common.vrcfury"),
                    Tr("reserializeAllMenuItem.thisIsIntendedFor"),
                    Tr("common.ok"),
                    Tr("common.cancel")
                );
                if (!doIt) return;

                BulkUpgradeUtils.WithAllScenesOpen(() => {
                    foreach (var vrcf in BulkUpgradeUtils.FindAll<VRCFuryComponent>()) {
                        vrcf.Upgrade();
                    }
                });

                DialogUtils.DisplayDialog(
                    Tr("common.vrcfury"),
                    Tr("reserializeAllMenuItem.done"),
                    Tr("common.ok")
                );
            });
        }
    }
}
