using System;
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
        public void SwitchingLanguagesReplacesTheToolsMenuAndPreservesSettingCommands() {
            const string japaneseDevMode = "Tools/VRCFury/ユーティリティ/SPS の開発者モードを有効にする";
            const string devModePreference = "com.vrcfury.spsDevMode";
            var previousLanguage = VFLocale.LanguageOverride;
            var previousDevMode = SpsDevModeMenuItem.Get();
            var validate = typeof(SpsDevModeMenuItem).GetMatchingDelegate<Func<bool>>("Validate");

            try {
                VFLocale.SetLanguage("en");
                MenuItems.RefreshToolsMenu();
                var englishPaths = AddComponentHook.List("Tools/VRCFury");
                Assert.That(englishPaths, Does.Contain(MenuItems.spsDevMode));

                VFLocale.SetLanguage("ja");
                MenuItems.RefreshToolsMenu();
                MenuItems.RefreshToolsMenu();
                var japanesePaths = AddComponentHook.List("Tools/VRCFury");
                Assert.That(japanesePaths, Does.Not.Contain(MenuItems.spsDevMode));
                Assert.That(japanesePaths.Count(path => path == japaneseDevMode), Is.EqualTo(1));
                Assert.That(MenuItems.GetToolsPath(MenuItems.spsDevMode), Is.EqualTo(japaneseDevMode));

                SessionState.SetBool(devModePreference, true);
                Assert.That(validate(), Is.True);
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.True);
                Assert.That(EditorApplication.ExecuteMenuItem(japaneseDevMode), Is.True);
                Assert.That(SpsDevModeMenuItem.Get(), Is.False);
                Assert.That(validate(), Is.True);
                Assert.That(UnityEditor.Menu.GetChecked(japaneseDevMode), Is.False);

                VFLocale.SetLanguage("en");
                MenuItems.RefreshToolsMenu();
                Assert.That(AddComponentHook.List("Tools/VRCFury"), Is.EquivalentTo(englishPaths));
                Assert.That(MenuItems.GetToolsPath(MenuItems.spsDevMode), Is.EqualTo(MenuItems.spsDevMode));
            } finally {
                SessionState.SetBool(devModePreference, previousDevMode);
                VFLocale.SetLanguage(previousLanguage);
                MenuItems.RefreshToolsMenu();
            }
        }
    }
}
