namespace ARKBreedingStats.Properties
{
    /// <summary>
    /// The settings of the original application that influence calculation and import, with the same names and default values.
    /// They are saved in the settings file of this application, see ASB.Infrastructure.PreferencesStore.
    /// </summary>
    public sealed class Settings
    {
        public static Settings Default { get; } = new();

        // calculation
        /// <summary>Fields of ExportImportCreatures.TableExportFields</summary>
        public int[] CreatureTableExportFields;
        public bool AdminConsoleCommandWithCheat = true;
        public bool SwitchFoodTaTm = true;
        public bool MoveMutationLevelsOnExtractionIfUnique = true;
        public bool ConsiderWastedStatsForTopCreatures;
        public bool celsius = true;

        // colors
        public bool AlwaysShowAllColorRegions;
        public bool HideInvisibleColorRegions;

        // breeding
        public bool IgnoreSexInBreedingPlan;

        // reading the screen
        public string ocrFile = string.Empty;

        // new libraries
        public Ark.Game NewLibraryGame = Ark.Game.Asa;

        // names
        public string[] NamingPatterns = new string[6];
        public int consideredStats = (1 << Stats.Health) | (1 << Stats.Stamina) | (1 << Stats.Weight) | (1 << Stats.MeleeDamageMultiplier);

        // import
        public double ImportLowerBoundTE;
        public bool ImportExportUseTamerStringForOwner;
        public string[] ExportCreatureFolders;
        public bool SaveFileImportUnclaimedBabies;
        public bool SaveImportCryo = true;
        public bool IgnoreUnknownBlueprintsOnSaveImport = true;
        public string ImportTribeNameFilter;
    }
}
