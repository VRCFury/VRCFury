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

            void AddSettingsItem(EditorMenuHook.MenuBuilder menu) {
                if (menu.GroupKey != MenuItems.Settings) return;
                menu.AddSeparator();
                menu.Add("menuItems.testCopy", () => {});
            }

            try {
                VFLocale.SetLanguage("en");
                EditorMenuHook.AddProjectTools += AddSettingsItem;
                EditorMenuHook.RefreshCommandMenus();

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
                EditorMenuHook.AddProjectTools -= AddSettingsItem;
                VFLocale.SetLanguage(previousLanguage);
                EditorMenuHook.RefreshCommandMenus();
            }
        }

        [Test]
        public void SwitchingLanguagesLocalizesMenusAndPreservesSettingCommands() {
            const string englishDevMode = "Tools/VRCFury/Utilities/Enable SPS Internal Dev Mode";
            const string japaneseDevMode = "Tools/VRCFury/ユーティリティ/SPS の内部開発モードを有効にする";
            const string gameObjectMenu = "GameObject/VRCFury";
            const string englishSocket = gameObjectMenu + "/Create SPS Socket";
            const string japaneseSocket = gameObjectMenu + "/SPS ソケットを作成";
            const string englishPlug = gameObjectMenu + "/Create SPS Plug";
            const string japanesePlug = gameObjectMenu + "/SPS プラグを作成";
            const string projectMenu = "Assets/VRCFury";
            const string englishReferences = projectMenu + "/Log References";
            const string japaneseReferences = projectMenu + "/参照をログに出力";
            const string devModePreference = "com.vrcfury.spsDevMode";
            var previousLanguage = VFLocale.LanguageOverride;
            var previousDevMode = SpsDevModeMenuItem.Get();

            try {
                VFLocale.SetLanguage("en");
                EditorMenuHook.RefreshCommandMenus();
                var englishPaths = EditorMenuHook.List("Tools/VRCFury");
                Assert.That(englishPaths, Does.Contain(englishDevMode));
                Assert.That(EditorMenuHook.List(gameObjectMenu), Does.Contain(englishSocket).And.Contain(englishPlug));
                Assert.That(EditorMenuHook.List(projectMenu), Does.Contain(englishReferences));

                SessionState.SetBool(devModePreference, true);
                VFLocale.SetLanguage("ja");
                EditorMenuHook.RefreshCommandMenus();
                EditorMenuHook.RefreshCommandMenus();
                var japanesePaths = EditorMenuHook.List("Tools/VRCFury");
                Assert.That(japanesePaths, Does.Not.Contain(englishDevMode));
                Assert.That(japanesePaths.Count(path => path == japaneseDevMode), Is.EqualTo(1));
                var gameObjectPaths = EditorMenuHook.List(gameObjectMenu);
                Assert.That(gameObjectPaths, Does.Contain(japaneseSocket).And.Contain(japanesePlug));
                Assert.That(gameObjectPaths, Does.Not.Contain(englishSocket).And.Not.Contain(englishPlug));
                var projectPaths = EditorMenuHook.List(projectMenu);
                Assert.That(projectPaths, Does.Contain(japaneseReferences).And.Not.Contain(englishReferences));
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.True);
                Assert.That(EditorApplication.ExecuteMenuItem(japaneseDevMode), Is.True);
                Assert.That(SpsDevModeMenuItem.Get(), Is.False);
                EditorMenuHook.RefreshCommandMenus();
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.False);

                VFLocale.SetLanguage("en");
                EditorMenuHook.RefreshCommandMenus();
                Assert.That(EditorMenuHook.List("Tools/VRCFury"), Is.EquivalentTo(englishPaths));
                Assert.That(EditorMenuHook.List(gameObjectMenu), Does.Contain(englishSocket).And.Contain(englishPlug));
                Assert.That(EditorMenuHook.List(projectMenu), Does.Contain(englishReferences));
            } finally {
                SessionState.SetBool(devModePreference, previousDevMode);
                VFLocale.SetLanguage(previousLanguage);
                EditorMenuHook.RefreshCommandMenus();
            }
        }
    }
}
