using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Component;
using VF.Hooks;
using VF.Localization;
using VF.Model;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Tests {
    internal class AddComponentHookTest {
        [Test]
        public void SwitchingLanguagesKeepsEnglishAndUpdatesTranslatedEntries() {
            string Path(string title) => $"Component/VRCFury/{title} (VRCFury)";
            var english = new[] {
                "Toggle",
                "Global Collider",
                "SPS Plug",
                "SPS Socket",
                "SPS Touch Zone",
                "Touch Sender",
                "Unlimited Parameters"
            }.Select(Path).ToArray();
            var japanese = new[] {
                "トグル",
                "グローバルコライダー",
                "SPS プラグ",
                "SPS ソケット",
                "SPS タッチゾーン",
                "タッチセンダー",
                "パラメータ容量の拡張"
            }.Select(Path).ToArray();
            var refresh = typeof(AddComponentHook).GetMatchingDelegate<EditorApplication.CallbackFunction>("AddToMenu");
            var getSubmenus = typeof(Unsupported).GetMatchingDelegate<Func<string, string[]>>("GetSubmenus");
            var previousLanguage = VFLocale.LanguageOverride;
            var previousSelection = Selection.objects;
            var obj = new GameObject("SPS menu test");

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
                var englishPaths = Entries();
                Assert.That(english.Except(englishPaths), Is.Empty);

                VFLocale.SetLanguage("ja");
                RefreshMenu(scheduled: true);
                var paths = Entries();
                Assert.That(japanese.Except(paths), Is.Empty);
                Assert.That(englishPaths.Except(paths), Is.Empty);
                Assert.That(paths, Is.Unique);

                Selection.activeGameObject = obj;
                Assert.That(EditorApplication.ExecuteMenuItem(Path("SPS プラグ")), Is.True);
                Assert.That(obj.asVf().GetComponent<VRCFuryHapticPlug>(), Is.Not.Null);
                Assert.That(EditorApplication.ExecuteMenuItem(Path("Toggle")), Is.True);
                Assert.That(obj.asVf().GetComponent<VRCFury>().content, Is.TypeOf<Toggle>());

                VFLocale.SetLanguage("en");
                RefreshMenu(scheduled: true);
                Assert.That(Entries(), Is.EquivalentTo(englishPaths));
            } finally {
                Selection.objects = previousSelection;
                UnityEngine.Object.DestroyImmediate(obj);
                VFLocale.SetLanguage(previousLanguage);
                RefreshMenu();
            }
        }
    }
}
