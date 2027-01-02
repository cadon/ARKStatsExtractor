using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.testCases;
using ARKBreedingStats.values;
using ASB.Infrastructure;

namespace ASB.Application
{
    public enum ExtractionTestState { Passed, NoResult, WrongLevels, UnknownSpecies }

    /// <param name="Stat">First stat without the expected levels, -1 if there is none.</param>
    /// <param name="AdditionalResults">Possible levels besides the correct ones.</param>
    public sealed record ExtractionTestResult(ExtractionTestState State, TimeSpan Duration, int Stat = -1, int AdditionalResults = 0);

    /// <summary>
    /// Checks if the known levels of creatures are found by the extraction. The files are the ones of the original application.
    /// </summary>
    public sealed class ExtractionTestService
    {
        private readonly GameData _gameData;
        private readonly LibraryService _library;
        private readonly ExtractionService _extraction;

        public ExtractionTestService(GameData gameData, LibraryService library, ExtractionService extraction)
        {
            _gameData = gameData;
            _library = library;
            _extraction = extraction;
        }

        /// <exception cref="InvalidDataException"></exception>
        public List<ExtractionTestCase> Read(string path)
        {
            try
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
                var cases = (new XmlSerializer(typeof(ExtractionTestCases)).Deserialize(reader) as ExtractionTestCases)?.testCases ?? new();
                return cases.Where(c => c?.statValues?.Length == Stats.StatsCount && c.levelsWild?.Length == Stats.StatsCount && c.levelsDom?.Length == Stats.StatsCount && c.serverMultipliers != null).ToList();
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or XmlException)
            {
                throw new InvalidDataException(ex.Message, ex);
            }
        }

        public void Write(string path, IEnumerable<ExtractionTestCase> cases)
        {
            using var stream = File.Create(path);
            new XmlSerializer(typeof(ExtractionTestCases)).Serialize(stream, new ExtractionTestCases { testCases = cases.ToList() });
        }

        /// <summary>
        /// The values the game would display for this creature with the multipliers of the library.
        /// </summary>
        public ExtractionTestCase CaseOf(Creature creature, string name)
        {
            var library = _library.Current;
            var tamed = creature.isDomesticated || creature.isBred;
            return new ExtractionTestCase
            {
                testName = name,
                Species = creature.Species,
                bred = creature.isBred,
                postTamed = tamed,
                tamingEff = creature.isBred ? 1 : tamed ? creature.tamingEff : -3,
                imprintingBonus = creature.isBred ? creature.imprintingBonus : 0,
                levelsWild = creature.levelsWild.Select(l => Math.Max(0, l)).ToArray(),
                levelsDom = creature.levelsDom?.ToArray() ?? new int[Stats.StatsCount],
                levelsMut = creature.levelsMutated?.ToArray() ?? new int[Stats.StatsCount],
                statValues = Enumerable.Range(0, Stats.StatsCount).Select(s => StatValueCalculation.CalculateValue(creature.Species, s, Math.Max(0, creature.levelsWild[s]), creature.levelsMutated?[s] ?? 0,
                    creature.levelsDom?[s] ?? 0, tamed, creature.isBred ? 1 : Math.Max(0, creature.tamingEff), creature.isBred ? creature.imprintingBonus : 0)).ToArray(),
                serverMultipliers = library.serverMultipliers.Copy(true),
                AtlasSettings = library.serverMultipliers.AtlasSettings,
                maxWildLevel = library.maxWildLevel,
                allowMoreThanHundredPercentImprinting = library.allowMoreThanHundredImprinting,
                ModIDs = library.Game == Ark.Asa ? library.modIDs.Append(Ark.Asa).Distinct().ToList() : library.modIDs.ToList()
            };
        }

        /// <summary>
        /// Runs the tests with their own multipliers and mods, then uses the ones of the library again.
        /// </summary>
        public IReadOnlyList<ExtractionTestResult> Run(IReadOnlyList<ExtractionTestCase> cases)
        {
            var results = new ExtractionTestResult[cases.Count];
            try
            {
                foreach (var group in cases.Select((test, i) => (test, i)).GroupBy(c => string.Join(",", (c.test.ModIDs ?? new()).Order())))
                {
                    var first = true;
                    foreach (var (test, i) in group)
                    {
                        var library = LibraryOf(test);
                        CreatureCollection.CurrentCreatureCollection = library;
                        // loading the mods takes some time, the multipliers don't
                        if (first) _gameData.Load(library);
                        else _gameData.ApplyServer(library, false);
                        first = false;
                        results[i] = Run(test, library);
                    }
                }
            }
            finally
            {
                CreatureCollection.CurrentCreatureCollection = _library.Current;
                _library.ReloadGameData();
            }
            return results;
        }

        private static CreatureCollection LibraryOf(ExtractionTestCase test)
        {
            var mods = test.ModIDs ?? new();
            var isAsa = mods.Contains(Ark.Asa) || test.speciesBlueprintPath?.StartsWith("/Game/ASA/", StringComparison.Ordinal) == true;
            var server = test.serverMultipliers.Copy(true);
            server.AtlasSettings |= test.AtlasSettings;
            var library = new CreatureCollection
            {
                creatures = new List<Creature>(),
                modIDs = mods.Where(id => id != Ark.Asa).ToList(),
                Game = isAsa ? Ark.Asa : Ark.Ase,
                serverMultipliers = server,
                allowMoreThanHundredImprinting = test.allowMoreThanHundredPercentImprinting
            };
            if (test.maxWildLevel > 0) library.maxWildLevel = test.maxWildLevel;
            return library;
        }

        private ExtractionTestResult Run(ExtractionTestCase test, CreatureCollection library)
        {
            var species = Values.V.SpeciesByBlueprint(test.speciesBlueprintPath);
            if (species == null) return new(ExtractionTestState.UnknownSpecies, TimeSpan.Zero);
            var watch = Stopwatch.StartNew();
            var outcome = _extraction.Extract(new ExtractionRequest
            {
                Species = species,
                Origin = test.bred ? CreatureOrigin.Bred : test.postTamed ? CreatureOrigin.Tamed : CreatureOrigin.Wild,
                Level = test.totalLevel,
                StatValues = test.statValues,
                Imprinting = test.imprintingBonus,
                DomLevelsLockedToZero = new bool[Stats.StatsCount]
            }, library);
            watch.Stop();
            if (!outcome.Success) return new(ExtractionTestState.NoResult, watch.Elapsed);

            var additional = Enumerable.Range(0, Stats.StatsCount).Sum(s => Math.Max(0, outcome.ResultsOf(s).Count - 1));
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                // the extraction only knows the sum of wild levels and mutations
                var expected = test.levelsWild[s] + (s == Stats.Torpidity ? 0 : test.levelsMut?.ElementAtOrDefault(s) ?? 0);
                var found = outcome.ResultsOf(s).Any(r => r.LevelWild == -1 || s == Stats.SpeedMultiplier && r.LevelWild == 0
                                                          || r.LevelWild == expected && r.LevelDom == test.levelsDom[s] && (r.Te.Max == -1 || r.Te.Includes(test.tamingEff)));
                if (!found) return new(ExtractionTestState.WrongLevels, watch.Elapsed, s, additional);
            }
            return new(ExtractionTestState.Passed, watch.Elapsed, -1, additional);
        }
    }
}
