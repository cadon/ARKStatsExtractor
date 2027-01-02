using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.uiControls;
using ARKBreedingStats.values;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// The steps between the calculation and the library are part of the main window of the original application, e.g. the choice of the level
    /// combination and the mutation levels derived from the parents. These tests use that window without showing it,
    /// the recorded results are the reference for the replacement of that code.
    /// </summary>
    [TestClass]
    public class MainWindowReferenceTests
    {
        private sealed class MainWindow : IDisposable
        {
            private readonly Form1 _form;
            public readonly CreatureCollection Library;

            public MainWindow(string game, string server)
            {
                Library = TestGame.Load(game, server);
                // the constructor would save the settings
                Properties.Settings.Default.UpgradeRequired = false;
                Properties.Settings.Default.autosave = false;
                _form = new Form1();
                SetLibrary(Library);
                Field<SpeciesSelector>("speciesSelector1").SetSpeciesLists(Values.V.Species, Values.V.aliases);
                // like in Form1_Load
                StatIos[Stats.Oxygen].DomLevelLockedZero = true;
                StatIos[Stats.Food].DomLevelLockedZero = true;
                Call("InitializeCollection", false);
            }

            private StatIO[] StatIos => Field<StatIO[]>("_statIOs");

            private void SetLibrary(CreatureCollection library) => FieldInfoOf("_creatureCollection").SetValue(_form, library);

            private static FieldInfo FieldInfoOf(string name) => typeof(Form1).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                                                                 ?? throw new MissingFieldException(name);

            private T Field<T>(string name) => (T)FieldInfoOf(name).GetValue(_form);

            private object Call(string name, params object[] arguments)
            {
                var method = typeof(Form1).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Single(m => m.Name == name && m.GetParameters().Length == arguments.Length);
                try
                {
                    return method.Invoke(_form, arguments);
                }
                catch (TargetInvocationException ex)
                {
                    throw new InvalidOperationException($"{name}: {ex.InnerException}", ex.InnerException);
                }
            }

            /// <summary>
            /// Reads an export file, extracts it and returns the values shown to the user.
            /// </summary>
            public string Import(string exportFile, Action<CreatureValues> change = null)
            {
                var values = ExportFile.Read(exportFile);
                change?.Invoke(values);
                var exists = (bool)Call("ExtractValuesInExtractor", values, null, true, true, null);
                var extraction = Field<Extraction>("_extractor");
                var stats = StatIos.Select((s, i) => $"{s.LevelWild}.{s.LevelMut}.{s.LevelDom}{(extraction.Results[i].Count > 1 ? "?" + extraction.Results[i].Count : null)}");
                var state = new[] { "rbWildExtractor", "rbTamedExtractor", "rbBredExtractor" }.Single(n => Field<System.Windows.Forms.RadioButton>(n).Checked)[2..^9];
                return $"exists {exists} valid {extraction.ValidResults} {state} te {TestGame.Format(extraction.ValidResults ? extraction.UniqueTamingEffectiveness() : -9)} imprinting {TestGame.Format(extraction.ImprintingBonus)} levels {string.Join(" ", stats)}";
            }

            public Creature AddToLibrary() => (Creature)Call("AddCreatureToCollection", true, 0L, 0L, false);

            /// <summary>
            /// The pairs of the breeding planner in the displayed order.
            /// </summary>
            public List<BreedingPair> SuggestPairs(Species species, BreedingCase options)
            {
                var plan = Field<BreedingPlan>("breedingPlan1");
                var settings = Properties.Settings.Default;
                object Get(string name) => PlanField(name).GetValue(plan);
                static FieldInfo PlanField(string name) => typeof(BreedingPlan).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(name);
                void Check(string name, bool isChecked) => ((System.Windows.Forms.CheckBox)Get(name)).Checked = isChecked;

                // the pairs are calculated below, not with the timer
                PlanField("_updateBreedingPlanAllowed").SetValue(plan, false);
                plan.CreatureCollection = Library;
                Library.maxBreedingSuggestions = BreedingCase.MaxPairs;
                Check("cbBPIncludeCooldowneds", options.IncludeWaiting);
                Check("cbBPIncludeCryoCreatures", options.IncludeCryopods);
                Check("cbBPOnlyOneSuggestionForFemales", options.OnlyBestPairOfFemale);
                Check("cbBPMutationLimitOnlyOnePartner", options.MutationLimitForOnePartner);
                Check("CbIgnoreSexInPlanning", options.IgnoreSex);
                Check("CbDontSuggestOverLimitOffspring", options.AvoidLevelLimit);
                Check("CbConsiderMutationLevels", options.ConsiderMutationLevels);
                Check("CbOnlySameSpecies", options.OnlySameSpecies);
                Check("CbColorBreeding", false);
                Check("cbServerFilterLibrary", options.HideServer);
                settings.FilterHideServers = options.HideServer ? new[] { BreedingCase.HiddenServer } : null;
                ((System.Windows.Forms.NumericUpDown)Get("nudBPMutationLimit")).Value = options.MutationLimit;
                PlanField("_breedingMode").SetValue(plan, options.Mode);

                plan.StatWeighting.CustomWeightings = Library.creatures.Select(c => c.speciesBlueprint).Distinct().ToDictionary(b => b, _ => (options.Weights, options.OddEven));
                plan.StatWeighting.WeightValues = options.Weights;
                plan.StatWeighting.AnyOddEven = options.OddEven;
                Call("CalculateTopStats", Library.creatures, null);
                var chosen = options.OnlyWith == null ? null : Library.creatures.First(c => c.Species == species && options.OnlyWith(c));
                plan.DetermineBestBreeding(chosen, true, species);
                PlanField("_breedingPairs").SetValue(plan, new List<BreedingPair>());
                typeof(BreedingPlan).GetMethod("CalculateBreedingScoresAndDisplayPairs", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plan, null);
                return (List<BreedingPair>)Get("_breedingPairs");
            }

            public void Dispose() => _form.Dispose();
        }

        private static string Describe(Creature c) => $"{c.guid} '{c.name}' '{c.owner}' '{c.tribe}' {c.sex} bred {c.isBred} tamed {c.isDomesticated} te {TestGame.Format(c.tamingEff)} imprinting {TestGame.Format(c.imprintingBonus)} "
            + $"wild {string.Join(",", c.levelsWild)} mut {string.Join(",", c.levelsMutated ?? new int[0])} dom {string.Join(",", c.levelsDom)} mutations {c.mutationsMaternal}/{c.mutationsPaternal} "
            + $"generation {c.generation} parents {c.Mother?.name ?? c.motherGuid.ToString()} {c.Father?.name ?? c.fatherGuid.ToString()} flags {c.flags}";

        private static void OnUiThread(Action action)
        {
            Exception exception = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { exception = ex; }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(90)), "The window didn't respond, maybe a message box is shown.");
            if (exception != null) throw new AssertFailedException(exception.ToString(), exception);
        }

        [TestMethod]
        public void ImportedFile_LevelsShownAndSaved_MatchReference()
        {
            var lines = new List<string>();
            OnUiThread(() =>
            {
                foreach (var game in TestGame.Games)
                    foreach (var server in TestGame.Servers)
                        using (var window = new MainWindow(game, server))
                        {
                            var id = 100;
                            // the calculation with all species and servers is covered by ExtractionReferenceTests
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
            });
            ReferenceFile.Verify("window-import.txt", lines);
        }

        [TestMethod]
        public void SuggestedPairs_MatchReference()
        {
            var lines = new List<string>();
            OnUiThread(() =>
            {
                foreach (var game in TestGame.Games)
                    using (var window = new MainWindow(game, "official"))
                    {
                        var species = BreedingCase.SpeciesOf(game);
                        BreedingCase.AddCreatures(window.Library, species, game);
                        foreach (var s in species)
                            lines.AddRange(BreedingCase.For(s).Select(c => c.Describe(game, s, window.SuggestPairs(s, c))));
                    }
            });
            ReferenceFile.Verify("window-breeding.txt", lines);
        }

        [TestMethod]
        public void SpecialCases_MatchReference()
        {
            var lines = new List<string>();
            OnUiThread(() =>
            {
                foreach (var game in TestGame.Games)
                    using (var window = new MainWindow(game, "official"))
                    {
                        void Log(string name, string text) => lines.Add($"{game} {name}: {text}");
                        var rex = Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]);

                        TestCreature Rex(int[] wild, int[] mutated)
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

                        // parents with mutations and their offspring
                        Log("mother", window.Import(ExportFile.Create(Rex(new[] { 40, 30, 20, 25, 35, 45 }, new int[6]), "Mother", 11, true)));
                        Log("mother saved", Describe(window.AddToLibrary()));
                        Log("father", window.Import(ExportFile.Create(Rex(new[] { 30, 41, 27, 20, 28, 33 }, new int[6]), "Father", 12, false)));
                        Log("father saved", Describe(window.AddToLibrary()));
                        var child = Rex(new[] { 40, 41, 27, 25, 35, 45 }, new[] { 2, 0, 0, 0, 0, 0 });
                        Log("offspring without mutation", window.Import(ExportFile.Create(Rex(new[] { 40, 41, 27, 25, 35, 45 }, new int[6]), "Offspring 0", 13, true, 11, 12)));
                        Log("offspring with mutation", window.Import(ExportFile.Create(child, "Offspring", 14, true, 11, 12, 1)));
                        Log("offspring saved", Describe(window.AddToLibrary()));

                        // import the same creature again after leveling, once with parents and once without that information in the file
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

                        // a claimed wild baby is seen as bred, but has the values of a tamed creature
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
            });
            ReferenceFile.Verify("window-special.txt", lines);
        }
    }
}
