using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ARKBreedingStats;
using ARKBreedingStats.Properties;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Application;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Saves the settings of the user in a separate file and passes them to the classes of the original application.
    /// </summary>
    public sealed class PreferencesStore
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        private static readonly string[] OfThisComputer = { nameof(Preferences.ExportGunToken), nameof(Preferences.Window), nameof(Preferences.LastLibrary), nameof(Preferences.RecentLibraries), nameof(Preferences.IgnoredVersion), nameof(Preferences.SavegameServers), nameof(Preferences.AlarmSounds) };
        private readonly string _path;

        public PreferencesStore(string path)
        {
            _path = path;
            Current = Load();
            Apply();
        }

        public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ARK Smart Breeding Modern UI", "preferences.json");

        /// <summary>
        /// Folder for the files of this application.
        /// </summary>
        public string Folder => Path.GetDirectoryName(_path);

        public event Action Changed;

        public Preferences Current { get; }

        /// <summary>
        /// False if the last change could not be saved.
        /// </summary>
        public bool IsSaved { get; private set; } = true;

        public void Update(Action<Preferences> change)
        {
            change(Current);
            Apply();
            Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// Saves a copy of the settings for another computer, without the password and the files of this one.
        /// </summary>
        /// <exception cref="IOException"/>
        /// <exception cref="UnauthorizedAccessException"/>
        public void Export(string path)
        {
            var settings = JsonSerializer.SerializeToNode(Current, Options)!.AsObject();
            foreach (var name in OfThisComputer) settings.Remove(name);
            File.WriteAllText(path, settings.ToJsonString(Options));
        }

        /// <summary>
        /// Uses the settings of an exported file. Settings that are not in the file are not changed.
        /// </summary>
        /// <returns>False if the file has no settings.</returns>
        /// <exception cref="IOException"/>
        /// <exception cref="UnauthorizedAccessException"/>
        public bool Import(string path)
        {
            Preferences settings;
            HashSet<string> names;
            try
            {
                var content = File.ReadAllText(path);
                settings = JsonSerializer.Deserialize<Preferences>(content, Options);
                names = JsonNode.Parse(content) is JsonObject o ? o.Where(p => p.Value != null).Select(p => p.Key).Except(OfThisComputer).ToHashSet() : null;
            }
            catch (JsonException)
            {
                return false;
            }
            var properties = typeof(Preferences).GetProperties().Where(p => p.CanWrite && names?.Contains(p.Name) == true).ToArray();
            if (properties.Length == 0) return false;
            Update(current =>
            {
                foreach (var p in properties) p.SetValue(current, p.GetValue(settings));
            });
            return true;
        }

        private Preferences Load()
        {
            try
            {
                if (File.Exists(_path)) return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(_path), Options) ?? new Preferences();
            }
            catch (JsonException)
            {
                // keep the damaged file for the user, start with the default settings
                try { File.Copy(_path, _path + ".damaged", true); }
                catch (IOException) { /* nothing more to do */ }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                IsSaved = false;
            }
            return new Preferences();
        }

        /// <summary>
        /// The species keep which regions are displayed.
        /// </summary>
        private static void UseColorRegions(bool all, bool onlyVisible)
        {
            var settings = Settings.Default;
            if (settings.AlwaysShowAllColorRegions == all && settings.HideInvisibleColorRegions == onlyVisible) return;
            (settings.AlwaysShowAllColorRegions, settings.HideInvisibleColorRegions) = (all, onlyVisible);
            foreach (var species in Values.V.Species ?? new List<Species>()) species.InitializeColorRegions();
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var temporaryPath = _path + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Current, Options));
                File.Move(temporaryPath, _path, true);
                IsSaved = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                IsSaved = false;
            }
        }

        private void Apply()
        {
            var settings = Settings.Default;
            settings.celsius = Current.TemperatureInCelsius;
            settings.ImportExportUseTamerStringForOwner = Current.TamerIsOwner;
            settings.ExportCreatureFolders = string.IsNullOrEmpty(Current.ExportFolder) ? null : new[] { Current.ExportFolder };
            settings.NamingPatterns = Enumerable.Range(0, Preferences.NamePatternCount).Select(i => Current.NamePatterns.ElementAtOrDefault(i) ?? string.Empty).ToArray();
            settings.consideredStats = Current.ConsideredStats.Aggregate(0, (flags, s) => flags | (1 << s));
            settings.AdminConsoleCommandWithCheat = Current.CommandsWithCheat;
            settings.SwitchFoodTaTm = Current.SwitchFoodTaming;
            settings.ConsiderWastedStatsForTopCreatures = Current.RecordsOfUselessStats;
            UseColorRegions(Current.ColorRegions == ColorRegions.All, Current.ColorRegions == ColorRegions.Visible);
            settings.ImportLowerBoundTE = Current.MinimumEffectiveness;
            settings.SaveFileImportUnclaimedBabies = Current.SavegameUnclaimedBabies;
            settings.SaveImportCryo = Current.SavegameCryopods;
            settings.IgnoreUnknownBlueprintsOnSaveImport = Current.SavegameIgnoreUnknownSpecies;
            settings.ImportTribeNameFilter = Current.SavegameTribe;
            settings.CreatureTableExportFields = Current.TableFields.Count == 0 ? null
                : Current.TableFields.Select(f => Enum.TryParse(f, out ARKBreedingStats.Library.ExportImportCreatures.TableExportFields field) ? (int)field : -1).Where(f => f >= 0).ToArray();
            foreach (var (blueprint, colors) in Current.WantedColors) Form1.ColorOptionsWantedRegions.Set(blueprint, colors);
        }
    }
}
