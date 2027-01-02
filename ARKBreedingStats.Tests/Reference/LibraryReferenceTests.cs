using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ARKBreedingStats.Tests.Reference
{
    [TestClass]
    public class LibraryReferenceTests
    {
        private const string ModFile = "999999-ReferenceTest.json";
        private const string ModSpecies = "/Game/Mods/ReferenceTest/Test_Character_BP.Test_Character_BP";

        private static CreatureCollection CreateLibrary(string game, int creaturesPerSpecies, int speciesCount = 5)
        {
            var library = TestGame.Load(game);
            var id = 0;
            foreach (var species in TestGame.AvailableSampleSpecies().Take(speciesCount))
                for (var i = 0; i < creaturesPerSpecies; i++)
                {
                    var origin = i % 4 == 0 ? "tamed" : "bred";
                    var creature = TestGame.Create(species, origin, game, TestGame.Seed(species.blueprintPath, i))
                        .ToCreature($"{species.name} {i:000}", i % 2 == 0 ? Sex.Female : Sex.Male, new Guid(++id, 0, 0, new byte[8]));
                    creature.colors = new byte[] { (byte)(i % 50 + 1), 0, 3, 4, 5, 6 };
                    creature.mutationsMaternal = i % 5;
                    creature.note = i % 7 == 0 ? "note é \"quoted\"" : null;
                    creature.server = "Test server";
                    creature.domesticatedAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                    creature.addedToLibrary = new DateTime(2025, 2, 3, 4, 5, 6, DateTimeKind.Utc);
                    if (i > 3 && origin == "bred")
                    {
                        creature.motherGuid = new Guid(id - i + 1, 0, 0, new byte[8]);
                        creature.fatherGuid = new Guid(id - i + 2, 0, 0, new byte[8]);
                    }
                    creature.RecalculateCreatureValues(null);
                    library.creatures.Add(creature);
                }
            library.timerListEntries.Add(new TimerListEntry { name = "egg", group = "group", time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            return library;
        }

        /// <summary>
        /// Same serialization as in Form1.SaveCollectionToFileName.
        /// </summary>
        private static string Save(CreatureCollection library)
        {
            using var writer = new StringWriter { NewLine = "\n" };
            new JsonSerializer { Formatting = Formatting.Indented, DateTimeZoneHandling = DateTimeZoneHandling.Utc }.Serialize(writer, library);
            return writer.ToString();
        }

        private static CreatureCollection Open(string json)
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, json);
                Assert.IsTrue(FileService.LoadJsonFile(path, out CreatureCollection library, out var error), error);
                CreatureCollection.CurrentCreatureCollection = library;
                Values.V.ApplyMultipliers(library);
                foreach (var c in library.creatures)
                {
                    c.Species = Values.V.SpeciesByBlueprint(c.speciesBlueprint);
                    c.RecalculateCreatureValues(library.getWildLevelStep());
                }
                return library;
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string DescribeValues(Creature c) => $"{c.guid} {c.Level} {TestGame.Format(c.valuesBreeding)} | {TestGame.Format(c.valuesCurrent)}";

        /// <summary>
        /// A library file saved by the original application has to be readable and must not lose anything when saved again.
        /// </summary>
        [DataTestMethod]
        [DataRow("ASE")]
        [DataRow("ASA")]
        public void SavedLibrary_OpensAndSavesUnchanged(string game)
        {
            var fileName = $"library-{game}.asb";
            var created = CreateLibrary(game, 8);
            ReferenceFile.Verify(fileName, Save(created).Split('\n'));

            TestGame.Load(game);
            var json = File.ReadAllText(ReferenceFile.PathOf(fileName)).Replace("\r\n", "\n").TrimEnd('\n');
            var opened = Open(json);
            Assert.AreEqual(json, Save(opened));
            CollectionAssert.AreEqual(created.creatures.Select(DescribeValues).ToArray(), opened.creatures.Select(DescribeValues).ToArray());
        }

        [TestMethod, Timeout(60000)]
        public void LargeLibrary_OpensAndSavesUnchanged()
        {
            var json = Save(CreateLibrary(Ark.Asa, 1000));
            var opened = Open(json);
            Assert.AreEqual(5000, opened.creatures.Count);
            Assert.AreEqual(json, Save(opened));
        }

        [TestMethod]
        public void LibraryWithMod_KeepsTheModSpecies()
        {
            var modPath = FileService.GetJsonPath(FileService.ValuesFolder, ModFile);
            File.WriteAllText(modPath, "{\"version\":\"1.0.0\",\"format\":\"1.16-mod-remap\",\"mod\":{\"id\":\"999999\",\"tag\":\"ReferenceTest\",\"title\":\"Reference test\"},"
                + "\"species\":[{\"name\":\"Test creature\",\"blueprintPath\":\"" + ModSpecies + "\",\"fullStatsRaw\":[[500,0.2,0.27,0.5,0],[200,0.1,0.1,0,0],[300,0.06,0,0.5,0],[150,0.1,0.1,0,0],[2000,0.1,0.1,0,0.15],null,null,[300,0.02,0.04,0,0],[1,0.05,0.1,0.5,0.4],[1,0,0.01,0,0],null,null]}]}");
            try
            {
                var library = TestGame.Load(Ark.Asa, "official", ModFile);
                Assert.AreEqual(2, library.ModList.Count, "ASA and the mod");
                var species = Values.V.SpeciesByBlueprint(ModSpecies);
                Assert.IsNotNull(species);
                library.creatures.Add(TestGame.Create(species, "bred", Ark.Asa, 3).ToCreature("Mod creature", Sex.Female, new Guid(1, 0, 0, new byte[8])));
                library.creatures[0].RecalculateCreatureValues(null);
                library.UpdateModList();
                var json = Save(library);

                // when opening a library the application only knows the mods from the file
                TestGame.Load(Ark.Ase);
                Assert.IsNull(Values.V.SpeciesByBlueprint(ModSpecies), "the mod has to be unloaded");
                var file = JsonConvert.DeserializeObject<CreatureCollection>(json);
                Assert.IsTrue(file.ModValueReloadNeeded);
                CollectionAssert.AreEqual(library.ModList.Select(m => m.Id).ToArray(), file.modIDs, "the mods and their order are saved");
                var mods = TestGame.Load(Ark.Asa, "official", ModFile).ModList;
                var opened = Open(json);
                opened.ModList = mods;

                Assert.IsFalse(opened.ModValueReloadNeeded);
                Assert.AreEqual(json, Save(opened));
                Assert.AreEqual(species.blueprintPath, opened.creatures.Single().Species.blueprintPath);
                Assert.AreEqual(DescribeValues(library.creatures.Single()), DescribeValues(opened.creatures.Single()));
            }
            finally
            {
                File.Delete(modPath);
            }
        }

        [TestMethod]
        public void Merge_AddsUpdatesAndRemoves()
        {
            var library = CreateLibrary(Ark.Asa, 8, 1);
            var updated = TestGame.Create(library.creatures[0].Species, "bred", Ark.Asa, 99).ToCreature("Renamed", Sex.Female, library.creatures[0].guid);
            var added = TestGame.Create(library.creatures[0].Species, "bred", Ark.Asa, 98).ToCreature("Added", Sex.Male, new Guid(100, 0, 0, new byte[8]));
            var removed = library.creatures[5].guid;

            Assert.IsTrue(library.MergeCreatureList(new[] { updated, added }, removeCreatures: new List<Guid> { removed }));

            ReferenceFile.Verify("library-merge.txt", library.creatures
                .Select(c => $"{c.guid} {c.name} {c.sex} wild {string.Join(",", c.levelsWild)} mut {string.Join(",", c.levelsMutated ?? new int[0])} dom {string.Join(",", c.levelsDom)}").ToArray());
        }

        [TestMethod]
        public void BreedingPairs_MatchReference()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
            {
                var library = CreateLibrary(game, 24, 4);
                foreach (var group in library.creatures.GroupBy(c => c.Species))
                {
                    var females = group.Where(c => c.sex == Sex.Female).ToArray();
                    var males = group.Where(c => c.sex == Sex.Male).ToArray();
                    foreach (var (weightName, weights) in new[] { ("equal", new double[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 }), ("weighted", new double[] { 3, 1, 0, -1, 0, 1, 1, 2, 4, 0, 1, 1 }) })
                    {
                        var best = new int[Stats.StatsCount];
                        BreedingScore.SetBestLevels(group, best, new int[Stats.StatsCount], weights);
                        lines.Add($"{game} {group.Key.name} {weightName} best {string.Join(",", best)}");
                        foreach (var mode in Enum.GetValues<BreedingScore.BreedingMode>())
                            foreach (var mutationLimit in new[] { -1, 1 })
                            {
                                var filtered = false;
                                var pairs = BreedingScore.CalculateBreedingScores(females, males, group.Key, new short[Stats.StatsCount], weights, best, mode,
                                    false, mutationLimit >= 0, mutationLimit, ref filtered, considerMutationLevels: game == Ark.Asa);
                                // the order as returned is the order shown to the user
                                string One(BreedingPair p) => $"{p.Mother.name[^3..]}+{p.Father.name[^3..]} {TestGame.Format(p.BreedingScore.Primary)}/{TestGame.Format(p.BreedingScore.Secondary)}/{TestGame.Format(p.BreedingScore.Tertiary)} {TestGame.Format(p.MutationProbability)}";
                                lines.Add($"{game} {group.Key.name} {weightName} {mode} limit {mutationLimit} filtered {filtered}: {pairs.Count} pairs #{TestGame.Seed(pairs.Select(One).Cast<object>().ToArray()):x} {string.Join(" ; ", pairs.Take(5).Select(One))}");
                            }
                    }
                }
            }
            ReferenceFile.Verify("breeding-pairs.txt", lines);
        }
    }
}
