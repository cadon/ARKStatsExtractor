using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Traits;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class GameDataTests
    {
        private const string Manifest = "_manifest.json";

        private readonly Dictionary<string, string> _online = new();
        private string _folder;
        private LibraryService _library;
        private GameDataUpdateService _updates;

        [TestInitialize]
        public void Prepare()
        {
            _folder = Path.Combine(Path.GetTempPath(), "asb-values-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            var preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            var gameData = new GameData();
            _library = new LibraryService(gameData, preferences, new TopStatsService(preferences.Current));
            _library.Create(Path.Combine(_folder, "Test.asb"), Ark.Asa);
            _updates = new GameDataUpdateService(gameData, _library, new HttpClient(new OnlineFiles(_online)), _folder);
        }

        [TestCleanup]
        public void CleanUp()
        {
            _library.Dispose();
            Directory.Delete(_folder, true);
        }

        [TestMethod]
        public void TraitsAreAvailable()
        {
            Assert.IsTrue(TraitDefinition.GetTraitDefinitions().Length > 0);
            Assert.IsTrue(TraitDefinition.GetTraitDefinitions().Any(t => !t.IsBase));
        }

        [TestMethod]
        public async Task OnlyOutdatedFilesOfThisComputerAreReplaced()
        {
            Local("same.json", "2");
            Local("old.json", "1");
            _online[Manifest] = """{"format":"1.16-mod-remap","files":{"same.json":{"version":"2"},"old.json":{"version":"2"},"other.json":{"version":"2"},"../old.json":{"version":"3"}}}""";
            _online["old.json"] = """{"version":"2","format":"1.16-mod-remap"}""";

            Assert.AreEqual(1, await _updates.UpdateAsync());

            StringAssert.Contains(Text("old.json"), "\"2\"");
            StringAssert.Contains(Text("same.json"), "local");
            Assert.IsFalse(File.Exists(Path.Combine(_folder, "other.json")));
        }

        [TestMethod]
        public async Task NothingChangesIfAFileNeedsANewerApplication()
        {
            Local("old.json", "1");
            _online[Manifest] = """{"format":"1.16-mod-remap","files":{"old.json":{"version":"2"}}}""";
            _online["old.json"] = """{"version":"2","format":"9.0"}""";

            var problem = await Assert.ThrowsExceptionAsync<GameDataUpdateException>(() => _updates.UpdateAsync());

            Assert.AreEqual(GameDataUpdateProblem.NewFormat, problem.Problem);
            StringAssert.Contains(Text("old.json"), "local");
            Assert.IsFalse(File.Exists(Path.Combine(_folder, Manifest)));
        }

        [TestMethod]
        public async Task MissingConnectionIsReported()
        {
            var problem = await Assert.ThrowsExceptionAsync<GameDataUpdateException>(() => _updates.UpdateAsync());
            Assert.AreEqual(GameDataUpdateProblem.NoConnection, problem.Problem);
        }

        [TestMethod]
        public void ColorIdsAreNumbersAndRanges()
        {
            CollectionAssert.AreEquivalent(new byte[] { 2, 14, 15, 16, 201 }, ColorIds.Parse("2, 16-14;201 x 300 5-").ToArray());
            Assert.AreEqual(256, ColorIds.Parse("0-255").Count);
            Assert.AreEqual(0, ColorIds.Parse(null).Count);
        }

        private void Local(string name, string version) => File.WriteAllText(Path.Combine(_folder, name), $$"""{"version":"{{version}}","source":"local"}""");
        private string Text(string name) => File.ReadAllText(Path.Combine(_folder, name));

        private sealed class OnlineFiles : HttpMessageHandler
        {
            private readonly Dictionary<string, string> _files;
            public OnlineFiles(Dictionary<string, string> files) => _files = files;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(
                _files.TryGetValue(request.RequestUri!.Segments.Last(), out var content)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
