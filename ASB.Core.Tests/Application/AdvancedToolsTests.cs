using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class AdvancedToolsTests
    {
        private string _folder;
        private PreferencesStore _preferences;
        private GameData _gameData;
        private LibraryService _library;

        [TestInitialize]
        public void Prepare()
        {
            _folder = Path.Combine(Path.GetTempPath(), "asb-advanced-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            _gameData = new GameData();
            _library = new LibraryService(_gameData, _preferences, new TopStatsService(_preferences.Current));
            _library.Create(Path.Combine(_folder, "Test.asb"), Ark.Asa);
        }

        [TestCleanup]
        public void CleanUp()
        {
            _library.Dispose();
            Directory.Delete(_folder, true);
        }

        private static Species Rex => Values.V.TryGetSpeciesByName("Rex", out var rex) ? rex : throw new AssertInconclusiveException();

        private Creature AddCreature(Sex sex, params byte[] colors)
        {
            var wild = new int[Stats.StatsCount];
            wild[Stats.Health] = 20;
            wild[Stats.Torpidity] = 20;
            return _library.Add(new Creature(Rex, "Mock " + _library.Creatures.Count, sex: sex, levelsWild: wild, levelsDom: new int[Stats.StatsCount], levelsMutated: new int[Stats.StatsCount], tamingEff: .8)
                { guid = Guid.NewGuid(), Status = CreatureStatus.Available, colors = colors });
        }

        #region Actions with several creatures

        [TestMethod]
        [DataRow(true, 1)]
        [DataRow(false, 5)]
        public void MutagenRaisesFourStats(bool isBred, int levels)
        {
            var creature = AddCreature(Sex.Female, 1, 2, 3, 4, 5, 6);
            creature.isBred = isBred;
            var level = creature.Level;
            CreatureChanges.ApplyMutagen(creature, null);
            Assert.AreEqual(20 + levels, creature.levelsWild[Stats.Health]);
            Assert.AreEqual(level + 4 * levels, creature.Level);
            CreatureChanges.ApplyMutagen(creature, null);
            Assert.AreEqual(level + 4 * levels, creature.Level, "Mutagen can only be used once.");
        }

        [TestMethod]
        public void RepeatedColorsGetTheFirstNumber() =>
            CollectionAssert.AreEqual(new byte[] { 0, 1, 56, 1, 32, 201 }, CreatureChanges.FirstOfSameColors(new byte[] { 0, 1, 56, 57, 200, 201 }));

        [TestMethod]
        public void CreaturesAreSavedForExportGun()
        {
            var creature = AddCreature(Sex.Female, 1, 2, 3, 4, 5, 6);
            creature.name = "Mock: ?";
            Assert.AreEqual(2, CreatureExchangeService.SaveExportGunFiles(new[] { creature, creature }, _folder));
            var files = Directory.GetFiles(_folder, "*.sav.json");
            Assert.AreEqual(2, files.Length);
            var read = new CreatureImportService(new ExtractionService(), new MutationResolutionService()).Import(files[0], _library.Current).Draft;
            Assert.AreEqual(Rex, read.Species);
            Assert.AreEqual(20, read.Levels[Stats.Health].Wild);
        }

        [TestMethod]
        public void ExportGunCompletesTheMutationLevelsOfAKnownCreature()
        {
            var creature = AddCreature(Sex.Female, 1, 2, 3, 4, 5, 6);
            creature.guid = Utils.ConvertArkIdToGuid(creature.ArkId = Utils.ConvertArkIdsToLongArkId(11, 12));
            creature.ArkIdImported = true;
            (creature.levelsWild[Stats.Health], creature.levelsMutated) = (16, new int[Stats.StatsCount]);
            creature.levelsMutated[Stats.Health] = 4;
            CreatureExchangeService.SaveExportGunFiles(new[] { creature }, _folder);
            // before, the levels were imported from the file of the game
            (creature.levelsWild[Stats.Health], creature.levelsMutated) = (20, new int[Stats.StatsCount]);

            var draft = new CreatureImportService(new ExtractionService(), new MutationResolutionService()).Import(Directory.GetFiles(_folder, "*.sav.json").Single(), _library.Current).Draft;
            Assert.AreSame(creature, draft.Existing);
            var saved = _library.Add(draft);
            Assert.AreEqual((16, 4), (saved.levelsWild[Stats.Health], saved.levelsMutated[Stats.Health]));
            Assert.AreEqual(1, _library.Creatures.Count(c => c.guid == creature.guid));
        }

        [TestMethod]
        public void GrowthContinuesAfterTheExport()
        {
            var total = Rex.breeding.maturationTimeAdjusted;
            var ofGame = Path.Combine(_folder, "growing.ini");
            File.WriteAllLines(ofGame, ["[Dino Data]", "DinoID1=1", "DinoID2=2", "DinoClass=" + Rex.blueprintPath, "BabyAge=0.25", "CharacterLevel=10"]);
            var growing = DummyCreatures.CreateCreature(Rex);
            growing.Maturation = 0.25;
            var ofMod = Path.Combine(_folder, "growing.sav.json");
            File.WriteAllText(ofMod, JsonConvert.SerializeObject(ImportExportGun.ConvertCreatureToExportGunFile(growing, out _)));

            foreach (var path in new[] { ofGame, ofMod })
                foreach (var (passed, expected) in new[] { (0, 0.25), (0.5, 0.75), (1, 1) })
                {
                    File.SetLastWriteTime(path, DateTime.Now.AddSeconds(-passed * total));
                    var creature = new CreatureImportService(new ExtractionService(), new MutationResolutionService()).Import(path, _library.Current).Draft.ToCreature(null);
                    Assert.AreEqual(expected, creature.Maturation, 0.001, path);
                }
        }

        [TestMethod]
        public void PairsAreLimitedToChosenCreatures()
        {
            var creatures = new[] { Sex.Female, Sex.Female, Sex.Male, Sex.Male }.Select(s => AddCreature(s, 0, 0, 0, 0, 0, 0)).ToArray();
            var (weights, oddEven) = _preferences.Current.StatWeightsOf(Rex);
            var result = new BreedingRecommendationService().Suggest(_library.Current, Rex, new BreedingOptions(), weights, oddEven, only: new HashSet<Guid> { creatures[0].guid, creatures[2].guid });
            Assert.AreEqual(creatures[0], result.Pairs.Single().Mother);
            Assert.AreEqual(creatures[2], result.Pairs.Single().Father);
        }

        [TestMethod]
        public void NamePatternsUseTheReplacementsOfTheUser()
        {
            var creature = AddCreature(Sex.Female, 0, 0, 0, 0, 0, 0);
            _preferences.Update(p => p.NameReplacements = "Rex = Tirano\n wrong line");
            Assert.AreEqual("Tirano", new NameSuggestionService(_library, _preferences.Current).Suggest(creature, creature, "{{#customreplace:{species}}}"));
        }

        #endregion

        #region Colors

        private BreedingPlanResult SuggestColors(BreedingOptions options, params byte?[] colors) =>
            new BreedingRecommendationService().Suggest(_library.Current, Rex, options with { ByColors = true }, Enumerable.Repeat(1d, Stats.StatsCount).ToArray(),
                new ARKBreedingStats.uiControls.StatWeighting.StatValueEvenOdd[Stats.StatsCount], null, 100, colors);

        [TestMethod]
        public void PairsThatCombineTheWantedColorsAreFirst()
        {
            var red = AddCreature(Sex.Female, 14, 1, 0, 0, 1, 1);
            var both = AddCreature(Sex.Female, 14, 22, 0, 0, 1, 1);
            var green = AddCreature(Sex.Male, 1, 22, 0, 0, 1, 1);
            AddCreature(Sex.Male, 1, 1, 0, 0, 1, 1);

            var plan = SuggestColors(new BreedingOptions(), 14, 22, null, null, null, null);

            Assert.AreEqual(4, plan.TotalPairs, "every pair has a wanted color");
            Assert.AreEqual((red, green), (plan.Pairs[0].Mother, plan.Pairs[0].Father));
            Assert.AreEqual(.25, plan.Pairs[0].ColorChance, 1e-9);

            plan = SuggestColors(new BreedingOptions { CombineColors = false }, 14, 22, null, null, null, null);
            Assert.AreEqual((both, green), (plan.Pairs[0].Mother, plan.Pairs[0].Father));
            Assert.AreEqual(.5, plan.Pairs[0].ColorChance, 1e-9);
        }

        [TestMethod]
        public void PairsWithoutAWantedColorAreNotSuggested()
        {
            AddCreature(Sex.Female, 14, 1, 0, 0, 1, 1);
            AddCreature(Sex.Male, 1, 1, 0, 0, 1, 1);

            Assert.AreEqual(0, SuggestColors(new BreedingOptions(), 50, null, null, null, null, null).TotalPairs);
            Assert.AreEqual(0, SuggestColors(new BreedingOptions(), null, null, null, null, null, null).TotalPairs);
            Assert.AreEqual(1, SuggestColors(new BreedingOptions(), 14, null, null, null, null, null).TotalPairs);
        }

        [TestMethod]
        public void ColorPatternsOfTheOriginalApplicationCanBeRead()
        {
            var path = Path.Combine(_folder, "colorPatterns.json");
            File.WriteAllText(path, """[{"ConsideredRegions":[true,false,true,true,true,true],"ColorIds":[14,22,0,1,2,3],"Name":"Mock"},{"Name":null}]""");
            var pattern = ColorGoals.ReadOriginal(path).Single();
            Assert.AreEqual("Mock", pattern.Name);
            CollectionAssert.AreEqual(new byte?[] { 14, null, 0, 1, 2, 3 }, pattern.Colors);

            File.WriteAllText(path, "{");
            Assert.ThrowsException<InvalidDataException>(() => ColorGoals.ReadOriginal(path));
        }

        #endregion

        #region Pictures

        private sealed class FakeServer : HttpMessageHandler
        {
            public Dictionary<string, byte[]> Files { get; } = new();
            public List<string> Requests { get; } = new();
            public bool Offline { get; set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var file = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
                lock (Requests) Requests.Add(file);
                if (Offline) throw new HttpRequestException("offline");
                return Task.FromResult(Files.TryGetValue(file, out var content)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            public void Add(string name, string content, string hash = null)
            {
                var bytes = Encoding.ASCII.GetBytes(content);
                Files[SpeciesImageService.Sources[0] + name] = bytes;
                _hashes[name] = new { hash = hash ?? $"md5:{Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant()}:{bytes.Length}" };
                Files[SpeciesImageService.Sources[0] + "_manifest.json"] = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { files = _hashes }));
            }

            private readonly Dictionary<string, object> _hashes = new();
        }

        private SpeciesImageService Images(FakeServer server) => new(_preferences, new HttpClient(server), Path.Combine(_folder, "images"));

        [TestMethod]
        public void PicturesAreShownByDefault()
        {
            var path = Path.Combine(_folder, "old", "preferences.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // in earlier versions this was the default, not a choice of the user
            File.WriteAllText(path, "{\"SpeciesImages\":false}");
            var preferences = new PreferencesStore(path);
            Assert.IsTrue(preferences.Current.ShowSpeciesImages);
            preferences.Update(p => p.ShowSpeciesImages = false);
            Assert.IsFalse(new PreferencesStore(path).Current.ShowSpeciesImages);
        }

        [TestMethod]
        public async Task PicturesAreOnlyDownloadedIfTheUserWantsThem()
        {
            var server = new FakeServer();
            server.Add("Rex.png", "picture");
            _preferences.Update(p => p.ShowSpeciesImages = false);
            Assert.IsNull(await Images(server).FindAsync(Rex, null, Sex.Unknown, Ark.Asa));
            Assert.AreEqual(0, server.Requests.Count);
        }

        [TestMethod]
        public async Task TheMostSpecificPictureIsUsedAndKept()
        {
            _preferences.Update(p => p.ShowSpeciesImages = true);
            var server = new FakeServer();
            server.Add("Rex.png", "picture");
            server.Add("Rex_sf.png", "female");
            server.Add("Rex_sf_m.png", "mask");
            server.Add("Rex_v1.png", "pose");

            var image = await Images(server).FindAsync(Rex, null, Sex.Female, null);
            Assert.AreEqual("female", Encoding.ASCII.GetString(image.Picture));
            Assert.AreEqual("mask", Encoding.ASCII.GetString(image.Mask));
            Assert.IsTrue(image.HasNextPose);

            server.Offline = true;
            Assert.IsNotNull(await Images(server).FindAsync(Rex, null, Sex.Female, null), "saved on this computer");
            _preferences.Update(p => p.Poses[Rex.blueprintPath] = 1);
            Assert.IsNull(await Images(server).FindAsync(Rex, null, Sex.Female, null), "not downloaded before");
        }

        [TestMethod]
        public async Task FilesWithAnotherContentAreNotUsed()
        {
            _preferences.Update(p => p.ShowSpeciesImages = true);
            var server = new FakeServer();
            server.Add("Rex.png", "picture", "md5:0123456789abcdef0123456789abcdef:7");
            server.Add("../Rex.png", "other folder");
            Assert.IsNull(await Images(server).FindAsync(Rex, null, Sex.Unknown, null));
            Assert.IsFalse(File.Exists(Path.Combine(_folder, "images", "Rex.png")));
        }

        #endregion

        #region Formula

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        public void TheEquationGivesTheSameValuesAsTheCalculation(bool singlePlayer, bool atlas)
        {
            _library.UpdateServer(l =>
            {
                l.serverMultipliers.SinglePlayerSettings = singlePlayer;
                l.serverMultipliers.AtlasSettings = atlas;
                l.serverMultipliers.AllowSpeedLeveling = l.serverMultipliers.AllowFlyerSpeedLeveling = true;
                for (var s = 0; s < Stats.StatsCount; s++) l.serverMultipliers.statMultipliers[s] = new[] { 1.1, 1.3, 1.5, 1.7 };
            });
            var compared = 0;
            foreach (var species in Values.V.Species.Where(s => s.IsDomesticable && s.fullStatsRaw != null))
                foreach (var stat in Enumerable.Range(0, Stats.StatsCount).Where(species.UsesStat))
                {
                    var equation = new StatEquation(species, stat, _library.Current.serverMultipliers, switchFood: true) { [StatFactor.TamingEffectiveness] = .85, [StatFactor.Imprinting] = .6 };
                    foreach (var tamed in new[] { false, true })
                    {
                        var expected = StatValueCalculation.CalculateValue(species, stat, 23, 4, 11, tamed, .85, .6, false);
                        if (expected >= species.stats[stat].ValueCap) continue;
                        Assert.AreEqual(expected, equation.Value(23, 4, 11, tamed), Math.Abs(expected) * 1e-6 + 1e-6, $"{species.blueprintPath} {stat}");
                        compared++;
                    }
                }
            Assert.IsTrue(compared > 1000);
        }

        [TestMethod]
        public void EveryFactorCanBeSolved()
        {
            var equation = new StatEquation(Rex, Stats.MeleeDamageMultiplier, _library.Current.serverMultipliers) { [StatFactor.TamingEffectiveness] = .85, [StatFactor.Imprinting] = .6 };
            var value = equation.Value(23, 0, 11, true);
            foreach (var factor in Enum.GetValues<StatFactor>())
            {
                var expected = equation[factor];
                var changed = new StatEquation(Rex, Stats.MeleeDamageMultiplier, _library.Current.serverMultipliers) { [StatFactor.TamingEffectiveness] = .85, [StatFactor.Imprinting] = .6, [factor] = 7 };
                Assert.AreEqual(expected, changed.Solve(factor, value, 23, 0, 11, true)!.Value, 1e-6, factor.ToString());
                Assert.AreEqual(7, changed[factor], "the equation is not changed");
            }
            Assert.IsNull(equation.Solve(StatFactor.ServerDomLevel, value, 23, 0, 0, true), "without levels every multiplier is possible");
            Assert.AreEqual((23, 11), equation.ClosestLevels(value, true, 60, 40, 1).Select(l => (l.wild, l.dom)).Single());
        }

        #endregion

        #region Changed stats

        [TestMethod]
        public void ChangedStatsAreUsedAndSavedLikeInTheOriginalApplication()
        {
            var service = new StatOverrideService(_library);
            var creature = AddCreature(Sex.Female);
            var before = creature.valuesBreeding[Stats.Health];
            var undo = service.Snapshot();

            var values = service.Of(Rex);
            values[Stats.Health][Species.StatsRawIndexBase] = Rex.fullStatsRaw[Stats.Health][Species.StatsRawIndexBase] * 2;
            values[Stats.Weight][Species.StatsRawIndexBase] = Rex.fullStatsRaw[Stats.Weight][Species.StatsRawIndexBase];
            service.Set(Rex, values);

            Assert.IsTrue(creature.valuesBreeding[Stats.Health] > before * 1.5);
            var saved = _library.Current.CustomSpeciesStats[Rex.blueprintPath];
            Assert.AreEqual(Stats.StatsCount + 1, saved.Length);
            Assert.IsNull(saved[Stats.Weight], "same value as the species");

            var path = Path.Combine(_folder, "overrides.json");
            service.Write(path);
            undo();
            Assert.AreEqual(before, creature.valuesBreeding[Stats.Health]);
            Assert.AreEqual(1, service.Read(path));
            Assert.IsTrue(creature.valuesBreeding[Stats.Health] > before * 1.5);

            File.WriteAllText(path, """{"x":[[1,2]]}""");
            Assert.ThrowsException<InvalidDataException>(() => service.Read(path));
        }

        [TestMethod]
        public void ValuesOfASpeciesAreFoundWithExportedCreatures()
        {
            var species = Rex;
            string Export(int number, int level, double effectiveness, bool tamed, int dom = 0, double imprinting = 0)
            {
                var wild = Enumerable.Repeat(level, Stats.StatsCount).ToArray();
                var c = new Creature(species, "Mock", sex: Sex.Female, levelsWild: wild, levelsDom: Enumerable.Repeat(dom, Stats.StatsCount).ToArray(), tamingEff: tamed ? effectiveness : -3, isBred: imprinting > 0, imprinting: imprinting)
                    { guid = Guid.NewGuid(), colors = new byte[6] };
                c.RecalculateCreatureValues(null);
                var file = ImportExportGun.ConvertCreatureToExportGunFile(c, out _);
                for (var s = 0; s < Stats.StatsCount; s++)
                    file.Stats[s].Value = (float)(StatValueCalculation.CalculateValue(species, s, level, 0, dom, tamed, effectiveness, imprinting, false) - (Stats.IsPercentage(s) ? 1 : 0));
                file.DinoImprintingQuality = (float)imprinting;
                file.TameEffectiveness = (float)effectiveness;
                if (!tamed) file.DinoName = file.TamerString = file.TribeName = null;
                else file.TamerString = "Owner";
                var path = Path.Combine(_folder, $"creature{number}.json");
                File.WriteAllText(path, JsonConvert.SerializeObject(file));
                return path;
            }

            var paths = new[] { Export(1, 0, 0, false), Export(2, 20, 0, false), Export(3, 5, .4, true), Export(4, 30, .95, true), Export(5, 10, .9, true, 10) };
            var found = new SpeciesDiscoveryService(_library).Discover(paths, out var problem);
            Assert.IsNotNull(found, problem);
            Assert.AreEqual(species.blueprintPath, found.Blueprint);
            foreach (var index in new[] { Species.StatsRawIndexBase, Species.StatsRawIndexIncPerWildLevel, Species.StatsRawIndexIncPerDomLevel })
                Assert.AreEqual(species.fullStatsRaw[Stats.Weight][index], found.Values[Stats.Weight][index]!.Value, .002);

            Assert.IsNull(new SpeciesDiscoveryService(_library).Discover(Array.Empty<string>(), out problem));
            Assert.IsNotNull(problem);
        }

        #endregion

        #region Export Gun

        private sealed class ExportServer : HttpMessageHandler
        {
            public Queue<Func<HttpResponseMessage>> Answers { get; } = new();
            public List<(string method, string url, string content)> Requests { get; } = new();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
                return request.Method == HttpMethod.Get ? Answers.Dequeue()() : new HttpResponseMessage(HttpStatusCode.OK);
            }

            public static Func<HttpResponseMessage> Events(params string[] lines) => () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Join("\n", lines) + "\n") };
        }

        private static string ExportGunJson(Species species) => JsonConvert.SerializeObject(ImportExportGun.ConvertCreatureToExportGunFile(DummyCreatures.CreateCreature(species), out _));

        [TestMethod]
        public async Task MessagesOfTheExportServerAreHandled()
        {
            var json = ExportGunJson(Rex);
            var server = new ExportServer();
            server.Answers.Enqueue(ExportServer.Events("event: welcome", "", "event: ping", "", "event: export", "data: " + json, "id: a/1", "", "event: server -12", "data: {}", "", "event: dead 1 2", "", "event: closing", ""));
            server.Answers.Enqueue(() => throw new HttpRequestException("offline"));
            server.Answers.Enqueue(ExportServer.Events("event: neuter 3 -4", "", "event: replaced", ""));
            using var connection = new ExportGunConnection(new HttpClient(server), _ => TimeSpan.Zero);
            var received = new List<ExportGunMessage>();
            var states = new List<ExportGunState>();
            connection.Changed += () => states.Add(connection.State);
            connection.Received = m =>
            {
                received.Add(m);
                return m is ReceivedCreatureMessage ? "Mock name" : null;
            };
            var token = ExportGunConnection.CreateToken();
            await connection.ListenAsync(token);

            CollectionAssert.AreEqual(new ExportGunMessage[]
            {
                new ReceivedCreatureMessage(json), new ReceivedServerMessage("{}", "-12"), new ReceivedStatusMessage(Utils.ConvertArkIdsToLongArkId(1, 2), CreatureFlags.Dead),
                new ReceivedStatusMessage(Utils.ConvertArkIdsToLongArkId(3, -4), CreatureFlags.Neutered)
            }, received);
            CollectionAssert.AreEqual(new[] { ExportGunState.Connecting, ExportGunState.Connected, ExportGunState.Reconnecting, ExportGunState.Reconnecting, ExportGunState.Connected, ExportGunState.Replaced }, states);
            var answer = server.Requests.Single(r => r.method == "POST");
            Assert.AreEqual($"{ExportGunConnection.Api}respond/{token}/a%2F1", answer.url);
            Assert.AreEqual("""{"generatedName":"Mock name"}""", answer.content);

            var import = new CreatureImportService(new ExtractionService(), new MutationResolutionService());
            Assert.AreSame(Rex, import.ImportExportGunText(json, _library.Current).Draft.Species);
            Assert.AreEqual(ImportProblem.UnknownSpecies, import.ImportExportGunText("""{"BlueprintPath":"x"}""", _library.Current).Problem);
            Assert.AreEqual(ImportProblem.NotACreature, import.ImportExportGunText("""{"BlueprintPath":""}""", _library.Current).Problem);
            Assert.AreEqual(ImportProblem.NotACreature, import.ImportExportGunText($$"""{"BlueprintPath":"{{Rex.blueprintPath}}"}""", _library.Current).Problem, "without stats");
        }

        [TestMethod]
        public async Task TheExportServerIsNotTriedForever()
        {
            var server = new ExportServer();
            for (var i = 0; i < 20; i++) server.Answers.Enqueue(() => throw new HttpRequestException("offline"));
            using var connection = new ExportGunConnection(new HttpClient(server), _ => TimeSpan.Zero);
            await connection.ListenAsync(ExportGunConnection.CreateToken());
            Assert.AreEqual(ExportGunState.Failed, connection.State);
            Assert.AreEqual(5, server.Requests.Count);

            server.Answers.Clear();
            server.Answers.Enqueue(() => new HttpResponseMessage((HttpStatusCode)429) { Content = new StringContent("""{"error":{"message":"Too many"}}""") });
            await connection.ListenAsync(ExportGunConnection.CreateToken());
            Assert.AreEqual("429 Too many", connection.Problem);
        }

        [TestMethod]
        public async Task StoppingEndsTheConnection()
        {
            var server = new ExportServer();
            server.Answers.Enqueue(ExportServer.Events("event: dead 1 2", "", "event: dead 3 4", ""));
            using var connection = new ExportGunConnection(new HttpClient(server), _ => TimeSpan.Zero);
            var received = 0;
            connection.Received = _ => { received++; connection.Stop(); return null; };
            await connection.ListenAsync(ExportGunConnection.CreateToken());
            Assert.AreEqual(1, received);
            Assert.AreEqual(ExportGunState.Off, connection.State);
        }

        [TestMethod]
        public void TokensHaveTheFormatOfTheMod()
        {
            for (var i = 0; i < 100; i++)
            {
                var token = ExportGunConnection.CreateToken();
                StringAssert.Matches(token, new System.Text.RegularExpressions.Regex("^[1-9a-z]{4}-[1-9a-z]{4}-[1-9a-z]{3}[1-9a-f]$"));
                Assert.AreEqual((token[..^1].Where(c => c != '-').Sum(c => c) % 15 + 1).ToString("x"), token[^1..]);
                Assert.IsTrue(ExportGunConnection.IsToken(token));
            }
            Assert.IsFalse(ExportGunConnection.IsToken("../../../../ab"));
        }

        [TestMethod]
        public void TheServerOfAnExportedCreatureIsUsed()
        {
            var ones = Enumerable.Repeat(1.0, Stats.StatsCount).ToArray();
            var wild = ones.ToArray();
            wild[Stats.Health] = 3;
            object Server(string game) => new { WildLevel = wild, TameLevel = ones, TameAdd = ones, TameAff = ones, MaxWildLevel = 180, Game = game };
            var creature = Newtonsoft.Json.Linq.JObject.Parse(ExportGunJson(Rex));
            creature["ServerMultipliersHash"] = "77";
            var path = Path.Combine(_folder, "creature.json");
            File.WriteAllText(path, creature.ToString());
            var service = new ServerSettingsService(_library);
            Assert.IsFalse(service.UseServerOf(path), "there is no server file");

            Directory.CreateDirectory(Path.Combine(_folder, "Servers"));
            File.WriteAllText(Path.Combine(_folder, "Servers", "77.json"), JsonConvert.SerializeObject(Server("ASA")));
            Assert.IsTrue(service.UseServerOf(path));
            Assert.AreEqual(3, _library.Current.serverMultipliers.statMultipliers[Stats.Health][ServerMultipliers.IndexLevelWild]);
            Assert.AreEqual(180, _library.Current.maxWildLevel);
            Assert.IsFalse(service.UseServerOf(path), "already used");
            Assert.IsFalse(service.UseExported(JsonConvert.SerializeObject(Server("ASE")), "78"), "server of the other game");
        }

        [TestMethod]
        public void SeveralExportFoldersCanBeUsed()
        {
            var folders = new[] { "a", "b" }.Select(f => Directory.CreateDirectory(Path.Combine(_folder, f)).FullName).ToArray();
            foreach (var f in folders) File.WriteAllText(Path.Combine(f, "creature.json"), ExportGunJson(Rex));
            using var export = new ExportFolder(_gameData);
            export.Use(folders[0], false, new[] { folders[1], folders[0], Path.Combine(_folder, "missing") });
            Assert.AreEqual(2, export.Files(10, out var total).Count);
            Assert.AreEqual(2, total);
            Assert.IsTrue(export.Contains(Path.Combine(folders[1], "creature.json")));
            Assert.IsFalse(export.Contains(Path.Combine(_folder, "creature.json")));
        }

        #endregion

        #region Extraction tests

        [TestMethod]
        public void ExtractionTestsUseTheirOwnServer()
        {
            var service = new ExtractionTestService(_gameData, _library, new ExtractionService());
            var creature = AddCreature(Sex.Female);
            _library.UpdateServer(l => l.serverMultipliers.statMultipliers[Stats.Health][ServerMultipliers.IndexLevelWild] = 2);
            var test = service.CaseOf(creature, "Mock");
            _library.UpdateServer(l => l.serverMultipliers.statMultipliers[Stats.Health][ServerMultipliers.IndexLevelWild] = 1);
            var health = creature.valuesBreeding[Stats.Health];

            var path = Path.Combine(_folder, "tests.xml");
            service.Write(path, new[] { test });
            var cases = service.Read(path);
            var wrong = service.Read(path)[0];
            wrong.levelsWild[Stats.Health]--;
            wrong.levelsWild[Stats.Weight]++;
            var unknown = service.Read(path)[0];
            unknown.speciesBlueprintPath = "/Game/Mock.Mock";
            cases.Add(wrong);
            cases.Add(unknown);

            var results = service.Run(cases);
            CollectionAssert.AreEqual(new[] { ExtractionTestState.Passed, ExtractionTestState.WrongLevels, ExtractionTestState.UnknownSpecies }, results.Select(r => r.State).ToArray());
            Assert.AreEqual(Stats.Health, results[1].Stat);
            Assert.AreSame(_library.Current, CreatureCollection.CurrentCreatureCollection);
            Assert.AreEqual(health, creature.valuesBreeding[Stats.Health]);
            Assert.AreSame(Rex, creature.Species);
        }

        #endregion
    }
}
