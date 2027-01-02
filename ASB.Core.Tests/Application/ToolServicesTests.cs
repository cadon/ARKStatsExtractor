using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class ToolServicesTests
    {
        private string _folder;
        private LibraryService _library;

        [TestInitialize]
        public void Prepare()
        {
            _folder = Path.Combine(Path.GetTempPath(), "asb-tools-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            var preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            _library = new LibraryService(new GameData(), preferences, new TopStatsService(preferences.Current));
            _library.Create(Path.Combine(_folder, "Test.asb"), Ark.Asa);
        }

        [TestCleanup]
        public void CleanUp()
        {
            _library.Dispose();
            Directory.Delete(_folder, true);
        }

        private static ARKBreedingStats.species.Species Rex => Values.V.TryGetSpeciesByName("Rex", out var rex) ? rex : throw new AssertInconclusiveException();

        private Creature NewCreature(int mutated = 0)
        {
            var rex = Rex;
            var wild = new int[Stats.StatsCount];
            var mut = new int[Stats.StatsCount];
            (wild[Stats.Health], wild[Stats.MeleeDamageMultiplier], mut[Stats.Health]) = (40, 35, mutated);
            return _library.Add(new Creature(rex, "Mock", "Owner", "Tribe", Sex.Female, wild, new int[Stats.StatsCount], mut, 0.9) { guid = Guid.NewGuid(), note = "Note", Status = CreatureStatus.Available });
        }

        [TestMethod]
        [DataRow("{species}-{sex_short}-{n}", "Rex-F-1")]
        [DataRow("", null)]
        public void NamesAreBuiltFromThePattern(string pattern, string expected)
        {
            var creature = NewCreature();
            Assert.AreEqual(expected, new NameSuggestionService(_library, new Preferences()).Suggest(creature, creature, pattern));
        }

        [TestMethod]
        [DataRow("{")]
        [DataRow("{{#if: }}")]
        [DataRow("{unknown}{{#unknown: 1 | 2}}")]
        [DataRow("{{#substring: {species} | x | 99 }}")]
        [DataRow("{{#regexreplace: {species} | ( | a }}")]
        [DataRow("{{#format: {hp} | }}")]
        public void InvalidPatternsDontStopTheApplication(string pattern)
        {
            var creature = NewCreature();
            new NameSuggestionService(_library, new Preferences()).Suggest(creature, creature, pattern);
        }

        [TestMethod]
        public void ServerSettingsAreReadFromTheFilesOfTheGame()
        {
            var service = new ServerSettingsService(_library);
            var found = service.Read("""
                ; TamingSpeedMultiplier=99
                [ServerSettings]
                TamingSpeedMultiplier=3.5
                TamedDinoCharacterFoodDrainMultiplier=0.5
                DifficultyOffset=1
                PerLevelStatsMultiplier_DinoTamed[0]=0.4
                PerLevelStatsMultiplier_DinoTamed_Add[0]=0.3
                PerLevelStatsMultiplier_DinoWild[2]=7
                LevelExperienceRampOverrides=(ExperiencePointsForLevel[0]=1,ExperiencePointsForLevel[1]=2)
                LevelExperienceRampOverrides=(ExperiencePointsForLevel[0]=1,ExperiencePointsForLevel[1]=2,ExperiencePointsForLevel[2]=3)
                """);

            var server = _library.Current.serverMultipliers;
            Assert.IsTrue(found >= 6);
            Assert.AreEqual(3.5, server.TamingSpeedMultiplier);
            Assert.AreEqual(0.5, server.TamedDinoCharacterFoodDrainMultiplier);
            Assert.AreEqual(1, server.DinoCharacterFoodDrainMultiplier, "part of another name");
            Assert.AreEqual(0.4, server.statMultipliers[Stats.Health][ServerMultipliers.IndexLevelDom]);
            Assert.AreEqual(0.3, server.statMultipliers[Stats.Health][ServerMultipliers.IndexTamingAdd]);
            Assert.AreEqual(1, server.statMultipliers[Stats.Torpidity][ServerMultipliers.IndexLevelWild]);
            Assert.AreEqual(150, _library.Current.maxWildLevel);
            Assert.AreEqual(4, _library.Current.maxDomLevel);
        }

        [TestMethod]
        public void WrittenServerSettingsAreReadAgain()
        {
            var service = new ServerSettingsService(_library);
            _library.UpdateServer(l =>
            {
                l.serverMultipliers.BabyMatureSpeedMultiplier = 12.25;
                l.serverMultipliers.statMultipliers[Stats.Weight][ServerMultipliers.IndexLevelDom] = 2.5;
                l.maxServerLevel = 500;
            });
            var text = service.Write();
            _library.UpdateServer(l => l.serverMultipliers = GameData.OfficialMultipliers.Copy(true));
            service.Read(text);
            Assert.AreEqual(text, service.Write());
        }

        [TestMethod]
        public void TextWithoutSettingsChangesNothing()
        {
            var before = new ServerSettingsService(_library).Write();
            Assert.AreEqual(0, new ServerSettingsService(_library).Read("Hello = world\nnothing here"));
            Assert.AreEqual(before, new ServerSettingsService(_library).Write());
        }

        [TestMethod]
        public void CopiedCreatureIsComplete()
        {
            var service = new CreatureExchangeService();
            var creature = NewCreature(4);
            var copy = service.Read(service.Write(new[] { creature }));
            Assert.AreEqual(creature.guid, copy.guid);
            Assert.AreEqual(creature.Species, copy.Species);
            CollectionAssert.AreEqual(creature.levelsMutated, copy.levelsMutated);
            Assert.IsNull(service.Read(new ClipboardContent("no creature")));
        }

        [TestMethod]
        public void TableAndCommands()
        {
            var service = new CreatureExchangeService();
            var creature = NewCreature(4);
            var lines = service.WriteTable(new[] { creature }).TrimEnd('\r', '\n').Split('\n');
            Assert.AreEqual(2, lines.Length);
            Assert.AreEqual(lines[0].Split('\t').Length, lines[1].Split('\t').Length);
            Assert.AreEqual("cheat addmutations 0 4", service.MutationCommand(creature));
            Assert.IsNull(service.MutationCommand(NewCreature()));
            StringAssert.StartsWith(service.SpawnCommand(creature, Ark.Asa), "cheat SpawnExactDino");
        }

        [TestMethod]
        public void TamingAndRaisingHavePlausibleResults()
        {
            var rex = Rex;
            var foods = new TamingService().Compare(rex, 150, false);
            Assert.IsTrue(foods.Count > 3);
            Assert.IsTrue(foods.All(f => f.Enough && f.Amount > 0 && f.Duration > TimeSpan.Zero && f.Effectiveness is > 0 and <= 1));
            Assert.IsTrue(foods[0].Effectiveness >= foods[^1].Effectiveness);

            var raising = new RaisingService();
            var times = raising.TimesOf(rex);
            Assert.IsTrue(times.Baby < times.Maturation && !times.IsPregnancy);
            Assert.IsTrue(raising.FoodNeeded(rex, "Raw Meat", 0, 0.1) < raising.FoodNeeded(rex, "Raw Meat", 0, 1));
        }

        [TestMethod]
        public void TimersKeepTheTimeWhilePaused()
        {
            var tracking = new TrackingService(_library, new RaisingService());
            tracking.AddTimer("Test", TimeSpan.FromMinutes(10));
            var timer = tracking.Timers.Single();
            tracking.Toggle(timer);
            Assert.IsFalse(timer.timerIsRunning);
            Assert.AreEqual(10, TrackingService.Remaining(timer).TotalMinutes, 0.1);
            tracking.Extend(timer, TimeSpan.FromMinutes(5));
            tracking.Toggle(timer);
            Assert.AreEqual(15, TrackingService.Remaining(timer).TotalMinutes, 0.1);
        }

        [TestMethod]
        public void MotherGetsCooldownWithIncubation()
        {
            var tracking = new TrackingService(_library, new RaisingService());
            var (mother, father) = (NewCreature(), NewCreature());
            tracking.StartIncubation(mother, father);
            Assert.AreEqual(1, tracking.Incubations.Count());
            Assert.IsTrue(mother.cooldownUntil > DateTime.Now.AddHours(1));
        }
    }
}
