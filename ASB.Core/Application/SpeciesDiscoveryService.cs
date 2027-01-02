using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.multiplierTesting;
using ARKBreedingStats.species;
using Newtonsoft.Json;

namespace ASB.Application
{
    /// <param name="Values">Same format as <see cref="StatOverrideService.Of"/>.</param>
    /// <param name="Messages">Which creatures are missing to determine everything, in English.</param>
    public sealed record DiscoveredSpecies(string Blueprint, double?[][] Values, double TamedHealth, string Messages, string Json);

    /// <summary>
    /// Determines the values of an unknown species from several creatures exported with the mod Export Gun.
    /// </summary>
    public sealed class SpeciesDiscoveryService
    {
        private readonly LibraryService _library;

        public SpeciesDiscoveryService(LibraryService library) => _library = library;

        /// <returns>Null if there are not enough creatures.</returns>
        public DiscoveredSpecies Discover(IEnumerable<string> paths, out string problem)
        {
            problem = null;
            var files = paths.Select(p => ImportExportGun.LoadCreatureFile(p, out _, out _)).Where(f => f?.Stats?.Length == Stats.StatsCount).ToArray();
            if (!SpeciesStatsExtractor.ExtractStatValues(files, _library.Current.serverMultipliers, out var species, out var messages, out _))
            {
                problem = messages;
                return null;
            }

            var values = species.fullStatsRaw.Select(row => (row ?? new double[StatOverrideService.ValuesPerStat]).Select(v => (double?)v).ToArray())
                .Append(species.StatImprintMultipliers.Select(v => (double?)v).ToArray()).ToArray();
            var json = JsonConvert.SerializeObject(new
            {
                blueprintPath = species.blueprintPath,
                fullStatsRaw = species.fullStatsRaw,
                species.TamedBaseHealthMultiplier,
                statImprintMult = species.StatImprintMultipliersRaw
            }, Formatting.Indented, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
            return new DiscoveredSpecies(species.blueprintPath, values, species.TamedBaseHealthMultiplier ?? 1, messages, json);
        }
    }
}
