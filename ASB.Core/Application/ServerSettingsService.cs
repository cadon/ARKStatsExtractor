using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ARKBreedingStats;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.values;
using ASB.Infrastructure;

namespace ASB.Application
{
    /// <summary>
    /// Reads and writes the settings of a server: Game.ini, GameUserSettings.ini or a server file of the mod Export Gun.
    /// </summary>
    public sealed class ServerSettingsService
    {
        private static readonly (string name, int index)[] StatMultipliers =
        {
            ("PerLevelStatsMultiplier_DinoTamed_Add", ServerMultipliers.IndexTamingAdd),
            ("PerLevelStatsMultiplier_DinoTamed_Affinity", ServerMultipliers.IndexTamingMult),
            ("PerLevelStatsMultiplier_DinoTamed", ServerMultipliers.IndexLevelDom),
            ("PerLevelStatsMultiplier_DinoWild", ServerMultipliers.IndexLevelWild)
        };

        /// <summary>
        /// Multipliers with a single value, with their name in the files.
        /// </summary>
        public static readonly IReadOnlyList<(string name, Func<ServerMultipliers, double> get, Action<ServerMultipliers, double> set)> Multipliers =
            new (string, Func<ServerMultipliers, double>, Action<ServerMultipliers, double>)[]
            {
                ("TamingSpeedMultiplier", m => m.TamingSpeedMultiplier, (m, v) => m.TamingSpeedMultiplier = v),
                ("DinoCharacterFoodDrainMultiplier", m => m.DinoCharacterFoodDrainMultiplier, (m, v) => m.DinoCharacterFoodDrainMultiplier = v),
                ("WildDinoCharacterFoodDrainMultiplier", m => m.WildDinoCharacterFoodDrainMultiplier, (m, v) => m.WildDinoCharacterFoodDrainMultiplier = v),
                ("TamedDinoCharacterFoodDrainMultiplier", m => m.TamedDinoCharacterFoodDrainMultiplier, (m, v) => m.TamedDinoCharacterFoodDrainMultiplier = v),
                ("WildDinoTorporDrainMultiplier", m => m.WildDinoTorporDrainMultiplier, (m, v) => m.WildDinoTorporDrainMultiplier = v),
                ("MatingSpeedMultiplier", m => m.MatingSpeedMultiplier, (m, v) => m.MatingSpeedMultiplier = v),
                ("MatingIntervalMultiplier", m => m.MatingIntervalMultiplier, (m, v) => m.MatingIntervalMultiplier = v),
                ("EggHatchSpeedMultiplier", m => m.EggHatchSpeedMultiplier, (m, v) => m.EggHatchSpeedMultiplier = v),
                ("BabyMatureSpeedMultiplier", m => m.BabyMatureSpeedMultiplier, (m, v) => m.BabyMatureSpeedMultiplier = v),
                ("BabyFoodConsumptionSpeedMultiplier", m => m.BabyFoodConsumptionSpeedMultiplier, (m, v) => m.BabyFoodConsumptionSpeedMultiplier = v),
                ("BabyCuddleIntervalMultiplier", m => m.BabyCuddleIntervalMultiplier, (m, v) => m.BabyCuddleIntervalMultiplier = v),
                ("BabyImprintAmountMultiplier", m => m.BabyImprintAmountMultiplier, (m, v) => m.BabyImprintAmountMultiplier = v),
                ("BabyImprintingStatScaleMultiplier", m => m.BabyImprintingStatScaleMultiplier, (m, v) => m.BabyImprintingStatScaleMultiplier = v)
            };

        private static readonly HashSet<string> EventMultipliers = new()
        {
            "TamingSpeedMultiplier", "MatingIntervalMultiplier", "EggHatchSpeedMultiplier", "BabyMatureSpeedMultiplier", "BabyImprintAmountMultiplier", "BabyCuddleIntervalMultiplier",
            "BabyFoodConsumptionSpeedMultiplier", "TamedDinoCharacterFoodDrainMultiplier"
        };

        private const int OfficialDifficulty = 5;
        private const int LevelsPerDifficulty = 30;

        private readonly LibraryService _library;

        public ServerSettingsService(LibraryService library) => _library = library;

        /// <summary>
        /// The library has the multipliers of the official servers.
        /// </summary>
        public bool IsOfficial
        {
            get
            {
                var (current, official) = (_library.Current.serverMultipliers, GameData.OfficialMultipliers);
                return !current.SinglePlayerSettings && !current.AtlasSettings && Multipliers.All(m => m.get(current) == m.get(official))
                    && Enumerable.Range(0, Stats.StatsCount).All(s => current.statMultipliers[s].SequenceEqual(official.statMultipliers[s]));
            }
        }

        /// <summary>
        /// Uses the multipliers of the official servers.
        /// </summary>
        public void UseOfficial()
        {
            UsePreset(ServerMultipliersPresets.Official);
            if (_library.Current.serverMultipliers.SinglePlayerSettings) _library.UpdateServer(l => l.serverMultipliers.SinglePlayerSettings = false);
        }

