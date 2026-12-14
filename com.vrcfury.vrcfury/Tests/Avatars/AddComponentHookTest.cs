using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using VF.Hooks;
using VF.Localization;
using VF.Utils;

namespace VF.Tests {
    internal class AddComponentHookTest {
        [Test]
        public void SwitchingLanguagesReplacesFeatureEntriesInTheComponentMenu() {
            const string english = "Component/VRCFury/Toggle (VRCFury)";
            const string japanese = "Component/VRCFury/トグル (VRCFury)";
            const string legacy = "Component/VRCFury/SPS Plug (VRCFury)";
            var refresh = typeof(AddComponentHook).GetMatchingDelegate<EditorApplication.CallbackFunction>("AddToMenu");
            var getSubmenus = typeof(Unsupported).GetMatchingDelegate<Func<string, string[]>>("GetSubmenus");
            var previousLanguage = VFLocale.LanguageOverride;

            string[] Entries() => getSubmenus("Component")
                .Where(path => path.StartsWith("Component/VRCFury/", StringComparison.Ordinal))
                .ToArray();

            void RefreshMenu(bool scheduled = false) {
                if (scheduled) Assert.That(EditorApplication.delayCall?.GetInvocationList(), Does.Contain(refresh));
                EditorApplication.delayCall -= refresh;
                refresh();
            }

            try {
                VFLocale.SetLanguage("en");
                RefreshMenu();
                var paths = Entries();
                Assert.That(paths, Does.Contain(english));
                Assert.That(paths, Does.Contain(legacy));

                VFLocale.SetLanguage("ja");
                RefreshMenu(scheduled: true);
                paths = Entries();
                Assert.That(paths, Does.Contain(japanese));
                Assert.That(paths, Does.Not.Contain(english));
                Assert.That(paths, Does.Contain(legacy));

                VFLocale.SetLanguage("en");
                RefreshMenu(scheduled: true);
                paths = Entries();
                Assert.That(paths, Does.Contain(english));
                Assert.That(paths, Does.Not.Contain(japanese));
                Assert.That(paths, Does.Contain(legacy));
            } finally {
                VFLocale.SetLanguage(previousLanguage);
                RefreshMenu();
            }
        }
    }
}
