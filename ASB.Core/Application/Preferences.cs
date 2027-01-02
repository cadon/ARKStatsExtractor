using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using static ARKBreedingStats.uiControls.StatWeighting;

namespace ASB.Application
{
    public enum Theme { System, Light, Dark }

    public enum TextSize { Normal, Large, ExtraLarge, Huge }

    public enum AccentColor { Teal, Blue, Violet, Pink, Amber }

    /// <summary>
    /// Things the user is informed about when their time is over.
    /// </summary>
    public enum AlarmKind { Timer, Birth, Adult }

    /// <summary>
    /// What happens with an exported file after its creature was added to the library.
    /// </summary>
    public enum ImportedFile { Keep, Move, Delete }

    /// <summary>
    /// Color regions that are displayed: the ones the species uses, all six, or only the ones that are visible in the game.
    /// </summary>
    public enum ColorRegions { Used, All, Visible }

    /// <summary>
    /// Settings of the user. They are saved in a separate file, not in the library that is shared with the original application.
    /// </summary>
    public sealed class Preferences
    {
        public const int MaxRecentFiles = 8;
        public const int NamePatternCount = 6;

        // appearance
        public Theme Theme { get; set; } = Theme.System;
        public TextSize TextSize { get; set; } = TextSize.Normal;
        public AccentColor Accent { get; set; }

        /// <summary>
        /// Colors of the levels in the library, see <see cref="LevelColorsOf"/>. Empty: only high levels are highlighted.
        /// </summary>
        public Dictionary<string, LevelColors> LevelColors { get; set; } = new();

        /// <summary>
        /// Empty: language of Windows.
        /// </summary>
        public string Language { get; set; } = string.Empty;
        public bool SidebarCollapsed { get; set; }
        public WindowSize Window { get; set; }

        // library
        public string LastLibrary { get; set; }
        public List<string> RecentLibraries { get; set; } = new();
        public int BackupCount { get; set; } = 10;
        /// <summary>
        /// A new library gets the server settings of the opened one.
        /// </summary>
        public bool NewLibraryKeepsServer { get; set; } = true;
        public List<string> LibraryColumns { get; set; } = new();
        public List<SavedFilter> LibraryFilters { get; set; } = new();
        /// <summary>
        /// Empty: the default columns. Names of ExportImportCreatures.TableExportFields.
        /// </summary>
        public List<string> TableFields { get; set; } = new();
        public ColorRegions ColorRegions { get; set; }

        /// <summary>
        /// Stats without use for the species count for the records, too.
        /// </summary>
        public bool RecordsOfUselessStats { get; set; }
        public List<int> ConsideredStats { get; set; } = new() { Stats.Health, Stats.Stamina, Stats.Weight, Stats.MeleeDamageMultiplier };

        // import
        public string ExportFolder { get; set; }
        public List<string> MoreExportFolders { get; set; } = new();
        public bool ExportFolderWatched { get; set; } = true;
        public bool ServerSettingsFromExportGun { get; set; } = true;
        public bool TamerIsOwner { get; set; }
        public string DefaultOwner { get; set; }
        public string DefaultTribe { get; set; }
        public string DefaultServer { get; set; }

        /// <summary>
        /// Exported creatures with a clear result are added without asking.
        /// </summary>
        public bool AddExportedAutomatically { get; set; }
        public ImportedFile AfterImport { get; set; }
        public bool CopyNameAfterImport { get; set; }
        public bool ImportSound { get; set; }

        /// <summary>
        /// The user has to confirm the import of more files at once. 0: never.
        /// </summary>
        public int ConfirmImportOver { get; set; } = 50;

        /// <summary>
        /// Lowest taming effectiveness of imported creatures, 0 to 1. A higher value reduces the possible results.
        /// </summary>
        public double MinimumEffectiveness { get; set; }

        // live connection with the mod Export Gun
        public string ExportGunToken { get; set; }
        public bool ExportGunConnectAtStart { get; set; }

        /// <summary>
        /// Hides information that must not be visible in a stream.
        /// </summary>
        public bool StreamerMode { get; set; }

        // window of the game
        public ScreenPreferences Screen { get; set; } = new();
        public OverlayPreferences Overlay { get; set; } = new();

        // savegames of ARK: Survival Evolved
        public bool SavegameUnclaimedBabies { get; set; }
        public bool SavegameCryopods { get; set; } = true;
        public bool SavegameIgnoreUnknownSpecies { get; set; } = true;
        public string SavegameTribe { get; set; }
        public List<SavegameServer> SavegameServers { get; set; } = new();

        // names
        public List<string> NamePatterns { get; set; } = new();
        public bool ApplyNamePatternOnImport { get; set; }

        /// <summary>
        /// Texts for the function customreplace of the name patterns, one "text = replacement" per line.
        /// </summary>
        public string NameReplacements { get; set; }

        // breeding
        public Dictionary<string, SpeciesPriorities> StatPriorities { get; set; } = new();
        public BreedingOptions Breeding { get; set; } = new();
        /// <summary>
        /// Colors the user is looking for: blueprint path of the species, then a list of color ids for each of the six regions, e.g. "2, 14-22".
        /// </summary>
        public Dictionary<string, string[]> WantedColors { get; set; } = new();

        /// <summary>
        /// Colors to combine by breeding, per species. See <see cref="ColorGoals"/>.
        /// </summary>
        public Dictionary<string, byte?[]> ColorGoals { get; set; } = new();
        public List<SavedColorPattern> ColorPatterns { get; set; } = new();

