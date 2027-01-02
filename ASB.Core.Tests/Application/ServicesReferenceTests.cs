using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.Tests.Reference;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASB.Core.Tests.Application
{
    /// <summary>
    /// The services replace code of the main window of the original application. They have to give the results recorded with that window,
    /// see MainWindowReferenceTests of the original application.
    /// </summary>
    [TestClass]
    public class ServicesReferenceTests
    {
        private sealed class Window
        {
            private readonly ExtractionService _extraction = new();
            private readonly CreatureImportService _import;
            private CreatureDraft _draft;

            public Window(string game, string server)
            {
                Library = TestGame.Load(game, server);
                CreatureCollection.CurrentCreatureCollection = Library;
                _import = new CreatureImportService(_extraction, new MutationResolutionService());
            }

            public CreatureCollection Library { get; }

            public string Import(string exportFile, Action<CreatureValues> change = null)
            {
                var values = ExportFile.Read(exportFile);
                change?.Invoke(values);
                var exists = Library.CreatureById(values.guid, values.ARKID, out _);
                _draft = _import.Prepare(values, Library);
                var outcome = _draft.Outcome;
                var stats = outcome.Levels.Select((l, s) => $"{l.Wild}.{l.Mutated}.{l.Dom}{(outcome.ResultsOf(s).Count > 1 ? "?" + outcome.ResultsOf(s).Count : null)}");
                return $"exists {exists} valid {outcome.Success} {outcome.Origin} te {TestGame.Format(outcome.Success ? outcome.TamingEffectiveness : -9)} imprinting {TestGame.Format(outcome.Imprinting)} levels {string.Join(" ", stats)}";
            }

            public Creature AddToLibrary()
            {
                var creature = _draft.ToCreature(Library.getWildLevelStep());
                creature.RecalculateCreatureValues(Library.getWildLevelStep());
                Library.MergeCreatureList(new[] { creature });
                creature = Library.creatures.First(c => c.guid == creature.guid);
                ParentLinker.Link(Library, new[] { creature });
                creature.RecalculateAncestorGenerations();
                return creature;
            }
        }

        private static string Describe(Creature c) => $"{c.guid} '{c.name}' '{c.owner}' '{c.tribe}' {c.sex} bred {c.isBred} tamed {c.isDomesticated} te {TestGame.Format(c.tamingEff)} imprinting {TestGame.Format(c.imprintingBonus)} "
            + $"wild {string.Join(",", c.levelsWild)} mut {string.Join(",", c.levelsMutated ?? new int[0])} dom {string.Join(",", c.levelsDom)} mutations {c.mutationsMaternal}/{c.mutationsPaternal} "
            + $"generation {c.generation} parents {ParentName(c.Mother, c.motherGuid)} {ParentName(c.Father, c.fatherGuid)} flags {c.flags}";

        // the name of an unknown parent is only an improvement of the services
        private static string ParentName(Creature parent, Guid guid) => parent == null || parent.flags.HasFlag(CreatureFlags.Placeholder) ? guid.ToString() : parent.name;

        [TestMethod]
        public void SuggestedPairs_MatchOriginalWindow()
        {
            var lines = new List<string>();
            var service = new BreedingRecommendationService();
            var preferences = new Preferences();
            foreach (var game in TestGame.Games)
            {
                var library = TestGame.Load(game);
                var allSpecies = BreedingCase.SpeciesOf(game);
                BreedingCase.AddCreatures(library, allSpecies, game);
                foreach (var species in allSpecies)
                {
                    foreach (var c in BreedingCase.For(species))
                    {
                        foreach (var blueprint in library.creatures.Select(x => x.speciesBlueprint).Distinct())
                            preferences.StatPriorities[blueprint] = new SpeciesPriorities
                            {
                                Weights = c.Weights.Select((w, s) => (w, s)).ToDictionary(x => x.s, x => x.w),
                                OddEven = c.OddEven.Select((o, s) => (o, s)).ToDictionary(x => x.s, x => x.o)
                            };
                        new TopStatsService(preferences).Update(library);
                        var (weights, oddEven) = preferences.StatWeightsOf(species);
                        var options = new BreedingOptions
                        {
                            Mode = c.Mode, MutationLimit = c.MutationLimit, MutationLimitForOnePartner = c.MutationLimitForOnePartner, IncludeWaiting = c.IncludeWaiting,
                            IncludeCryopods = c.IncludeCryopods, OnlyBestPairOfFemale = c.OnlyBestPairOfFemale, AvoidLevelLimit = c.AvoidLevelLimit,
                            ConsiderMutationLevels = c.ConsiderMutationLevels, IgnoreSex = c.IgnoreSex, OnlySameSpecies = c.OnlySameSpecies
                        };
                        if (c.HideServer) options.HiddenServers.Add(BreedingCase.HiddenServer);
                        var chosen = c.OnlyWith == null ? null : library.creatures.First(x => x.Species == species && c.OnlyWith(x));
                        var plan = service.Suggest(library, species, options, weights, oddEven, chosen, BreedingCase.MaxPairs);
                        lines.Add(c.Describe(game, species, plan.Pairs.Select(p => (p.Mother, p.Father)).ToArray()));
                    }
                }
            }
            ReferenceFile.Verify("window-breeding.txt", lines);
        }

        [TestMethod]
        public void ImportedFile_MatchesOriginalWindow()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
                foreach (var server in TestGame.Servers)
                {
                    var window = new Window(game, server);
                    var id = 100;
                    foreach (var species in TestGame.AvailableSampleSpecies().Take(server == "official" ? 20 : 4))
                        foreach (var origin in TestGame.Origins)
                        {
                            var c = TestGame.Create(species, origin, game, TestGame.Seed(species.blueprintPath, origin, "window"));
                            var shown = window.Import(ExportFile.Create(c, "Creature", ++id, id % 2 == 0), v => v.isTamed = origin != "wild");
                            lines.Add($"{game} {server} {species.name} {origin} level {c.Level} created {string.Join(" ", Enumerable.Range(0, Stats.StatsCount).Select(s => $"{c.Wild[s]}.{c.Mutated[s]}.{c.Dom[s]}"))} | {shown}");
                            if (origin == "bred" && shown.Contains("valid True"))
                                lines.Add($"  saved {Describe(window.AddToLibrary())}");
                        }
                }
            ReferenceFile.Verify("window-import.txt", lines);
        }

        [TestMethod]
        public void SpecialCases_MatchOriginalWindow()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
            {
                var window = new Window(game, "official");
                void Log(string name, string text) => lines.Add($"{game} {name}: {text}");
                var rex = Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]);

                Log("mother", window.Import(ExportFile.Create(Rex(rex, game, new[] { 40, 30, 20, 25, 35, 45 }, new int[6]), "Mother", 11, true)));
                Log("mother saved", Describe(window.AddToLibrary()));
                Log("father", window.Import(ExportFile.Create(Rex(rex, game, new[] { 30, 41, 27, 20, 28, 33 }, new int[6]), "Father", 12, false)));
                Log("father saved", Describe(window.AddToLibrary()));
                var child = Rex(rex, game, new[] { 40, 41, 27, 25, 35, 45 }, new[] { 2, 0, 0, 0, 0, 0 });
                Log("offspring without mutation", window.Import(ExportFile.Create(Rex(rex, game, new[] { 40, 41, 27, 25, 35, 45 }, new int[6]), "Offspring 0", 13, true, 11, 12)));
                Log("offspring with mutation", window.Import(ExportFile.Create(child, "Offspring", 14, true, 11, 12, 1)));
                Log("offspring saved", Describe(window.AddToLibrary()));

                child.Dom[Stats.Health] = 10;
                child.CalculateValues();
                Log("imported again", window.Import(ExportFile.Create(child, "Offspring", 14, true, 11, 12, 1)));
                Log("imported again saved", Describe(window.AddToLibrary()));
                Log("imported again without parents", window.Import(ExportFile.Create(child, "Renamed", 14, true)));
                Log("imported again without parents saved", Describe(window.AddToLibrary()));
                Log("library", $"{window.Library.creatures.Count} creatures: {string.Join(", ", window.Library.creatures.Select(c => c.name))}");

                Log("unknown parents", window.Import(ExportFile.Create(child, "Orphan", 15, true, 21, 22)));
                Log("unknown parents saved", Describe(window.AddToLibrary()));
                Log("library", $"{window.Library.creatures.Count} creatures, placeholders {window.Library.creatures.Count(c => c.flags.HasFlag(CreatureFlags.Placeholder))}");

                var claimed = TestGame.Create(rex, "tamed", game, 1);
                Log("claimed wild baby", window.Import(ExportFile.Create(claimed, "Claimed", 16, true), v => v.isBred = true));

                var troodon = Values.V.SpeciesByBlueprint("/Game/PrimalEarth/Dinos/Troodon/Troodon_Character_BP.Troodon_Character_BP");
                var affected = TestGame.Create(troodon, "wild", game, 2);
                affected.CalculateTroodonismValues(Troodonism.AffectedStats.WildCombination);
                Log("troodonism wild", window.Import(ExportFile.Create(affected, "", 17, true), v => v.isTamed = false));
                affected = TestGame.Create(troodon, "tamed", game, 2);
                affected.CalculateTroodonismValues(Troodonism.AffectedStats.UncryoCombination);
                Log("troodonism uncryo", window.Import(ExportFile.Create(affected, "Troodon", 18, true)));

                var mutagen = TestGame.Create(rex, "tamed", game, 3);
                foreach (var s in Ark.StatIndicesAffectedByMutagen)
                {
                    mutagen.Wild[s] += Ark.MutagenLevelUpsNonBred;
                    mutagen.Wild[Stats.Torpidity] += Ark.MutagenLevelUpsNonBred;
                }
                mutagen.CalculateValues();
                Log("mutagen known", window.Import(ExportFile.Create(mutagen, "Mutagen", 19, true), v => v.flags |= CreatureFlags.MutagenApplied));
                Log("mutagen unknown", window.Import(ExportFile.Create(mutagen, "Mutagen", 20, true)));

                var impossible = TestGame.Create(rex, "tamed", game, 4);
                impossible.Values[Stats.Health] += 3;
                Log("impossible value", window.Import(ExportFile.Create(impossible, "Impossible", 23, true)));
            }
            ReferenceFile.Verify("window-special.txt", lines);
        }

        private static TestCreature Rex(Species rex, string game, int[] wild, int[] mutated)
        {
            var c = new TestCreature { Species = rex, Origin = "bred", TamingEffectiveness = 1, Imprinting = 1 };
            foreach (var (s, i) in new[] { Stats.Health, Stats.Stamina, Stats.Oxygen, Stats.Food, Stats.Weight, Stats.MeleeDamageMultiplier }.Select((s, i) => (s, i)))
            {
                c.Wild[s] = wild[i];
                c.Mutated[s] = game == Ark.Asa ? mutated[i] : 0;
            }
            c.Wild[Stats.Torpidity] = c.Wild.Sum() + c.Mutated.Sum();
            c.CalculateValues();
            return c;
        }
    }
}
