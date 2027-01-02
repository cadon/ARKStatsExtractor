using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class AppUpdateTests
    {
        private const string Program = "App.exe";
        private static readonly Version Installed = new(0, 1, 0, 0);

        private readonly GitHub _github = new();
        private string _folder;
        private PreferencesStore _preferences;
        private AppUpdateService _service;

        [TestInitialize]
        public void Prepare()
        {
            _folder = Path.Combine(Path.GetTempPath(), "asb-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            _service = new AppUpdateService(_preferences, new HttpClient(_github));
        }

        [TestCleanup]
        public void CleanUp() => Directory.Delete(_folder, true);

        private sealed class GitHub : HttpMessageHandler
        {
            public Dictionary<string, byte[]> Files { get; } = new();
            public bool Offline { get; set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                if (Offline) throw new HttpRequestException("offline");
                return Task.FromResult(Files.TryGetValue(request.RequestUri!.AbsoluteUri, out var content)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }
        }

        private static byte[] Zip(params (string name, string content)[] files)
        {
            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                foreach (var (name, content) in files)
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open()))
                        writer.Write(content);
            return stream.ToArray();
        }

        private void Publish(string version, byte[] zip, string address = AppUpdateService.DownloadAddress, string digest = null)
        {
            var url = address + version + "/App.zip";
            _github.Files[url] = zip;
            _github.Files[AppUpdateService.Latest.AbsoluteUri] = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new
            {
                tag_name = "v" + version, html_url = "https://example.com/other", body = "Notes",
                assets = new[] { new { browser_download_url = url, size = zip.Length, digest = digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant() } }
            }));
        }

        [TestMethod]
        public async Task NothingIsFoundWithoutANewerRelease()
        {
            Assert.IsNull(await _service.FindAsync(Installed));
            Publish("0.1.0", Zip((Program, "same")));
            Assert.IsNull(await _service.FindAsync(Installed));
        }

        [TestMethod]
        public async Task ANewVersionIsDownloadedAndUnpacked()
        {
            Publish("0.2.0", Zip(("Folder/" + Program, "new"), ("Folder/json/values.json", "{}")));
            var release = await _service.FindAsync(Installed);
            Assert.AreEqual(new Version(0, 2, 0), release.Version);
            Assert.IsTrue(release.Page.StartsWith("https://github.com/"), "Only pages of the project are opened.");
            var folder = await _service.DownloadAsync(release, Program);
            Assert.AreEqual("new", File.ReadAllText(Path.Combine(folder, Program)));
            Assert.IsTrue(File.Exists(Path.Combine(folder, "json", "values.json")));
            _service.RemoveDownloads();
            Assert.IsFalse(Directory.Exists(folder));
        }

        [TestMethod]
        public async Task AChangedFileIsNotUsed()
        {
            Publish("0.2.0", Zip((Program, "new")), digest: "sha256:" + new string('0', 64));
            var release = await _service.FindAsync(Installed);
            var error = await Assert.ThrowsExceptionAsync<AppUpdateException>(() => _service.DownloadAsync(release, Program));
            Assert.AreEqual(AppUpdateProblem.InvalidFile, error.Problem);
            Assert.IsFalse(Directory.Exists(Path.Combine(_folder, "update")));
        }

        [TestMethod]
        [DataRow("https://example.com/", null)]
        [DataRow(AppUpdateService.DownloadAddress, "md5:0")]
        public async Task OnlyFilesThatCanBeCheckedAreInstalled(string address, string digest)
        {
            Publish("0.2.0", Zip((Program, "new")), address, digest);
            Assert.IsNull((await _service.FindAsync(Installed)).Download);
        }

        [TestMethod]
        public async Task AZipCannotWriteToOtherFolders()
        {
            Publish("0.2.0", Zip((Program, "new"), ("../../outside.txt", "x")));
            var release = await _service.FindAsync(Installed);
            await Assert.ThrowsExceptionAsync<AppUpdateException>(() => _service.DownloadAsync(release, Program));
            Assert.IsFalse(File.Exists(Path.Combine(_folder, "outside.txt")));
        }

        [TestMethod]
        public async Task AMissingConnectionIsReported()
        {
            _github.Offline = true;
            Assert.AreEqual(AppUpdateProblem.NoConnection, (await Assert.ThrowsExceptionAsync<AppUpdateException>(() => _service.FindAsync(Installed))).Problem);
        }

        private string Write(string folder, params string[] names)
        {
            var path = Path.Combine(_folder, folder);
            foreach (var name in names)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(path, name))!);
                File.WriteAllText(Path.Combine(path, name), folder);
            }
            return path;
        }

        [TestMethod]
        public void FilesAreReplacedAndOthersKept()
        {
            var target = Write("old", Program, "json/mod.json");
            AppFiles.Replace(Write("new", Program, "json/new.json"), target, Path.Combine(_folder, "backup"));
            Assert.AreEqual("new", File.ReadAllText(Path.Combine(target, Program)));
            Assert.AreEqual("new", File.ReadAllText(Path.Combine(target, "json/new.json")));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(target, "json/mod.json")));
        }

        [TestMethod]
        public void NothingChangesIfAFileIsLocked()
        {
            var target = Write("old", "a.dll", "b.dll", "z.dll");
            using (File.Open(Path.Combine(target, "z.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.ThrowsException<IOException>(() => AppFiles.Replace(Write("new", "a.dll", "added.dll", "z.dll"), target, Path.Combine(_folder, "backup")));
            Assert.IsTrue(Directory.GetFiles(target).All(f => File.ReadAllText(f) == "old"));
            Assert.AreEqual(3, Directory.GetFiles(target).Length);
        }

        [TestMethod]
        public void SettingsAreMovedWithoutPersonalFiles()
        {
            _preferences.Update(p =>
            {
                p.ExportGunToken = "MOCK_TOKEN";
                p.LastLibrary = "library.asb";
                p.NamePatterns = new List<string> { "{species}" };
                p.ColorRegions = ColorRegions.All;
            });
            var file = Path.Combine(_folder, "exported.json");
            _preferences.Export(file);
            Assert.IsFalse(File.ReadAllText(file).Contains("MOCK_TOKEN"));

            var other = new PreferencesStore(Path.Combine(_folder, "other", "preferences.json"));
            other.Update(p => p.ExportGunToken = "OTHER_TOKEN");
            Assert.IsTrue(other.Import(file));
            Assert.AreEqual("{species}", other.Current.NamePatterns.Single());
            Assert.AreEqual("OTHER_TOKEN", other.Current.ExportGunToken);
            Assert.IsNull(other.Current.LastLibrary);
            other.Update(p => p.ColorRegions = ColorRegions.Used);

            File.WriteAllText(file, """{"other":1}""");
            Assert.IsFalse(other.Import(file));
            File.WriteAllText(file, "no json");
            Assert.IsFalse(other.Import(file));
        }
    }
}
