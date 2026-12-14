using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using VF.Utils;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityLanguage = UnityEngine.SystemLanguage;

namespace VF.Localization {
    internal sealed class VFLocale {
        private abstract class Reflection : ReflectionHelper {
            private static readonly Type LocalizationDatabase = typeof(L10n).Assembly.GetType("UnityEditor.LocalizationDatabase");
            public static readonly Func<bool> IsEditorLocalizationEnabled = LocalizationDatabase
                ?.GetMatchingDelegate<Func<bool>>("get_enableEditorLocalization");
            public static readonly Func<UnityLanguage> GetEditorLanguage = LocalizationDatabase
                ?.GetMatchingDelegate<Func<UnityLanguage>>("get_currentEditorLanguage");
            public static readonly Func<UnityLanguage, string> GetCulture = LocalizationDatabase
                ?.GetMatchingDelegate<Func<UnityLanguage, string>>("GetCulture");
        }

        private const string DefaultLanguage = "en";
        private const string LanguagePreference = "com.vrcfury.language";
        private static readonly Regex pluralStart = new(@"\G\{([0-9]+):plural:", RegexOptions.CultureInvariant);

        private static readonly Lazy<string> catalogDirectory = new(() => {
            var package = PackageInfo.FindForAssembly(typeof(VFLocale).Assembly);
            if (package == null) throw new InvalidOperationException("Could not locate the VRCFury package.");
            return Path.Combine(package.resolvedPath, ".Localization");
        });
        private static readonly Lazy<string[]> supportedLanguages = new(() => Directory
            .EnumerateFiles(catalogDirectory.Value, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(language => language, StringComparer.Ordinal)
            .ToArray());
        private static volatile Lazy<(VFLocale locale, string languageOverride)> selection = new(() => {
            var saved = EditorPrefs.GetString(LanguagePreference);
            var languageOverride = SupportedLanguages.Contains(saved) ? saved : null;
            return (LoadLanguage(languageOverride ?? SystemLanguage), languageOverride);
        });

        public static IReadOnlyList<string> SupportedLanguages => supportedLanguages.Value;
        public static string SystemLanguage => FindDefaultLanguage(GetEditorCulture(), CultureInfo.CurrentUICulture);
        public static string SelectedLanguage => LanguageCode(Current.culture);
        public static string LanguageOverride => selection.Value.languageOverride;
        public static event Action LanguageChanged;

        internal static VFLocale Current => selection.Value.locale;

        internal static VFLocale English {
            get {
                var locale = Current;
                while (locale.fallback != null) locale = locale.fallback;
                return locale;
            }
        }

        public static string Tr(string key, params object[] arguments) {
            return Current.Format(key, arguments);
        }

        public static bool SetLanguage(string languageOverride) {
            if (languageOverride != null && !SupportedLanguages.Contains(languageOverride)) {
                throw new ArgumentException("Unsupported VRCFury language.", nameof(languageOverride));
            }
            var language = languageOverride ?? SystemLanguage;
            if (LanguageOverride == languageOverride && SelectedLanguage == language) return false;

            var locale = LoadLanguage(language);
            if (languageOverride == null) EditorPrefs.DeleteKey(LanguagePreference);
            else EditorPrefs.SetString(LanguagePreference, languageOverride);
            selection = new(() => (locale, languageOverride));
            LanguageChanged?.Invoke();
            return true;
        }

        internal static string FindDefaultLanguage(CultureInfo editorCulture, CultureInfo systemCulture) {
            if (editorCulture != null && editorCulture.TwoLetterISOLanguageName != DefaultLanguage) {
                var editorLanguage = FindSupportedLanguage(editorCulture);
                if (editorLanguage != DefaultLanguage) return editorLanguage;
            }
            return FindSupportedLanguage(systemCulture);
        }

        private static CultureInfo GetEditorCulture() {
            if (Reflection.IsEditorLocalizationEnabled?.Invoke() != true) return null;
            var language = Reflection.GetEditorLanguage?.Invoke();
            if (language is null or UnityLanguage.English or UnityLanguage.Unknown) return null;

            var culture = Reflection.GetCulture?.Invoke(language.Value);
            if (string.IsNullOrEmpty(culture)) return null;
            try {
                return CultureInfo.GetCultureInfo(culture);
            } catch (CultureNotFoundException) {
                return null;
            }
        }

        private static string FindSupportedLanguage(CultureInfo preferredCulture) {
            for (var culture = preferredCulture; !culture.Equals(CultureInfo.InvariantCulture); culture = culture.Parent) {
                var language = LanguageCode(culture);
                if (SupportedLanguages.Contains(language)) return language;
            }
            return DefaultLanguage;
        }

        private static string LanguageCode(CultureInfo culture) => culture.Name.ToLowerInvariant();

        private static VFLocale LoadLanguage(string language) => Load(catalogDirectory.Value, CultureInfo.GetCultureInfo(language));

        public static VFLocale Load(string directory, CultureInfo preferredCulture) {
            string GetPath(CultureInfo culture) => Path.Combine(directory, LanguageCode(culture) + ".json");

            var defaultCulture = CultureInfo.GetCultureInfo(DefaultLanguage);
            var defaultLocale = new VFLocale(defaultCulture, File.ReadAllText(GetPath(defaultCulture)));
            return LoadPreferred(preferredCulture);

            VFLocale LoadPreferred(CultureInfo culture) {
                if (culture.Equals(CultureInfo.InvariantCulture) || culture.Equals(defaultCulture)) return defaultLocale;

                var parent = LoadPreferred(culture.Parent);
                var path = GetPath(culture);
                return File.Exists(path) ? new VFLocale(culture, File.ReadAllText(path), parent) : parent;
            }
        }

        private readonly CultureInfo culture;
        private readonly JObject messages;
        private readonly VFLocale fallback;

        public VFLocale(CultureInfo culture, string json, VFLocale fallback = null) {
            this.culture = culture;
            this.fallback = fallback;
            messages = JObject.Parse(json, new JsonLoadSettings {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
        }

        public string Format(string key, params object[] arguments) {
            var message = messages[key];
            if (message == null && fallback != null) return fallback.Format(key, arguments);
            if (message?.Type != JTokenType.String) {
                throw new FormatException($"Missing text for '{key}' in the {culture.Name} translation catalog.");
            }
            var template = message.Value<string>();
            try {
                if (template.IndexOf(":plural:", StringComparison.Ordinal) >= 0) {
                    var resolved = new StringBuilder(template.Length);
                    ResolvePlurals(template, arguments, resolved);
                    template = resolved.ToString();
                }
                return arguments.Length == 0 ? template : string.Format(culture, template, arguments);
            } catch (Exception ex) when (ex is FormatException or OverflowException) {
                throw new FormatException($"Invalid text for '{key}' in the {culture.Name} translation catalog. {ex.Message}", ex);
            }
        }

        /**
         * Resolves explicit plural blocks and leaves ordinary placeholders for string.Format.
         * Within a selected form, {} refers to that block's count argument.
         */
        private void ResolvePlurals(
            string template,
            object[] arguments,
            StringBuilder resolved,
            string countPlaceholder = null
        ) {
            for (var position = 0; position < template.Length; position++) {
                var current = template[position];
                if (current != '{' || position + 1 == template.Length) {
                    resolved.Append(current);
                    continue;
                }
                var next = template[position + 1];
                if (next == '{') {
                    resolved.Append("{{");
                    position++;
                    continue;
                }
                if (next == '}' && countPlaceholder != null) {
                    resolved.Append(countPlaceholder);
                    position++;
                    continue;
                }
                var start = pluralStart.Match(template, position);
                if (!start.Success) {
                    resolved.Append(current);
                    continue;
                }

                var indexText = start.Groups[1].Value;
                if (!int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= arguments.Length) {
                    throw new FormatException($"Missing plural argument {indexText}.");
                }
                var count = arguments[index];
                if (count is not (sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal)) {
                    throw new FormatException($"Plural argument {index} must be a number.");
                }
                if (!PluralRules.IsoLangToDelegate.TryGetValue(culture.TwoLetterISOLanguageName, out var pluralRule)) {
                    throw new FormatException("This language has no plural rule.");
                }
                position += start.Length;
                var forms = ReadPluralForms(template, ref position);
                var form = pluralRule(Math.Abs(Convert.ToDecimal(count, CultureInfo.InvariantCulture)), forms.Count);
                if ((uint)form >= (uint)forms.Count) throw new FormatException("Invalid number of plural forms.");
                ResolvePlurals(forms[form], arguments, resolved, "{" + indexText + "}");
            }
        }

        /** Reads the alternatives up to the block's closing brace, leaving pipes inside nested placeholders intact. */
        private static List<string> ReadPluralForms(string template, ref int position) {
            var forms = new List<string>();
            var start = position;
            var depth = 0;
            for (; position < template.Length; position++) {
                var current = template[position];
                if (current == '{') depth++;
                else if (current == '}' && depth > 0) depth--;
                else if (depth == 0 && (current == '|' || current == '}')) {
                    forms.Add(template.Substring(start, position - start));
                    if (current == '}') return forms;
                    start = position + 1;
                }
            }
            throw new FormatException("Plural block is missing a closing brace.");
        }
    }
}
