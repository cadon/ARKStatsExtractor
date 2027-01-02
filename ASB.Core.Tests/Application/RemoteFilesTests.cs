using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASB.Core.Tests.Application
{
    /// <summary>
    /// Savegames and settings of servers.
    /// </summary>
    [TestClass]
    public class RemoteFilesTests
    {
        private readonly SavegameDownload _download = new();
        private FtpServer _server;
        private string _folder;

        [TestInitialize]
        public void Prepare()
        {
            _server = new FtpServer();
            _folder = Path.Combine(Path.GetTempPath(), "asb-remote-" + Guid.NewGuid().ToString("N"));
        }

        [TestCleanup]
        public void CleanUp()
        {
            _server.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private SavegameServer Server(string file, string scheme = "ftp", string trusted = null) =>
            new() { Name = "Mock", Address = $"{scheme}://127.0.0.1:{_server.Port}{file}", User = FtpServer.User, TrustedCertificate = trusted };

        private async Task<string> ContentAsync(SavegameServer server)
        {
            var path = await _download.DownloadAsync(server, FtpServer.Password);
            try { return await File.ReadAllTextAsync(path); }
            finally { File.Delete(path); }
        }

        private async Task<SavegameDownloadException> ProblemAsync(SavegameServer server, string password = FtpServer.Password)
        {
            try { File.Delete(await _download.DownloadAsync(server, password)); }
            catch (SavegameDownloadException ex) { return ex; }
            Assert.Fail("The download should not work");
            return null;
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task ASavegameIsDownloaded()
        {
            _server.Files["/saves/TheIsland.ark"] = (DateTime.Now, "content"u8.ToArray());
            Assert.AreEqual("content", await ContentAsync(Server("/saves/TheIsland.ark")));
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task TheNewestFileThatFitsIsUsed()
        {
            _server.Files["/saves/TheIsland_1.ark"] = (new DateTime(2026, 1, 1), "old"u8.ToArray());
            _server.Files["/saves/TheIsland_2.ark"] = (new DateTime(2026, 1, 3), "new"u8.ToArray());
            _server.Files["/saves/Ragnarok.ark"] = (new DateTime(2026, 1, 5), "other"u8.ToArray());
            Assert.AreEqual("new", await ContentAsync(Server("/saves/TheIsland*.ark")));
            Assert.AreEqual(SavegameDownloadProblem.FileNotFound, (await ProblemAsync(Server("/saves/Fjordur*.ark"))).Problem);
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task ProblemsAreExplained()
        {
            Assert.AreEqual(SavegameDownloadProblem.FileNotFound, (await ProblemAsync(Server("/saves/None.ark"))).Problem);
            Assert.AreEqual(SavegameDownloadProblem.WrongLogin, (await ProblemAsync(Server("/saves/None.ark"), "wrong")).Problem);
            Assert.AreEqual(SavegameDownloadProblem.InvalidAddress, (await ProblemAsync(new SavegameServer { Address = "https://example.com/a.ark" })).Problem);
            var server = Server("/saves/None.ark");
            _server.Dispose();
            Assert.AreEqual(SavegameDownloadProblem.NoConnection, (await ProblemAsync(server)).Problem);
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task AnUnknownCertificateHasToBeConfirmed()
        {
            _server.UseSelfSignedCertificate();
            _server.Files["/a.ark"] = (DateTime.Now, "secret"u8.ToArray());
            var problem = await ProblemAsync(Server("/a.ark", "ftps"));
            Assert.AreEqual(SavegameDownloadProblem.UnknownCertificate, problem.Problem);
            CollectionAssert.DoesNotContain(_server.Commands, "PASS");
            Assert.AreEqual("secret", await ContentAsync(Server("/a.ark", "ftps", problem.Certificate)));
        }

        [TestMethod]
        [Timeout(60000)]
        public async Task ThePasswordIsNotSentWithoutTheRequestedEncryption()
        {
            _server.Files["/a.ark"] = (DateTime.Now, "secret"u8.ToArray());
            Assert.AreEqual(SavegameDownloadProblem.NoConnection, (await ProblemAsync(Server("/a.ark", "ftps"))).Problem);
            CollectionAssert.DoesNotContain(_server.Commands, "PASS");
        }

        [TestMethod]
        [DataRow("ftps://example.com/saves/a.ark", true)]
        [DataRow("ftp://example.com:2121/a*.ark", true)]
        [DataRow("ftp://example.com/saves/", false)]
        [DataRow("ftp://name:secret@example.com/a.ark", false)]
        [DataRow("https://example.com/a.ark", false)]
        [DataRow("a.ark", false)]
        [DataRow(null, false)]
        public void OnlyAddressesOfFilesAreAccepted(string address, bool isValid) => Assert.AreEqual(isValid, SavegameDownload.AddressOf(address) != null);

        private sealed class Website : HttpMessageHandler
        {
            public Func<HttpContent> Content { get; init; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Content?.Invoke() is { } content
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })
                : throw new HttpRequestException("offline");
        }

        [TestMethod]
        public async Task SettingsAreLoadedFromAWebsite()
        {
            var address = ServerSettingsDownload.AddressOf(" https://example.com/Game.ini ");
            Assert.AreEqual("a=1", await Load(() => new StringContent("a=1")));
            Assert.IsNull(await Load(null));
            Assert.IsNull(await Load(() => new ByteArrayContent(new byte[ServerSettingsDownload.MaxLength + 1])));
            Assert.IsNull(ServerSettingsDownload.AddressOf("file:///C:/Game.ini"));

            Task<string> Load(Func<HttpContent> content) => new ServerSettingsDownload(new HttpClient(new Website { Content = content })).LoadAsync(address);
        }

        private LibraryService Library()
        {
            var preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            var library = new LibraryService(new GameData(), preferences, new TopStatsService(preferences.Current));
            library.Create(Path.Combine(_folder, "Test.asb"), Ark.Asa);
            return library;
        }

        [TestMethod]
        public void AnEventOnlyChangesItsMultipliers()
        {
            using var library = Library();
            var server = new ServerSettingsService(library);
            library.UpdateServer(l => l.serverMultipliers.MatingSpeedMultiplier = 7);
            Assert.AreEqual(0, server.ReadEvent("nothing"));
            Assert.IsNull(library.Current.serverMultipliersEvents);

            Assert.AreEqual(2, server.ReadEvent("; TamingSpeedMultiplier=9\r\nTamingSpeedMultiplier=3.5\r\nEggHatchSpeedMultiplier = 4\r\nMatingSpeedMultiplier=9\r\nXPMultiplier=2"));
            var changed = library.Current.serverMultipliersEvents;
            Assert.AreEqual((3.5, 4d, 7d), (changed.TamingSpeedMultiplier, changed.EggHatchSpeedMultiplier, changed.MatingSpeedMultiplier));
            Assert.AreNotEqual(3.5, library.Current.serverMultipliers.TamingSpeedMultiplier);
        }

        [TestMethod]
        public void OfficialMultipliersAreRecognized()
        {
            using var library = Library();
            var server = new ServerSettingsService(library);
            Assert.IsTrue(server.IsOfficial);
            foreach (var change in new Action<ServerMultipliers>[] { m => m.EggHatchSpeedMultiplier = 3, m => m.statMultipliers[Stats.Weight][ServerMultipliers.IndexLevelDom] = 2, m => m.SinglePlayerSettings = true })
            {
                var version = library.ServerVersion;
                library.UpdateServer(l =>
                {
                    change(l.serverMultipliers);
                    l.serverMultipliers.AllowSpeedLeveling = true;
                });
                Assert.IsFalse(server.IsOfficial);
                Assert.AreNotEqual(version, library.ServerVersion);
                server.UseOfficial();
                Assert.IsTrue(server.IsOfficial);
                Assert.IsTrue(library.Current.serverMultipliers.AllowSpeedLeveling, "not part of the multipliers");
            }
        }

        [TestMethod]
        public void ANewLibraryCanKeepTheServer()
        {
            using var library = Library();
            library.UpdateServer(l =>
            {
                l.serverMultipliers.TamingSpeedMultiplier = 12;
                l.maxWildLevel = 180;
            });
            library.Create(Path.Combine(_folder, "Second.asb"), Ark.Ase, true);
            Assert.AreEqual((12d, 180, Ark.Ase), (library.Current.serverMultipliers.TamingSpeedMultiplier, library.Current.maxWildLevel, library.Current.Game));
            library.UpdateServer(l => l.serverMultipliers.TamingSpeedMultiplier = 3);
            library.Create(Path.Combine(_folder, "Third.asb"), Ark.Asa);
            Assert.AreEqual(GameData.OfficialMultipliers.TamingSpeedMultiplier, library.Current.serverMultipliers.TamingSpeedMultiplier);
        }

        [TestMethod]
        public void TheMostSpecificLevelColorsAreUsed()
        {
            using var library = Library();
            var species = Values.V.SpeciesByBlueprint(Values.V.Species.First(s => s.name == "Rex").blueprintPath);
            var preferences = new Preferences();
            Assert.IsNull(preferences.LevelColorsOf(species, Stats.Health));
            foreach (var (key, to) in new[] { (LevelColors.KeyOf(null, null), 1), (LevelColors.KeyOf(null, Stats.Health), 2), (LevelColors.KeyOf(species, null), 3), (LevelColors.KeyOf(species, Stats.Health), 4) })
            {
                preferences.LevelColors[key] = new LevelColors { To = to };
                Assert.AreEqual(to, preferences.LevelColorsOf(species, Stats.Health).To);
            }
            Assert.AreEqual(3, preferences.LevelColorsOf(species, Stats.Weight).To);
        }

        [TestMethod]
        public void LevelsHaveAColorBetweenBothEnds()
        {
            var colors = new LevelColors { From = 10, To = 30, Low = "#000000", High = "#ffffff", HasOdd = true, HasMutated = true };
            Assert.AreEqual(("#000000", "#ffffff", .5), colors.Of(20, false));
            Assert.AreEqual((colors.OddLow, colors.OddHigh, 0d), colors.Of(5, false));
            Assert.AreEqual((colors.MutatedLow, colors.MutatedHigh, 1d), colors.Of(255, true));
            // a file with settings must not be able to change the page
            colors.Low = "red;background:url(https://example.com)";
            Assert.AreEqual(LevelColors.DefaultLow, colors.Of(20, false).low);
        }
    }
}
