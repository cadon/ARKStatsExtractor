using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.species;
using Newtonsoft.Json;

namespace ASB.Application
{
    /// <summary>
    /// Values of species changed by the user, for servers or mods that use other ones. They are saved in the library, like in the original application.
    /// </summary>
    public sealed class StatOverrideService
    {
        /// <summary>
        /// Base, wild level, dom level, taming add, taming affinity.
        /// </summary>
        public const int ValuesPerStat = 5;

        private readonly LibraryService _library;

        public StatOverrideService(LibraryService library) => _library = library;

        public IReadOnlyCollection<string> ChangedSpecies => _library.Current.CustomSpeciesStats?.Keys ?? (IReadOnlyCollection<string>)Array.Empty<string>();

        /// <returns>A copy with a row for each stat and one for the effect of the imprinting. Values that are not changed are null.</returns>
        public double?[][] Of(Species species)
        {
            var saved = _library.Current.CustomSpeciesStats?.GetValueOrDefault(species.blueprintPath);
            return Enumerable.Range(0, Stats.StatsCount + 1).Select(row =>
            {
                var values = saved?.ElementAtOrDefault(row);
                return Enumerable.Range(0, row == Stats.StatsCount ? Stats.StatsCount : ValuesPerStat).Select(i => values?.ElementAtOrDefault(i)).ToArray();
            }).ToArray();
        }

        /// <param name="values">See <see cref="Of"/>.</param>
        public void Set(Species species, double?[][] values)
        {
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                var raw = species.fullStatsRaw[s];
                for (var i = 0; i < ValuesPerStat; i++)
                    if (values[s][i] == (raw?.ElementAtOrDefault(i) ?? 0)) values[s][i] = null;
                if (values[Stats.StatsCount][s] == species.StatImprintingMultipliersDefault[s]) values[Stats.StatsCount][s] = null;
            }
            // the original application expects null instead of rows without values
            var rows = values.Select(row => row.Any(v => v != null) ? row : null).ToArray();
            Replace(all =>
            {
                if (rows.All(r => r == null)) all.Remove(species.blueprintPath);
                else all[species.blueprintPath] = rows;
            });
        }

        /// <summary>
        /// Reads a file with changed values, e.g. saved by the original application. The ones of species that are not in the file are kept.
        /// </summary>
        /// <returns>Number of species.</returns>
        /// <exception cref="InvalidDataException"></exception>
        public int Read(string path)
        {
            try
            {
                var file = JsonConvert.DeserializeObject<Dictionary<string, double?[][]>>(File.ReadAllText(path));
                if (file == null || file.Any(f => f.Value == null || f.Value.Length is not (Stats.StatsCount or Stats.StatsCount + 1)
                                                  || f.Value.Take(Stats.StatsCount).Any(r => r != null && r.Length != ValuesPerStat)
                                                  || f.Value.ElementAtOrDefault(Stats.StatsCount) is { } imprinting && imprinting.Length != Stats.StatsCount))
                    throw new InvalidDataException("The file doesn't contain changed stats.");
                Replace(all =>
                {
                    foreach (var (blueprint, values) in file) all[blueprint] = values;
                });
                return file.Count;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException(ex.Message, ex);
            }
        }

        public void Write(string path) => File.WriteAllText(path, JsonConvert.SerializeObject(_library.Current.CustomSpeciesStats ?? new()));

        /// <summary>
        /// Current state to undo a change.
        /// </summary>
        public Action Snapshot()
        {
            var before = _library.Current.CustomSpeciesStats?.ToDictionary(p => p.Key, p => p.Value);
            return () => _library.UpdateServer(l => l.CustomSpeciesStats = before);
        }

        private void Replace(Action<Dictionary<string, double?[][]>> change) => _library.UpdateServer(l =>
        {
            var all = l.CustomSpeciesStats?.ToDictionary(p => p.Key, p => p.Value) ?? new();
            change(all);
            l.CustomSpeciesStats = all.Count == 0 ? null : all;
        });
    }
}
