using System.Globalization;
using System.Resources;

namespace ARKBreedingStats
{
    /// <summary>
    /// Translations of the original application (local/strings*.resx).
    /// The original class also sets the texts of Windows Forms controls.
    /// </summary>
    public static class Loc
    {
        private static readonly ResourceManager Resources = new("ARKBreedingStats.local.strings", typeof(Loc).Assembly);

        /// <summary>
        /// Not depending on the thread, because the calculations run on different threads.
        /// </summary>
        public static CultureInfo Culture { get; set; } = CultureInfo.CurrentUICulture;

        /// <summary>
        /// The language of exports is always the one of the application.
        /// </summary>
        public static bool UseSecondaryCulture => false;

        public static string S(string key, bool returnKeyIfValueNa = true, bool secondaryCulture = false) => S(key, Culture, returnKeyIfValueNa);

        public static string S(string key, CultureInfo culture, bool returnKeyIfValueNa = true) =>
            Resources.GetString(key, culture) ?? (returnKeyIfValueNa ? key : null);
    }
}
