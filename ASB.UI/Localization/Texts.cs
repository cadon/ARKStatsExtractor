using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using ARKBreedingStats;

namespace ASB.UI.Localization
{
    /// <summary>
    /// Texts of the interface. The Portuguese text is the key, the other languages are in Localization/*.json.
    /// </summary>
    public sealed class Texts
    {
        public const string Portuguese = "pt-BR";
        public const string English = "en";

        private static readonly Lazy<IReadOnlyDictionary<string, string>> EnglishTexts = new(() => Load(English));

        private string _language = Portuguese;

        /// <param name="language">Empty: language of Windows, English if it is not Portuguese.</param>
        public void Use(string language)
        {
            _language = !string.IsNullOrEmpty(language) ? language
                : CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "pt" ? Portuguese : English;
            Culture = CultureInfo.GetCultureInfo(_language == Portuguese ? Portuguese : "en-US");
            Loc.Culture = Culture;
        }

        public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(Portuguese);

        public string Language => _language;

        public string this[string text] => _language == Portuguese ? text : EnglishTexts.Value.GetValueOrDefault(text, text);

        public string this[string text, params object[] values] => string.Format(Culture, this[text], values);

        /// <summary>
        /// Chooses the text by the number, which is the first value of the text.
        /// </summary>
        public string Count(int count, string one, string many) => string.Format(Culture, this[count == 1 ? one : many], count);

        /// <summary>
        /// "a, b e c"
        /// </summary>
        public string List(IEnumerable<string> items)
        {
            var list = items.ToArray();
            return list.Length < 2 ? string.Concat(list) : this["{0} e {1}", string.Join(", ", list[..^1]), list[^1]];
        }

        internal static IReadOnlyDictionary<string, string> Load(string language)
        {
            using var stream = typeof(Texts).Assembly.GetManifestResourceStream($"ASB.UI.Localization.{language}.json");
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream!);
        }
    }
}