        // pictures
        /// <summary>
        /// The pictures of the displayed species are downloaded once and saved.
        /// </summary>
        public bool ShowSpeciesImages { get; set; } = true;
        public Dictionary<string, int> Poses { get; set; } = new();

        // game
        public bool CommandsWithCheat { get; set; } = true;

        /// <summary>
        /// Some species of ASA have the taming values of food in the wrong order.
        /// </summary>
        public bool SwitchFoodTaming { get; set; } = true;

        // program
        public bool CheckForUpdates { get; set; }
        public string IgnoredVersion { get; set; }

        // following
        public bool TimerSound { get; set; } = true;

        /// <summary>
        /// Own sound files. Without a file the sound of the application is used.
        /// </summary>
        public Dictionary<AlarmKind, string> AlarmSounds { get; set; } = new();

        /// <summary>
        /// Informs this many minutes before the end, too. 0: only at the end.
        /// </summary>
        public int AlarmMinutesBefore { get; set; }
        public bool TemperatureInCelsius { get; set; } = true;

        public (double[] weights, StatValueEvenOdd[] oddEven) StatWeightsOf(Species species)
        {
            var weights = Enumerable.Repeat(1d, Stats.StatsCount).ToArray();
            var oddEven = new StatValueEvenOdd[Stats.StatsCount];
            if (StatPriorities.TryGetValue(species.blueprintPath, out var priorities))
                for (var s = 0; s < Stats.StatsCount; s++)
                {
                    if (priorities.Weights.TryGetValue(s, out var weight)) weights[s] = weight;
                    if (priorities.OddEven.TryGetValue(s, out var parity)) oddEven[s] = parity;
                }
            return (weights, oddEven);
        }

        /// <summary>
        /// The most specific colors: of a stat of a species, of a species, of a stat, of all levels.
        /// </summary>
        /// <returns>Null if the levels have no own colors.</returns>
        public LevelColors LevelColorsOf(Species species, int stat)
        {
            if (LevelColors.Count == 0) return null;
            foreach (var key in new[] { Application.LevelColors.KeyOf(species, stat), Application.LevelColors.KeyOf(species, null), Application.LevelColors.KeyOf(null, stat), Application.LevelColors.KeyOf(null, null) })
                if (LevelColors.TryGetValue(key, out var colors)) return colors;
            return null;
        }

        public byte?[] ColorGoalOf(Species species) => ColorGoals.TryGetValue(species.blueprintPath, out var colors) && colors?.Length == Ark.ColorRegionCount ? colors : new byte?[Ark.ColorRegionCount];

        public void AddRecentLibrary(string path)
        {
            RecentLibraries = RecentLibraries.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).Prepend(path).Take(MaxRecentFiles).ToList();
            LastLibrary = path;
        }
    }

    /// <summary>
    /// Filters of the library with a name.
    /// </summary>
    public sealed class SavedFilter
    {
        public string Name { get; set; }
        public string Query { get; set; }

        /// <summary>
        /// Blueprint path, null: all species.
        /// </summary>
        public string Species { get; set; }
        public Sex? Sex { get; set; }
        public string Status { get; set; }
        public string Tag { get; set; }
        public Dictionary<int, int> StatMinimums { get; set; } = new();
    }

    /// <summary>
    /// Reading creatures from the screen.
    /// </summary>
    public sealed class ScreenPreferences
    {
        /// <summary>
        /// Name of the process of the game.
        /// </summary>
        public string Process { get; set; } = "ArkAscended";
        public int WhiteThreshold { get; set; } = ScreenReader.DefaultWhiteThreshold;
        public bool IgnoreImprinting { get; set; }

        /// <summary>
        /// See <see cref="ScreenReader.Read"/>.
        /// </summary>
        public string Replacements { get; set; }
    }

    /// <summary>
    /// Texts above the game. The positions are pixels of the game.
    /// </summary>
    public sealed class OverlayPreferences
    {
        public bool Timers { get; set; } = true;
        public bool Incubations { get; set; } = true;
        public bool Growing { get; set; } = true;
        public bool KeepExpired { get; set; }
        public bool ReadInventory { get; set; }
        public bool Parents { get; set; } = true;
        public bool Voice { get; set; }
        public string NoteTitle { get; set; }

        /// <summary>
        /// Name pattern with additional information about an imported creature.
        /// </summary>
        public string ImportPattern { get; set; }

        public double Scale { get; set; } = 1;
        public int InfoSeconds { get; set; } = 10;
        public int InfoWidth { get; set; } = 400;
        public int InfoX { get; set; } = 30;
        public int InfoY { get; set; } = 30;
        public int TimersX { get; set; } = 30;
        public int TimersY { get; set; } = 30;

        /// <summary>
        /// Uses X and Y instead of the window of the game.
        /// </summary>
        public bool UsePosition { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed record WindowSize(double Width, double Height, bool IsMaximized);

    /// <summary>
    /// Importance of the stats of a species for breeding. Stats that are not listed have the weight 1. Negative weight: low levels are better.
    /// </summary>
    public sealed class SpeciesPriorities
    {
        public Dictionary<int, double> Weights { get; set; } = new();
        public Dictionary<int, StatValueEvenOdd> OddEven { get; set; } = new();
    }
}
