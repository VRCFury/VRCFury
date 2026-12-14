using NUnit.Framework;
using VF.Localization;

namespace VF.Tests {
    public abstract class EnglishTestLocale {
        private string previousLanguage;

        [OneTimeSetUp]
        public void SelectEnglish() {
            // Tests that assert English diagnostics need a predictable locale.
            previousLanguage = VFLocale.LanguageOverride;
            VFLocale.SetLanguage("en");
        }

        [OneTimeTearDown]
        public void RestoreLanguage() {
            VFLocale.SetLanguage(previousLanguage);
        }
    }
}

[SetUpFixture]
public sealed class CommonTestLocale : VF.Tests.EnglishTestLocale { }
