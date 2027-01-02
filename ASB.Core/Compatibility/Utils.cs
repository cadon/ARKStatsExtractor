using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using ARKBreedingStats.Library;

namespace ARKBreedingStats
{
    /// <summary>
    /// The functions of Utils of the original application that don't depend on Windows Forms, with identical results.
    /// </summary>
    public static class Utils
    {
        /// <summary>
        /// Keys of the stats in the translation files.
        /// </summary>
        private static readonly string[] StatNameKeys = { "Health", "Stamina", "Torpidity", "Oxygen", "Food", "Water", "Temperature", "Weight", "Damage", "Speed", "Fortitude", "Crafting Speed" };

        /// <summary>
        /// Stat index of a localized or English stat abbreviation, used in name patterns.
        /// </summary>
        public static Dictionary<string, int> StatAbbreviationToIndex { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Call after the language was changed.
        /// </summary>
        public static void InitializeLocalizations()
        {
            var indices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var culture in new[] { Loc.Culture, CultureInfo.InvariantCulture })
                for (var si = 0; si < Stats.StatsCount; si++)
                    indices.TryAdd(Loc.S(StatNameKeys[si] + "_Abb", culture), si);
            StatAbbreviationToIndex = indices;
        }

        public static string StatName(int statIndex, bool abbreviation = false, Dictionary<string, string> customStatNames = null, bool secondaryLanguage = false)
        {
            if (statIndex < 0 || statIndex >= StatNameKeys.Length) return string.Empty;
            if (customStatNames == null || !customStatNames.TryGetValue(statIndex.ToString(), out var key))
                key = StatNameKeys[statIndex];
            return Loc.S(abbreviation ? key + "_Abb" : key, secondaryCulture: secondaryLanguage);
        }

        /// <summary>
        /// The markup for the chat of the game doesn't work anymore, so only the text is used.
        /// </summary>
        public static string GetARKml(string text, int r, int g, int b) => text;

        public static string GetARKmlFromPercent(string text, int percent, double light = 0) => text;

        public static string SexSymbol(Sex sex) => sex switch
        {
            Sex.Male => "♂",
            Sex.Female => "♀",
            _ => "?"
        };

        public static string Duration(TimeSpan duration) => duration.ToString("d':'hh':'mm':'ss");

        public static string DurationUntil(TimeSpan duration) => $"{Duration(duration)} ({Loc.S("until")}: {ShortTimeDate(DateTime.Now.Add(duration))})";

        public static string ShortTimeDate(DateTime? dt, bool omitDateIfToday = true)
        {
            if (dt == null) return Loc.S("Unknown");
            return dt.Value.ToShortTimeString() + (omitDateIfToday && DateTime.Today == dt.Value.Date ? string.Empty : " - " + dt.Value.ToShortDateString());
        }

        /// <summary>
        /// Only for unique ids, i.e. ids of export files or save games, not the ones displayed in the game.
        /// </summary>
        public static Guid ConvertArkIdToGuid(long arkId)
        {
            var bytes = new byte[16];
            BitConverter.GetBytes(arkId).CopyTo(bytes, 0);
            return new Guid(bytes);
        }

        public static long ConvertCreatureGuidToArkId(Guid guid) => BitConverter.ToInt64(guid.ToByteArray(), 0);

        public static bool IsArkIdImported(long arkId, Guid guid) => arkId != 0 && guid == ConvertArkIdToGuid(arkId);

        /// <summary>
        /// Id as displayed in the game, not unique in rare cases.
        /// </summary>
        public static string ConvertImportedArkIdToIngameVisualization(long importedArkId) => $"{(int)(importedArkId >> 32)}{(int)importedArkId}";

        public static long ConvertArkIdsToLongArkId(int id1, int id2) => ((long)id1 << 32) | (id2 & 0xFFFFFFFFL);

        public static (int, int) ConvertArkId64ToArkIds32(long id) => ((int)(id >> 32), (int)id);

        /// <summary>
        /// All combinations with one element of each sequence.
        /// </summary>
        public static IList<IList<T>> CartesianProduct<T>(this IEnumerable<IEnumerable<T>> sequences)
        {
            IEnumerable<IEnumerable<T>> combinations = new[] { Enumerable.Empty<T>() };
            combinations = sequences.Aggregate(combinations, (accumulator, sequence) => accumulator.SelectMany(start => sequence.Select(item => start.Append(item))));
            return combinations.Select(x => x.ToArray()).ToArray();
        }

        public static Version TryParseVersionAlsoWithOnlyMajor(string versionString) =>
            Version.TryParse(versionString, out var version) ? version
            : int.TryParse(versionString, out var major) ? new Version(major, 0)
            : new Version(0, 0);

        public static string ApplicationNameVersion { get; } = $"ARK Smart Breeding v{typeof(Utils).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}";

        /// <summary>
        /// Opens a web page. Other targets are ignored, the uri could be read from a file.
        /// </summary>
        public static void OpenUri(string uri)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps) return;
            Process.Start(new ProcessStartInfo(parsed.AbsoluteUri) { UseShellExecute = true });
        }
    }
}

namespace ARKBreedingStats.utils
{
    internal static class ExtensionMethods
    {
        /// <summary>
        /// Difference to the next larger value a float can represent, i.e. the precision of the value.
        /// </summary>
        public static float FloatPrecision(this float x)
        {
            if (float.IsNaN(x)) return x;
            if (x == 0) return -float.Epsilon; // same result as in the original application
            return BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToUInt32(BitConverter.GetBytes(x), 0) + 1), 0) - x;
        }
    }
}
