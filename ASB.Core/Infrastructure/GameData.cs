using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.mods;
using ARKBreedingStats.Traits;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ARKBreedingStats.Properties;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Species, colors and foods of the game. The original classes keep them in static properties, i.e. only one library can be used at a time.
    /// </summary>
    public sealed class GameData
    {
        private bool _loaded;

        /// <summary>
        /// Species of before must not be used anymore.
        /// </summary>
        public event Action Loaded;

        public IReadOnlyList<Species> Species => Values.V.Species;

        /// <summary>
        /// Version of the values, the ones of Survival Ascended are in a separate file.
        /// </summary>
        public string Version(bool isAsa) => isAsa && Values.V.modsManifest.ModsById.TryGetValue(Ark.Asa, out var info) ? info.Version?.ToString() : Values.V.Version?.ToString();

        /// <summary>
        /// Mods with available values.
        /// </summary>
        public IReadOnlyList<ModInfo> AvailableMods => Values.V.modsManifest?.ModsByFiles.Values
            .Where(m => m.Mod != null && !string.IsNullOrEmpty(m.Mod.Id) && !m.Mod.IsExpansion && m.Mod.Id != Ark.Asa)
            .OrderBy(m => m.Mod.Title).ToArray() ?? Array.Empty<ModInfo>();

        /// <summary>
        /// Loads the values of the game and the mods the library uses, then applies its multipliers.
        /// </summary>
        /// <returns>Ids of the mods without available values. Creatures of these mods cannot be displayed completely.</returns>
        public IReadOnlyList<string> Load(CreatureCollection library)
        {
            LoadBaseValues();

            library.modIDs = (library.modIDs ?? new List<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            var files = new List<string>();
            var missing = new List<string>();
            foreach (var id in library.modIDs)
            {
                if (Values.V.modsManifest.ModsById.TryGetValue(id, out var info) && info.Mod?.FileName is { } file && File.Exists(FileService.GetJsonPath(FileService.ValuesFolder, file)))
                    files.Add(file);
                else
                    missing.Add(id);
            }

            var requestedIds = library.modIDs;
            var mods = new List<Mod>();
            if (files.Count > 0 && !Values.V.LoadModValues(files, true, out mods, out var results))
                throw new InvalidDataException(results);
            library.ModList = mods;
            // keep the ids of unknown mods, otherwise they would be lost when saving
            library.modIDs = requestedIds;

            library.serverMultipliers ??= Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official);
            ApplyServer(library, false);
            Loaded?.Invoke();
            return missing;
        }

        /// <summary>
        /// Call after the files with the values were changed, then load the library again.
        /// </summary>
        public void Reset() => _loaded = false;

        /// <summary>
        /// Call after the multipliers of the server were changed.
        /// </summary>
        public void ApplyServer(CreatureCollection library, bool eventMultipliers) => Values.V.ApplyMultipliers(library, eventMultipliers);

        public static ServerMultipliers OfficialMultipliers => Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official);

        private void LoadBaseValues()
        {
            if (!_loaded)
            {
                var manifest = ModsManifest.TryLoadModManifestFile().GetAwaiter().GetResult();
                manifest.Initialize();
                Values.V.SetModsManifest(manifest);
                TraitDefinition.LoadTraitDefinitions();
            }
            if (Values.V.LoadValues(true, out var error, out _) == null) throw new InvalidDataException(error);
            _loaded = true;
        }
    }
}
