using System;
using System.IO;
using System.Linq;
using ARKBreedingStats.settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests
{
    [TestClass]
    public class ImportFileLocationTests
    {
        [TestMethod]
        public void CreateFromString_OldThreePartFormat_FlagsDefaultToFalse()
        {
            var location = ATImportFileLocation.CreateFromString(@"My Server|My Server|C:\saves\TheIsland.ark");

            Assert.AreEqual("My Server", location.ConvenientName);
            Assert.AreEqual("My Server", location.ServerName);
            Assert.AreEqual(@"C:\saves\TheIsland.ark", location.FileLocation);
            Assert.IsFalse(location.ImportWithQuickImport);
            Assert.IsFalse(location.AutoImport);
        }

        [TestMethod]
        public void CreateFromString_FourPartFormat_ParsesQuickImport()
        {
            var location = ATImportFileLocation.CreateFromString(@"My Server|My Server|C:\saves\TheIsland.ark|True");

            Assert.IsTrue(location.ImportWithQuickImport);
            Assert.IsFalse(location.AutoImport);
        }

        [TestMethod]
        public void CreateFromString_FivePartFormat_ParsesAutoImport()
        {
            var location = ATImportFileLocation.CreateFromString(@"My Server|My Server|C:\saves\TheIsland.ark|False|True");

            Assert.IsFalse(location.ImportWithQuickImport);
            Assert.IsTrue(location.AutoImport);
        }

        [TestMethod]
        public void ToString_RoundTripsAllProperties()
        {
            var original = new ATImportFileLocation("ASA Server", "Genesis", @"C:\asa-server\ShooterGame\Saved\SavedArks\Genesis_WP\Genesis_WP.ark", quickImport: true, autoImport: true);

            var parsed = ATImportFileLocation.CreateFromString(original.ToString());

            Assert.AreEqual(original.ConvenientName, parsed.ConvenientName);
            Assert.AreEqual(original.ServerName, parsed.ServerName);
            Assert.AreEqual(original.FileLocation, parsed.FileLocation);
            Assert.AreEqual(original.ImportWithQuickImport, parsed.ImportWithQuickImport);
            Assert.AreEqual(original.AutoImport, parsed.AutoImport);
        }

        [TestMethod]
        public void AutoImportTracker_DetectsNewAndChangedLocalFiles()
        {
            var path = Path.GetTempFileName();
            try
            {
                var oldTime = DateTime.UtcNow.AddSeconds(-30);
                File.WriteAllText(path, "v1");
                File.SetLastWriteTimeUtc(path, oldTime);
                var location = new ATImportFileLocation("Server", "Server", path, autoImport: true);
                var tracker = new SavegameAutoImportTracker(TimeSpan.FromSeconds(3));

                // new file is returned once
                CollectionAssert.AreEqual(new[] { location }, tracker.GetLocationsToImport(new[] { location }, DateTime.UtcNow).ToArray());
                // unchanged file is not returned again
                Assert.AreEqual(0, tracker.GetLocationsToImport(new[] { location }, DateTime.UtcNow).Count);

                // modified file is returned again
                File.WriteAllText(path, "v2 changed");
                File.SetLastWriteTimeUtc(path, oldTime);
                CollectionAssert.AreEqual(new[] { location }, tracker.GetLocationsToImport(new[] { location }, DateTime.UtcNow).ToArray());
                Assert.AreEqual(0, tracker.GetLocationsToImport(new[] { location }, DateTime.UtcNow).Count);

                // disabled and re-enabled location imports the current state again
                var disabled = new ATImportFileLocation("Server", "Server", path, autoImport: false);
                Assert.AreEqual(0, tracker.GetLocationsToImport(new[] { disabled }, DateTime.UtcNow).Count);
                CollectionAssert.AreEqual(new[] { location }, tracker.GetLocationsToImport(new[] { location }, DateTime.UtcNow).ToArray());
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void AutoImportTracker_SkipsRecentlyModifiedFilesUntilSettled()
        {
            var path = Path.GetTempFileName();
            try
            {
                var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
                File.WriteAllText(path, "v1");
                File.SetLastWriteTimeUtc(path, now.AddSeconds(-1));
                var location = new ATImportFileLocation("Server", "Server", path, autoImport: true);
                var tracker = new SavegameAutoImportTracker(TimeSpan.FromSeconds(3));

                Assert.AreEqual(0, tracker.GetLocationsToImport(new[] { location }, now).Count);
                CollectionAssert.AreEqual(new[] { location }, tracker.GetLocationsToImport(new[] { location }, now.AddSeconds(5)).ToArray());
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void AutoImportTracker_IgnoresNonLocalAndDisabledLocations()
        {
            var tracker = new SavegameAutoImportTracker(TimeSpan.FromSeconds(3));
            var ftpLocation = new ATImportFileLocation("Server", "Server", "ftp://example.com/saves/TheIsland.ark", autoImport: true);
            var disabledLocation = new ATImportFileLocation("Server", "Server", @"C:\does-not-exist\save.ark", autoImport: false);

            Assert.AreEqual(0, tracker.GetLocationsToImport(new[] { ftpLocation, disabledLocation }, DateTime.UtcNow).Count);
            Assert.IsNull(SavegameAutoImportTracker.GetLocalSavegamePath("ftp://example.com/saves/TheIsland.ark"));
            Assert.AreEqual(@"C:\saves\TheIsland.ark", SavegameAutoImportTracker.GetLocalSavegamePath(@"C:\saves\TheIsland.ark"));
        }
    }
}
