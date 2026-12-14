using static VF.Hooks.EditorMenuHook;
using static VF.Menu.MenuItems;
using VF.Utils;

namespace VF.Menu {
    internal static class WorldMenuItems {
        [VFInit]
        private static void Init() => AddProjectTools += AddWorldTools;

        private static void AddWorldTools(MenuBuilder menu) {
            switch (menu.GroupKey) {
                case Utilities:
                    menu.Add("menuItems.udonCleanerUninstallAgain", UdonCleanerMenuItem.ClickUninstallAgain);
                    menu.Add("menuItems.applySuperSampledUiMaterialOverrides", ApplySuperSampledUiMaterialOverridesMenuItem.Run);
                    break;
                case Settings:
                    menu.AddSeparator();
                    menu.AddToggle("menuItems.udonCleaner", UdonCleanerMenuItem.Click, UdonCleanerMenuItem.Get);
                    break;
            }
        }
    }
}
