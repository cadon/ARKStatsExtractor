using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats.miscClasses;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// The calculation without any user interface.
    /// </summary>
    [TestClass]
    public class ExtractionReferenceTests
    {
        private static Extraction Extract(TestCreature c, double imprintingScale, bool highPrecision = true, bool mutagen = false, Troodonism.AffectedStats troodonism = Troodonism.AffectedStats.None)
        {
            var extraction = new Extraction();
            extraction.ExtractLevels(c.Species, c.Level, c.Values, new bool[Stats.StatsCount], new MinMaxDouble(0, 1), c.Tamed, c.Bred,
                c.Imprinting, true, false, imprintingScale, false, 5, highPrecision, mutagen, out _, troodonism);
            return extraction;
        }

        private static string Describe(IEnumerable<StatResult> results)
        {
            var list = results.ToArray();
            string One(StatResult r) => $"{r.LevelWild}.{r.LevelMut}.{r.LevelDom}{(r.Te.Max < 0 ? null : $"@{r.Te.Mean:0.000}")}".Replace(',', '.');
            // all results influence the checksum, the first ones make a difference understandable
            return list.Length <= 3 ? string.Join("/", list.Select(One))
                : $"{string.Join("/", list.Take(2).Select(One))}/..{list.Length}#{TestGame.Seed(list.Select(One).Cast<object>().ToArray()):x}";
        }

        private static bool Contains(Extraction extraction, TestCreature c) =>
            Enumerable.Range(0, Stats.StatsCount).All(s => c.Species.stats[s] == null || c.Species.stats[s].IncPerWildLevel == 0
                || extraction.Results[s].Any(r => r.LevelWild + r.LevelMut == c.Wild[s] + c.Mutated[s] && r.LevelDom == c.Dom[s]));

        [TestMethod]
        public void Extraction_MatchesReference()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
            {
                var collection = TestGame.Load(game);
                foreach (var server in TestGame.Servers)
                {
                    TestGame.SetServer(collection, server);
                    foreach (var species in TestGame.AvailableSampleSpecies())
                        foreach (var origin in TestGame.Origins)
                            foreach (var highPrecision in new[] { true, false })
                            {
                                var c = TestGame.Create(species, origin, game, TestGame.Seed(species.blueprintPath, origin));
                                if (!highPrecision) c.CalculateValues(true);
                                var e = Extract(c, collection.serverMultipliers.BabyImprintingStatScaleMultiplier, highPrecision);
                                var raw = string.Join(" ", e.Results.Select(Describe));
                                var filtered = e.SetStatLevelBoundsAndFilter(out var issue);
                                lines.Add($"{game} {server} {species.name} {origin} {(highPrecision ? "file" : "typed")} level {c.Level} values {TestGame.Format(c.Values)} imprinting {TestGame.Format(e.ImprintingBonus)} | {raw} | {filtered} {issue} {string.Join(" ", e.Results.Select(r => r.Count))}");
                            }
                }
            }
            ReferenceFile.Verify("extraction.txt", lines);
        }

        /// <summary>
        /// Independent of the recorded results: the levels a creature was created with have to be found.
        /// The few creatures the extraction cannot solve are listed in the reference file.
        /// </summary>
        [TestMethod, Timeout(60000)]
        public void Extraction_FindsTheLevelsOfAllSpecies()
        {
            var unsolved = new List<string>();
            foreach (var game in TestGame.Games)
            {
                TestGame.Load(game);
                var count = 0;
                foreach (var species in Values.V.Species.Where(s => s.IsDomesticable && s.stats?[Stats.Torpidity]?.IncPerWildLevel > 0))
                    foreach (var origin in TestGame.Origins)
                    {
                        var c = TestGame.Create(species, origin, game, TestGame.Seed(species.blueprintPath, origin));
                        count++;
                        if (!Contains(Extract(c, 1), c)) unsolved.Add($"{game} {origin} {species.blueprintPath}");
                    }
                Assert.IsTrue(count > 2000, $"only {count} creatures");
            }
            // the order of the species depends on the language of the system
            unsolved.Sort(StringComparer.Ordinal);
            ReferenceFile.Verify("extraction-unsolved.txt", unsolved);
        }

        [TestMethod]
        public void Extraction_MutagenAndTroodonism_MatchReference()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
            {
                TestGame.Load(game);
                var rex = Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]);
                foreach (var origin in new[] { "tamed", "bred" })
                {
                    var c = TestGame.Create(rex, origin, game, TestGame.Seed("mutagen", origin));
                    var perStat = origin == "bred" ? Ark.MutagenLevelUpsBred : Ark.MutagenLevelUpsNonBred;
                    foreach (var s in Ark.StatIndicesAffectedByMutagen)
                    {
                        c.Wild[s] += perStat;
                        c.Wild[Stats.Torpidity] += perStat;
                    }
                    c.CalculateValues();
                    var e = Extract(c, 1, mutagen: true);
                    Assert.IsTrue(Contains(e, c), $"mutagen {game} {origin}");
                    lines.Add($"{game} mutagen {origin} level {c.Level} | {string.Join(" ", e.Results.Select(Describe))}");
                }

                var troodon = Values.V.SpeciesByBlueprint("/Game/PrimalEarth/Dinos/Troodon/Troodon_Character_BP.Troodon_Character_BP");
                foreach (var (origin, affected) in new[] { ("wild", Troodonism.AffectedStats.WildCombination), ("tamed", Troodonism.AffectedStats.UncryoCombination) })
                {
                    var c = TestGame.Create(troodon, origin, game, TestGame.Seed("troodonism", origin));
                    c.CalculateTroodonismValues(affected);
                    var e = Extract(c, 1, troodonism: affected);
                    Assert.IsTrue(Contains(e, c), $"troodonism {game} {origin}");
                    var calculated = StatValueCalculation.CalculateValue(troodon, Stats.Health, 1, 0, 0, false, useTroodonismStats: affected);
                    lines.Add($"{game} troodonism {origin} level {c.Level} calculated health {TestGame.Format(calculated)} | {string.Join(" ", e.Results.Select(Describe))}");
                }
            }
            ReferenceFile.Verify("extraction-special.txt", lines);
        }
    }
}
