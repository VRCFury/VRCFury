using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using VF.Localization;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace VF.Tests {
    internal class VFLocaleTest {
        [TestCase("ja-JP", "en-US", "ja")]
        [TestCase("ja", "de-DE", "ja")]
        [TestCase("en-GB", "ja-JP", "ja")]
        [TestCase("fr-FR", "ja-JP", "ja")]
        [TestCase("fr-FR", "de-DE", "en")]
        [TestCase(null, "ja-JP", "ja")]
        public void DefaultLanguagePrefersSupportedNonEnglishEditorLanguage(
            string editorCulture,
            string systemCulture,
            string expected
        ) {
            var result = VFLocale.FindDefaultLanguage(
                editorCulture == null ? null : CultureInfo.GetCultureInfo(editorCulture),
                CultureInfo.GetCultureInfo(systemCulture)
            );
            Assert.That(result, Is.EqualTo(expected));
        }

        [TestCase("en")]
        [TestCase("ja")]
        public void PackagedCatalogsBypassAssetImport(string language) {
            var package = PackageInfo.FindForAssembly(typeof(VFLocale).Assembly);
            var catalogPath = $".Localization/{language}.json";
            Assert.That(File.Exists(Path.Combine(package.resolvedPath, catalogPath)), Is.True, catalogPath);
            Assert.That(AssetDatabase.AssetPathToGUID($"{package.assetPath}/{catalogPath}"), Is.Empty);
        }

        [TestCase(0, "Reverted 0 redundant object reference overrides.")]
        [TestCase(1, "Reverted 1 redundant object reference override.")]
        [TestCase(2, "Reverted 2 redundant object reference overrides.")]
        [TestCase(-1, "Reverted -1 redundant object reference override.")]
        public void FormatsPluralFromPackagedEnglishCatalog(int count, string expected) {
            var locale = VFLocale.Load(CatalogDirectory(), CultureInfo.GetCultureInfo("en"));
            Assert.That(locale.Format("cleanupRedundantObjectReferences.result", count), Is.EqualTo(expected));
        }

        [Test]
        public void FormatsPlainMessagesAndAdditionalPluralArguments() {
            var locale = new VFLocale(CultureInfo.GetCultureInfo("en"), @"{
                ""greeting"": ""Welcome, {0}."",
                ""itemCount"": ""{0:plural:{1} has {} item.|{1} has {} items.}""
            }");

            Assert.That(locale.Format("greeting", "Harper"), Is.EqualTo("Welcome, Harper."));
            Assert.That(locale.Format("itemCount", 2, "Harper"), Is.EqualTo("Harper has 2 items."));
        }

        [Test]
        public void ResolvesIndependentAndNestedPluralBlocks() {
            var locale = new VFLocale(CultureInfo.GetCultureInfo("en"), @"{
                ""summary"": ""{0:plural:{} menu|{} menus} and {1:plural:{} parameter|{} parameters}"",
                ""detail"": ""{0:plural:{} menu ({1:plural:{} parameter|{} parameters})|{} menus}"",
                ""literal"": ""{{0:plural:menu|menus}} {0}""
            }");

            Assert.That(locale.Format("summary", 1, 3), Is.EqualTo("1 menu and 3 parameters"));
            Assert.That(locale.Format("summary", 2, 1), Is.EqualTo("2 menus and 1 parameter"));
            Assert.That(locale.Format("detail", 1, 3), Is.EqualTo("1 menu (3 parameters)"));
            Assert.That(locale.Format("detail", 2, 1), Is.EqualTo("2 menus"));
            Assert.That(locale.Format("literal", 1), Is.EqualTo("{0:plural:menu|menus} 1"));
        }

        [TestCase(1, "файл")]
        [TestCase(2, "файла")]
        [TestCase(5, "файлов")]
        public void FormatsAThreeFormLanguage(int count, string expected) {
            var locale = WithMessage("ru", "{0:plural:файл|файла|файлов}");
            Assert.That(locale.Format("message", count), Is.EqualTo(expected));
        }

        [Test]
        public void UsesTheCatalogCultureForFractionalCountsAndNumberFormatting() {
            var locale = WithMessage("fr", "{0:F2} {0:plural:seconde|secondes}");
            Assert.That(locale.Format("message", 1.5m), Is.EqualTo("1,50 seconde"));
            Assert.That(locale.Format("message", 2.5m), Is.EqualTo("2,50 secondes"));
        }

        [TestCase("{0:plural:item|items", 1)]
        [TestCase("{0:plural:item}", 1)]
        [TestCase("{1:plural:item|items}", 1)]
        [TestCase("{0:plural:item|items}", "1")]
        public void ReportsMalformedPluralBlocksWithKeyAndLocale(string template, object count) {
            var locale = WithMessage("en", template);
            Assert.That(
                () => locale.Format("message", count),
                Throws.TypeOf<FormatException>().With.Message.Contains("'message' in the en translation catalog")
            );
        }

        [Test]
        public void LoadsRegionalCatalogAndFallsBackByKeyUsingTheCatalogsOwnPluralRules() {
            var directory = Path.Combine(Path.GetTempPath(), "VRCFuryLocale-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                WriteCatalog(
                    directory,
                    "en",
                    @"""greeting"": ""Hello."",
                      ""count"": ""{0:plural:{} item|{} items}"""
                );
                WriteCatalog(directory, "fr", @"""greeting"": ""Bonjour.""");
                WriteCatalog(directory, "fr-ca", @"""regional"": ""Bienvenue.""");

                var region = VFLocale.Load(directory, CultureInfo.GetCultureInfo("fr-CA"));
                Assert.That(region.Format("regional"), Is.EqualTo("Bienvenue."));
                Assert.That(region.Format("greeting"), Is.EqualTo("Bonjour."));
                Assert.That(region.Format("count", 0), Is.EqualTo("0 items"));

                var missingRegion = VFLocale.Load(directory, CultureInfo.GetCultureInfo("fr-FR"));
                Assert.That(missingRegion.Format("greeting"), Is.EqualTo("Bonjour."));

                var missingLanguage = VFLocale.Load(directory, CultureInfo.GetCultureInfo("de-DE"));
                Assert.That(missingLanguage.Format("greeting"), Is.EqualTo("Hello."));
            } finally {
                foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
        }

        private static VFLocale WithMessage(string language, string template) {
            return new VFLocale(CultureInfo.GetCultureInfo(language), "{\"message\":\"" + template + "\"}");
        }

        private static string CatalogDirectory() => Path.Combine(
            PackageInfo.FindForAssembly(typeof(VFLocale).Assembly).resolvedPath,
            ".Localization"
        );

        private static void WriteCatalog(string directory, string language, string messages) {
            File.WriteAllText(Path.Combine(directory, language + ".json"), "{" + messages + "}");
        }
    }
}
