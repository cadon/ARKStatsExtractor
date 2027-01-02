using System.Collections.Concurrent;
using System.Threading.Tasks;
using ARKBreedingStats.species;
using ARKBreedingStats.SpeciesOptions;
using ARKBreedingStats.SpeciesOptions.ColorSettings;

namespace ARKBreedingStats
{
    /// <summary>
    /// Static options of the main window of the original application.
    /// </summary>
    public static class Form1
    {
        internal static readonly WantedColors ColorOptionsWantedRegions = new();

        public delegate void SetMessageLabelTextEventHandler(string text = null, System.Windows.Forms.MessageBoxIcon icon = System.Windows.Forms.MessageBoxIcon.None);

        /// <summary>
        /// Colors the user is looking for, per species.
        /// </summary>
        internal sealed class WantedColors
        {
            private readonly ConcurrentDictionary<string, ColorOptions<WantedRegionColors>> _options = new();

            public ColorOptions<WantedRegionColors> GetOptions(Species species) => _options.GetOrAdd(species.blueprintPath, _ => Create(null));

            public void Set(string blueprintPath, string[] colorIds) => _options[blueprintPath] = Create(colorIds);

            private static ColorOptions<WantedRegionColors> Create(string[] colorIds)
            {
                var options = new ColorOptions<WantedRegionColors> { Options = WantedRegionColors.GetDefaultOptions() };
                for (var i = 0; i < colorIds?.Length && i < options.Options.Length; i++)
                    options.Options[i].SetColorsWanted(colorIds[i], true, out _);
                return options;
            }
        }
    }
}

namespace ARKBreedingStats.Updater
{
    /// <summary>
    /// The values are part of the application, nothing is downloaded without the user asking for it.
    /// </summary>
    internal static class Updater
    {
        public const string ReleasesUrl = "https://github.com/cadon/ARKStatsExtractor/releases/latest";

        /// <summary>
        /// The game values are always read from the folder of the application.
        /// </summary>
        public static bool IsProgramInstalled => false;

        public static Task<bool> DownloadModsManifest() => Task.FromResult(false);

        public static bool DownloadModValuesFile(string fileName) => false;
    }
}
