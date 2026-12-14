using static VF.Hooks.EditorMenuHook;
using static VF.Menu.MenuItems;
using VF.Builder.Haptics;
using VF.Hooks;
using VF.Updater;
using VF.Utils;

namespace VF.Menu {
    internal static class AvatarMenuItems {
        [VFInit]
        private static void Init() => AddProjectTools += AddAvatarTools;

        private static void AddAvatarTools(MenuBuilder menu) {
            switch (menu.GroupKey) {
                case null:
                    if (UpdateMenuItem.ShouldShow()) {
                        menu.Add("menuItems.update", UpdateMenuItem.Upgrade);
                        menu.AddSeparator();
                    }
                    menu.Add(
                        "menuItems.testCopy",
                        VRCFuryTestCopyMenuItem.RunBuildTestCopy,
                        VRCFuryTestCopyMenuItem.CheckBuildTestCopy
                    );
                    break;
                case Sps:
                    menu.Add("menuItems.upgradeLegacyHaptics", SpsUpgrader.MenuRun, SpsUpgrader.MenuCheck);
                    break;
                case Settings:
                    AddSettings(menu);
                    break;
                case Utilities:
                    AddUtilities(menu);
                    break;
            }
        }

        private static void AddUtilities(MenuBuilder menu) {
            menu.Add("menuItems.detectDuplicatePhysbones", DuplicatePhysboneDetector.Run);
            menu.AddToggle("menuItems.debugCopy", DebugCopyMenuItem.Click, () => DebugCopyMenuItem.IsEnabled);
            menu.AddToggle(
                "menuItems.disableDbtMerging",
                DisableDbtOptimizerMenuItem.Click,
                DisableDbtOptimizerMenuItem.Get
            );
            menu.AddToggle(
                "menuItems.logAvatarPreprocessors",
                LogAvatarPreprocessorsHook.Click,
                LogAvatarPreprocessorsHook.Get
            );
        }

        private static void AddSettings(MenuBuilder menu) {
            menu.AddSeparator();
            menu.AddToggle(
                "menuItems.constrainedProportions",
                ConstrainedProportionsMenuItem.Click,
                ConstrainedProportionsMenuItem.Get
            );
            menu.AddToggle("menuItems.hapticToggle", HapticsToggleMenuItem.Click, HapticsToggleMenuItem.Get);
            menu.AddToggle("menuItems.dpsAutoUpgrade", AutoUpgradeDpsMenuItem.Click, AutoUpgradeDpsMenuItem.Get);
            menu.AddToggle("menuItems.boundingBoxFix", BoundingBoxMenuItem.Click, BoundingBoxMenuItem.Get);
            menu.AddToggle(
                "menuItems.autoUpgradeConstraints",
                AutoUpgradeConstraintsMenuItem.Click,
                AutoUpgradeConstraintsMenuItem.Get
            );
            menu.AddToggle("menuItems.unpackWarning", UnpackWarningMenuItem.Click, UnpackWarningMenuItem.Get);
            menu.AddToggle("menuItems.alignMobile", AlignMobileParamsMenuItem.Click, AlignMobileParamsMenuItem.Get);

            menu.AddSeparator();
            menu.Add("menuItems.compressHeader", () => {}, () => false);
            AddCompressorOption("menuItems.compressCompress", CompressorMenuItem.Value.Compress);
            AddCompressorOption("menuItems.compressAsk", CompressorMenuItem.Value.Ask);
            AddCompressorOption("menuItems.compressFail", CompressorMenuItem.Value.Fail);

            void AddCompressorOption(string key, CompressorMenuItem.Value value) {
                menu.AddToggle(key, () => CompressorMenuItem.Set(value), () => CompressorMenuItem.Get() == value);
            }
        }
    }
}
