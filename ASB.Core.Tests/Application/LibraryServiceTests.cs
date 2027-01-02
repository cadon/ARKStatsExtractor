using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.Tests.Reference;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class LibraryServiceTests
    {
        private string _folder;
        private LibraryService _service;
        private PreferencesStore _preferences;

        private string LibraryPath => Path.Combine(_folder, "library.asb");

        [TestInitialize]
        public void Initialize()
        {
            _folder = Directory.CreateTempSubdirectory("asb-tests-").FullName;
            _preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            _service = CreateService();
            _service.Create(LibraryPath, Ark.Asa);
        }

        [TestMethod]
        [DataRow("40+5", 40, 5)]
        [DataRow(" 4a0 , + -5.", 40, 5)]
        [DataRow("40+5+3", 40, 53)]
        [DataRow("40", 40, 0)]
        [DataRow("40+", 40, 0)]
        [DataRow("+5", 0, 5)]
        [DataRow("12345+6789", 123, 678)]
        public void LevelsAreReadWithMutations(string text, int wild, int mutated) => Assert.AreEqual(new SplitLevels(wild, mutated), SplitLevels.Parse(text));

        [TestMethod]
        [DataRow("")]
        [DataRow(null)]
        [DataRow("abc + ٣")]
        public void TextWithoutNumberIsNoLevel(string text) => Assert.IsNull(SplitLevels.Parse(text));

        [TestMethod]
        public void EditedLevelsAreAppliedAndCanBeUndone()
        {
            var creature = _service.Add(DummyCreatures.CreateCreature(Values.V.TryGetSpeciesByName("Rex", out var rex) ? rex : null));
            creature.levelsWild = creature.levelsWild.ToArray();
            (creature.levelsWild[Stats.Health], creature.levelsWild[Stats.Oxygen], creature.levelsMutated) = (47, -1, null);
            _service.Update(new[] { creature }, _ => { });
            var (wild, level, health) = (creature.levelsWild, creature.Level, creature.valuesBreeding[Stats.Health]);

            var edits = new LevelEdits();
            edits.Set(creature, Stats.Health, "45+2");
            edits.Set(creature, Stats.Stamina, "500");
            edits.Set(creature, Stats.Stamina, "x");
            edits.Set(creature, Stats.Oxygen, "");
            Assert.IsFalse(edits.IsChanged(creature, Stats.Stamina) || edits.IsChanged(creature, Stats.Oxygen));
            Assert.AreEqual(47, creature.levelsWild[Stats.Health], "not saved yet");
            _service.Update(edits.ChangedOf(_service.Creatures), edits.ApplyTo);
            Assert.AreEqual((45, 2, -1, level), (creature.levelsWild[Stats.Health], creature.levelsMutated[Stats.Health], creature.levelsWild[Stats.Oxygen], creature.Level));
            Assert.AreEqual(47, wild[Stats.Health], "the old levels are kept to undo it");

            edits.Set(creature, Stats.Health, "50+4");
            _service.Update(edits.ChangedOf(_service.Creatures), edits.ApplyTo);
            Assert.AreEqual(level + 7, creature.Level);
            Assert.IsTrue(creature.valuesBreeding[Stats.Health] > health);

            _service.Update(new[] { creature }, c => (c.levelsWild, c.levelsMutated) = (wild, null));
            Assert.AreEqual((level, health), (creature.Level, creature.valuesBreeding[Stats.Health]));
            edits.Set(creature, Stats.Health, "47");
            Assert.AreEqual(0, edits.ChangedOf(_service.Creatures).Length);
        }

        [TestCleanup]
        public void Cleanup()
        {
            _service.Dispose();
            Directory.Delete(_folder, true);
        }

        private LibraryService CreateService() => new(new GameData(), _preferences, new TopStatsService(_preferences.Current));

        private Creature Add(string name, Sex sex, int health, int weight, int melee, Creature mother = null, Creature father = null)
        {
            var rex = Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]);
            var wild = new int[Stats.StatsCount];
            wild[Stats.Health] = health;
            wild[Stats.Weight] = weight;
            wild[Stats.MeleeDamageMultiplier] = melee;
            wild[Stats.Torpidity] = wild.Sum();
            return _service.Add(new Creature(rex, name, sex: sex, levelsWild: wild, levelsMutated: new int[Stats.StatsCount], isBred: mother != null, tamingEff: 1)
            {
                guid = Guid.NewGuid(), Mother = mother, Father = father, colors = new byte[Ark.ColorRegionCount]
            });
        }

        [TestMethod]
        public void MutationLevelsAreSeparatedWhenTheParentsAreAddedLater()
        {
            var (motherId, fatherId, childId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            // grandchild, child, mother and father, i.e. in the worst order
            var grandchild = AddExported("Grandchild", Sex.Female, 44, 41, 27, Guid.NewGuid(), childId, Guid.Empty, 2);
            var child = AddExported("Child", Sex.Female, 42, 41, 27, childId, motherId, fatherId, 1);
            Assert.AreEqual((42, 0), (child.levelsWild[Stats.Health], child.levelsMutated[Stats.Health]), "not known yet");
            AddExported("Mother", Sex.Female, 40, 30, 20, motherId);
            Assert.AreEqual(0, child.levelsMutated.Sum(), "one parent is not enough");
            var father = AddExported("Father", Sex.Male, 30, 41, 27, fatherId);

            Assert.AreEqual((40, 2), (child.levelsWild[Stats.Health], child.levelsMutated[Stats.Health]));
            Assert.AreEqual(2, child.levelsMutated.Sum());
            Assert.AreEqual(1 + 42 + 41 + 27, child.Level, "the level is the same");
            Assert.AreEqual(0, grandchild.levelsMutated.Sum(), "its father is unknown");
            _service.SetParents(grandchild, child, father);
            Assert.AreEqual((40, 4), (grandchild.levelsWild[Stats.Health], grandchild.levelsMutated[Stats.Health]));

            // levels the user entered are not changed
            _service.Update(new[] { child }, c => { c.levelsWild[Stats.Health] = 38; c.levelsMutated[Stats.Health] = 4; });
            _service.SetParents(child, child.Mother, child.Father);
            Assert.AreEqual((38, 4), (child.levelsWild[Stats.Health], child.levelsMutated[Stats.Health]));
        }

        private Creature AddExported(string name, Sex sex, int health, int weight, int melee, Guid id, Guid mother = default, Guid father = default, int mutations = 0)
        {
            var levels = new int[Stats.StatsCount];
            (levels[Stats.Health], levels[Stats.Weight], levels[Stats.MeleeDamageMultiplier]) = (health, weight, melee);
            levels[Stats.Torpidity] = levels.Sum();
            return _service.Add(new Creature(Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]), name, tribe: "Mock tribe", sex: sex, levelsWild: levels,
                levelsMutated: new int[Stats.StatsCount], isBred: mother != Guid.Empty, tamingEff: 1)
            {
                guid = id, motherGuid = mother, fatherGuid = father, mutationsMaternal = mutations, colors = new byte[Ark.ColorRegionCount]
            });
        }

        [TestMethod]
        public async Task SavedLibrary_IsTheSameAfterLoading()
        {
            var mother = Add("Mother", Sex.Female, 40, 30, 20);
            var father = Add("Father", Sex.Male, 30, 41, 27);
            var child = Add("Child", Sex.Female, 40, 41, 27, mother, father);
            _service.Update(new[] { child }, c => { c.note = "Ação ü"; c.growingUntil = new DateTime(2099, 5, 4, 3, 2, 1, DateTimeKind.Local); });
            await _service.SaveAsync();
            Assert.AreEqual(SaveState.Saved, _service.SaveState, _service.SaveError?.ToString());

            using var other = CreateService();
            other.Open(LibraryPath);

            Assert.AreEqual(3, other.Creatures.Count);
            var loaded = other.Creatures.Single(c => c.name == "Child");
            Assert.AreEqual("Mother", loaded.Mother.name);
            Assert.AreEqual("Father", loaded.Father.name);
            Assert.AreEqual("Ação ü", loaded.note);
            Assert.AreEqual(new DateTime(2099, 5, 4, 3, 2, 1, DateTimeKind.Local), loaded.growingUntil);
            Assert.AreEqual(1, loaded.generation);
            CollectionAssert.AreEqual(child.levelsWild, loaded.levelsWild);
            CollectionAssert.AreEqual(child.valuesCurrent, loaded.valuesCurrent);
        }

        [TestMethod]
        public async Task UnknownInformation_IsKept()
        {
            var creature = Add("Rex", Sex.Female, 40, 30, 20);
            await _service.SaveAsync();
            var json = JObject.Parse(File.ReadAllText(LibraryPath));
            json["fromNewerVersion"] = new JObject { ["value"] = 5 };
            json["creatures"][0]["favorite"] = "yes";
            File.WriteAllText(LibraryPath, json.ToString());

            using (var other = CreateService())
            {
                other.Open(LibraryPath);
                other.Update(other.Creatures.ToArray(), c => c.name = "Renamed");
                await other.SaveAsync();
                Assert.AreEqual(SaveState.Saved, other.SaveState);
            }

            json = JObject.Parse(File.ReadAllText(LibraryPath));
            Assert.AreEqual(5, (int)json["fromNewerVersion"]["value"]);
            Assert.AreEqual("yes", (string)json["creatures"][0]["favorite"]);
            Assert.AreEqual("Renamed", (string)json["creatures"][0]["name"]);
            Assert.AreEqual(creature.guid.ToString(), (string)json["creatures"][0]["guid"]);
        }

        [TestMethod]
        public async Task FileChangedByOtherApplication_IsNotReplaced()
        {
            Add("Rex", Sex.Female, 40, 30, 20);
            await _service.SaveAsync();
            var changed = File.ReadAllText(LibraryPath) + " ";
            File.WriteAllText(LibraryPath, changed);

            Add("Rex 2", Sex.Male, 1, 2, 3);
            await _service.SaveAsync();

            Assert.AreEqual(SaveState.Failed, _service.SaveState);
            Assert.AreEqual(LibraryFileProblem.ChangedByOther, _service.SaveError.Problem);
            Assert.AreEqual(changed, File.ReadAllText(LibraryPath));

            await _service.SaveAsync(true);
            Assert.AreEqual(SaveState.Saved, _service.SaveState);
            Assert.IsTrue(_service.Backups().Any(b => File.ReadAllText(b.FullName) == changed), "The replaced file has to be available as a backup.");
        }

        [TestMethod]
        public void InvalidFiles_AreRejectedAndNotChanged()
        {
            var path = Path.Combine(_folder, "other.asb");
            foreach (var (content, problem) in new[]
                     {
                         ("", LibraryFileProblem.Empty), ("text", LibraryFileProblem.NotALibrary), ("{}", LibraryFileProblem.NotALibrary),
                         ("{\"FormatVersion\":\"1.13\",\"creatures\":[{", LibraryFileProblem.NotALibrary),
                         ("{\"FormatVersion\":\"99.0\",\"creatures\":[]}", LibraryFileProblem.NewerFormat)
                     })
            {
                File.WriteAllText(path, content);
                var before = _service.Current;
                var ex = Assert.ThrowsException<LibraryFileException>(() => _service.Open(path), content);
                Assert.AreEqual(problem, ex.Problem, content);
                Assert.AreSame(before, _service.Current);
                Assert.AreEqual(content, File.ReadAllText(path));
            }
        }

        [TestMethod]
        public async Task Backups_AreLimited()
        {
            _preferences.Current.BackupCount = 2;
            for (var i = 0; i < 4; i++)
            {
                Add("Rex " + i, Sex.Female, i, i, i);
                await _service.SaveAsync();
                using var other = CreateService(); // a new session always creates a backup
                other.Open(LibraryPath);
                other.Update(_ => { });
                await other.SaveAsync();
                _service.Reload();
            }
            Assert.AreEqual(2, _service.Backups().Count);
        }

        [TestMethod]
        public void RemovedCreature_CanBeRestored()
        {
            var mother = Add("Mother", Sex.Female, 40, 30, 20);
            var father = Add("Father", Sex.Male, 30, 41, 27);
            var child = Add("Child", Sex.Female, 40, 41, 27, mother, father);

            _service.Remove(new[] { mother });
            Assert.AreEqual(2, _service.Creatures.Count);
            CollectionAssert.Contains(_service.Current.DeletedCreatureGuids, mother.guid);

            _service.Restore(new[] { mother });
            Assert.AreEqual(3, _service.Creatures.Count);
            Assert.AreSame(mother, child.Mother);
            CollectionAssert.DoesNotContain(_service.Current.DeletedCreatureGuids, mother.guid);
        }

        [TestMethod]
        public void Records_AreTheBestLevelsOfAvailableCreatures()
        {
            var a = Add("A", Sex.Female, 40, 30, 20);
            var b = Add("B", Sex.Male, 30, 41, 27);
            Assert.IsTrue(a.IsTopStat(Stats.Health));
            Assert.IsFalse(a.IsTopStat(Stats.Weight));
            Assert.IsTrue(b.IsTopStat(Stats.Weight));

            _service.Update(new[] { b }, c => c.Status = CreatureStatus.Dead);
            Assert.IsTrue(a.IsTopStat(Stats.Weight));
            Assert.IsFalse(b.IsTopStat(Stats.Weight));
        }

        [TestMethod]
        public void Suggestions_CombineRecordsAndExplainExcludedCreatures()
        {
            Add("A", Sex.Female, 40, 30, 20);
            Add("B", Sex.Male, 30, 41, 27);
            Add("C", Sex.Male, 10, 10, 10);
            var cryo = Add("D", Sex.Male, 39, 41, 20);
            _service.Update(new[] { cryo }, c => c.Status = CreatureStatus.Cryopod);
            var species = cryo.Species;
            var (weights, oddEven) = _preferences.Current.StatWeightsOf(species);

            var plan = new BreedingRecommendationService().Suggest(_service.Current, species, new BreedingOptions(), weights, oddEven);

            var best = plan.Pairs[0];
            Assert.AreEqual("A", best.Mother.name);
            Assert.AreEqual("B", best.Father.name);
            Assert.IsTrue(best.CombinesRecords);
            Assert.AreEqual(1 + 40 + 41 + 27, best.HighestLevel);
            Assert.AreEqual(1 + 30 + 30 + 20, best.LowestLevel);
            Assert.AreEqual(1, plan.Excluded[ExclusionReason.InCryopod]);
            Assert.IsNull(plan.AlreadyPerfect);

            plan = new BreedingRecommendationService().Suggest(_service.Current, species, new BreedingOptions { Mode = BreedingScore.BreedingMode.BestNextGen, IncludeCryopods = true }, weights, oddEven);
            Assert.AreEqual(3, plan.TotalPairs);
        }

        [TestMethod]
        public void Ancestors_AreRecognized()
        {
            var mother = Add("Mother", Sex.Female, 40, 30, 20);
            var child = Add("Child", Sex.Female, 40, 41, 27, mother);
            var grandchild = Add("Grandchild", Sex.Female, 40, 41, 27, child);
            Assert.IsTrue(LibraryService.IsAncestor(mother, grandchild));
            Assert.IsFalse(LibraryService.IsAncestor(grandchild, mother));
            Assert.AreEqual(2, grandchild.generation);
        }
    }
}