        /// <summary>
        /// Uses known multipliers. If speed can be leveled is not part of them.
        /// </summary>
        public void UsePreset(string name)
        {
            var preset = Values.V.serverMultipliersPresets.GetPreset(name);
            // some presets are only for the other multipliers
            preset.statMultipliers ??= GameData.OfficialMultipliers.statMultipliers;
            _library.UpdateServer(l =>
            {
                (preset.AllowSpeedLeveling, preset.AllowFlyerSpeedLeveling, preset.SinglePlayerSettings) = (l.serverMultipliers.AllowSpeedLeveling, l.serverMultipliers.AllowFlyerSpeedLeveling, l.serverMultipliers.SinglePlayerSettings);
                l.serverMultipliers = preset;
            });
        }

        /// <summary>
        /// Uses the settings of the files. Settings that are not in the files get the values of the official servers.
        /// </summary>
        /// <returns>Number of found settings, 0 if nothing was changed.</returns>
        public int Read(IReadOnlyList<string> paths)
        {
            var texts = new StringBuilder();
            foreach (var path in paths)
            {
                if (Path.GetExtension(path).Equals(".ini", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    texts.AppendLine(File.ReadAllText(path));
                    continue;
                }
                if (ImportExportGun.ReadServerMultipliers(path, out _) is not { } server) continue;
                return Use(server, null) ? Multipliers.Count + StatMultipliers.Length * Stats.StatsCount : 0;
            }
            return Read(texts.ToString());
        }

        /// <summary>
        /// Uses the settings the mod Export Gun saved for a creature: next to the file of the creature there is a folder with the settings of each server.
        /// </summary>
        /// <returns>True if the settings were changed.</returns>
        public bool UseServerOf(string creaturePath)
        {
            if (Path.GetExtension(creaturePath).Equals(".ini", StringComparison.OrdinalIgnoreCase)) return false;
            if (ImportExportGun.LoadCreatureFile(creaturePath, out _, out var hash) == null || !IsNew(hash) || hash.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            var server = new[] { ".json", ".sav" }.Select(e => Path.Combine(Path.GetDirectoryName(creaturePath)!, "Servers", hash + e)).Where(File.Exists)
                .Select(p => ImportExportGun.ReadServerMultipliers(p, out _)).FirstOrDefault(s => s != null);
            return server != null && Use(server, hash);
        }

        /// <summary>
        /// Uses settings that were received from the game.
        /// </summary>
        /// <returns>True if the settings were changed.</returns>
        public bool UseExported(string json, string hash) => IsNew(hash) && ImportExportGun.ReadServerMultipliersFromJson(json, null, out _, Ark.Asa) is { } server && Use(server, hash);

        private bool IsNew(string hash) => !string.IsNullOrEmpty(hash) && hash != _library.Current.ServerMultipliersHash;

        private bool Use(ExportGunServerFile server, string hash)
        {
            // settings of the other game don't fit to the species of the library
            if (!string.IsNullOrEmpty(server.Game) && !string.IsNullOrEmpty(_library.Current.Game) && !server.Game.Equals(_library.Current.Game, StringComparison.OrdinalIgnoreCase)) return false;
            var multipliers = _library.Current.serverMultipliers.Copy(true);
            if (!ImportExportGun.SetServerMultipliers(multipliers, server)) return false;
            _library.UpdateServer(l =>
            {
                l.serverMultipliers = multipliers;
                if (server.MaxWildLevel > 0) l.maxWildLevel = (int)Math.Ceiling(server.MaxWildLevel);
                l.maxServerLevel = server.DestroyTamesOverLevelClamp;
            }, hash);
            return true;
        }

        /// <returns>Number of found settings, 0 if nothing was changed.</returns>
        public int Read(string text)
        {
            var values = Parse(text);
            var multipliers = GameData.OfficialMultipliers.Copy(true);
            // these are not in the files of the game, or their default is different from the official servers
            multipliers.SinglePlayerSettings = false;
            var found = 0;

            for (var s = 0; s < Stats.StatsCount; s++)
                foreach (var (name, index) in StatMultipliers)
                    if (Number($"{name}[{s}]") is { } value)
                        multipliers.statMultipliers[s][index] = value == 0 ? 1 : value;
            // the game ignores the value for the torpor of wild creatures
            multipliers.statMultipliers[Stats.Torpidity][ServerMultipliers.IndexLevelWild] = 1;

            foreach (var (name, _, set) in Multipliers)
                if (Number(name) is { } value) set(multipliers, value);

            if (Switch("bUseSingleplayerSettings") is { } single) multipliers.SinglePlayerSettings = single;
            if (Switch("bAllowSpeedLeveling") is { } speed) multipliers.AllowSpeedLeveling = speed;
            if (Switch("bAllowFlyerSpeedLeveling") is { } flyer) multipliers.AllowFlyerSpeedLeveling = flyer;

            var maxServerLevel = (int?)Number("DestroyTamesOverLevelClamp") ?? 0;
            var maxDomLevel = MaxDomLevel(text) ?? (int?)Number("ASBMaxDomLevels_Dinos");
            var maxWildLevel = MaxWildLevel() ?? (int?)Number("ASBMaxWildLevels_Dinos");
            var levelStep = (int?)Number("ASBExtractorWildLevelSteps");
            var highImprinting = Switch("ASBAllowHyperImprinting");
            if (found == 0) return 0;

            _library.UpdateServer(l =>
            {
                l.serverMultipliers = multipliers;
                l.maxServerLevel = maxServerLevel;
                if (maxDomLevel is { } dom) l.maxDomLevel = dom;
                if (maxWildLevel is { } wild) l.maxWildLevel = wild;
                if (levelStep is { } step) (l.considerWildLevelSteps, l.wildLevelStep) = (step > 1, step);
                if (highImprinting is { } high) l.allowMoreThanHundredImprinting = high;
            });
            return found;

            double? Number(string name)
            {
                if (!values.TryGetValue(name, out var valueText) || !double.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return null;
                found++;
                return value;
            }

            bool? Switch(string name)
            {
                if (!values.TryGetValue(name, out var valueText) || !bool.TryParse(valueText, out var value)) return null;
                found++;
                return value;
            }

            int? MaxWildLevel()
            {
                double? difficulty = Switch("MaxDifficulty") == true ? OfficialDifficulty
                    : Number("OverrideOfficialDifficulty") is > 0 and { } official ? official
                    : Number("DifficultyOffset") is > 0 and { } offset ? offset * (OfficialDifficulty - 0.5) + 0.5
                    : null;
                return (int?)(difficulty * LevelsPerDifficulty);
            }
        }

        /// <summary>
        /// Uses the multipliers of an event. All others are not changed, because the files only have the ones that differ.
        /// </summary>
        /// <returns>Number of found multipliers, 0 if nothing was changed.</returns>
        public int ReadEvent(string text)
        {
            var values = Parse(text);
            var found = Multipliers.Where(m => EventMultipliers.Contains(m.name))
                .Select(m => (m.set, isNumber: double.TryParse(values.GetValueOrDefault(m.name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value), value))
                .Where(m => m.isNumber && m.value > 0).ToArray();
            if (found.Length == 0) return 0;
            _library.UpdateServer(l =>
            {
                l.serverMultipliersEvents ??= l.serverMultipliers.Copy(false);
                foreach (var (set, _, value) in found) set(l.serverMultipliersEvents, value);
            }, _library.Current.ServerMultipliersHash);
            return found.Length;
        }

        public string Write()
        {
            var library = _library.Current;
            var multipliers = library.serverMultipliers;
            var text = new StringBuilder();
            for (var s = 0; s < Stats.StatsCount; s++)
                foreach (var (name, index) in StatMultipliers)
                    Add($"{name}[{s}]", multipliers.statMultipliers[s][index]);
            foreach (var (name, get, _) in Multipliers) Add(name, get(multipliers));
            Add("bUseSingleplayerSettings", multipliers.SinglePlayerSettings ? "true" : "false");
            Add("bAllowSpeedLeveling", multipliers.AllowSpeedLeveling ? "true" : "false");
            Add("bAllowFlyerSpeedLeveling", multipliers.AllowFlyerSpeedLeveling ? "true" : "false");
            Add("DestroyTamesOverLevelClamp", library.maxServerLevel);
            Add("ASBMaxWildLevels_Dinos", library.maxWildLevel);
            Add("ASBMaxDomLevels_Dinos", library.maxDomLevel);
            Add("ASBMaxGraphLevels", library.maxChartLevel);
            Add("ASBExtractorWildLevelSteps", library.considerWildLevelSteps ? library.wildLevelStep : 1);
            Add("ASBAllowHyperImprinting", library.allowMoreThanHundredImprinting ? "true" : "false");
            return text.ToString();

            void Add(string name, object value) => text.AppendLine(FormattableString.Invariant($"{name} = {value}"));
        }

        /// <summary>
        /// Lines "name = value", without comments. The last value is used, like in the game.
        /// </summary>
        private static Dictionary<string, string> Parse(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(text ?? string.Empty, @"^[ \t]*([\w\[\]]+)[ \t]*=[ \t]*([^\r\n;]*)", RegexOptions.Multiline))
                values[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            return values;
        }

        /// <summary>
        /// The first list of experience points is for the player, the second one for creatures.
        /// </summary>
        private static int? MaxDomLevel(string text)
        {
            var lists = Regex.Matches(text ?? string.Empty, @"^[ \t]*LevelExperienceRampOverrides[ \t]*=[ \t]*\(([^\r\n]*)", RegexOptions.Multiline);
            return lists.Count < 2 ? null : Regex.Matches(lists[1].Groups[1].Value, "ExperiencePointsForLevel").Count + 1;
        }
    }
}
