using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using VF.Hooks;
using VF.Localization;
using VF.Menu;
using VF.Utils;

namespace VF.Tests {
    internal class MenuItemsTest {
        [Test]
        public void MenuPrioritiesFollowRegistrationOrderAndAllowSeparators() {
            const string settings = "Tools/VRCFury/Settings";
            const string injectedItem = settings + "/Build an Editor Test Copy";
            var previousLanguage = VFLocale.LanguageOverride;
            var getMenuItems = typeof(UnityEditor.Menu)
                .GetMatchingDelegate<Func<string, bool, bool, IEnumerable>>("GetMenuItems");

            void AddSettingsItem(MenuItems.ToolsMenu menu) {
                if (menu.GroupKey != MenuItems.Settings) return;
                menu.AddSeparator();
                menu.Add("menuItems.testCopy", () => {});
            }

            try {
                VFLocale.SetLanguage("en");
                MenuItems.AddProjectTools += AddSettingsItem;
                MenuItems.RefreshToolsMenu();

                var items = getMenuItems(settings, false, false).Cast<object>().Select(item => {
                    var type = item.GetType();
                    return (
                        path: (string)type.VFProperty("path").GetValue(item),
                        priority: (int)type.VFProperty("priority").GetValue(item)
                    );
                }).ToArray();
                Assert.That(items.Take(2).Select(item => item.path), Is.EqualTo(new[] {
                    settings + "/Enable VRCFury in play mode",
                    settings + "/Enable VRCFury for uploads"
                }));
                Assert.That(items[1].priority - items[0].priority, Is.EqualTo(1));
                Assert.That(items[^1].path, Is.EqualTo(injectedItem));
                Assert.That(items[^1].priority - items[^2].priority, Is.EqualTo(11));
            } finally {
                MenuItems.AddProjectTools -= AddSettingsItem;
                VFLocale.SetLanguage(previousLanguage);
                MenuItems.RefreshToolsMenu();
            }
        }

        [Test]
        public void SwitchingLanguagesReplacesTheToolsMenuAndPreservesSettingCommands() {
            const string englishDevMode = "Tools/VRCFury/Utilities/Enable SPS Internal Dev Mode";
            const string japaneseDevMode = "Tools/VRCFury/ユーティリティ/SPS の開発者モードを有効にする";
            const string devModePreference = "com.vrcfury.spsDevMode";
            var previousLanguage = VFLocale.LanguageOverride;
            var previousDevMode = SpsDevModeMenuItem.Get();

            try {
                VFLocale.SetLanguage("en");
                MenuItems.RefreshToolsMenu();
                var englishPaths = AddComponentHook.List("Tools/VRCFury");
                Assert.That(englishPaths, Does.Contain(englishDevMode));

                SessionState.SetBool(devModePreference, true);
                VFLocale.SetLanguage("ja");
                MenuItems.RefreshToolsMenu();
                MenuItems.RefreshToolsMenu();
                var japanesePaths = AddComponentHook.List("Tools/VRCFury");
                Assert.That(japanesePaths, Does.Not.Contain(englishDevMode));
                Assert.That(japanesePaths.Count(path => path == japaneseDevMode), Is.EqualTo(1));
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.True);
                Assert.That(EditorApplication.ExecuteMenuItem(japaneseDevMode), Is.True);
                Assert.That(SpsDevModeMenuItem.Get(), Is.False);
                MenuItems.RefreshToolsMenu();
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.False);

                VFLocale.SetLanguage("en");
                MenuItems.RefreshToolsMenu();
                Assert.That(AddComponentHook.List("Tools/VRCFury"), Is.EquivalentTo(englishPaths));
            } finally {
                SessionState.SetBool(devModePreference, previousDevMode);
                VFLocale.SetLanguage(previousLanguage);
                MenuItems.RefreshToolsMenu();
            }
        }
    }
}
