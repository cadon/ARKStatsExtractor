using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats.Library;
using ARKBreedingStats.mods;
using ARKBreedingStats.values;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests
{
    [TestClass]
    public class AsaSavegameImportTests
    {
        /// <summary>
        /// Integration test which imports a real ASA savegame.
        /// Set the environment variable ASB_TEST_ASA_SAVE to the path of an ASA .ark savegame to run it.
        /// </summary>
        [TestMethod]
        public async Task ImportAsaSavegame_ImportsCreaturesAndIsIdempotent()
        {
            var savePath = Environment.GetEnvironmentVariable("ASB_TEST_ASA_SAVE");
            if (string.IsNullOrEmpty(savePath) || !File.Exists(savePath))
                Assert.Inconclusive("Set ASB_TEST_ASA_SAVE to an ASA .ark save file to run this test.");

            var manifest = await ModsManifest.TryLoadModManifestFile(false);
            foreach (var m in manifest.ModsByFiles) m.Value.OnlineAvailable = true;
            manifest.Initialize();
            Values.V.SetModsManifest(manifest);
            Values.V.LoadValues(false, out _, out _);
            // the ASA library loads the ASA values on top of the base values
            if (!Values.V.LoadModValues(new[] { "ASA-values.json" }, false, out _, out var asaValuesMessage))
                Console.WriteLine($"Could not load ASA values: {asaValuesMessage}");

            Properties.Settings.Default.IgnoreUnknownBlueprintsOnSaveImport = true;
            Properties.Settings.Default.ImportTribeNameFilter = Environment.GetEnvironmentVariable("ASB_TEST_TRIBE_FILTER") ?? "";
            Properties.Settings.Default.SaveFileImportUnclaimedBabies = Environment.GetEnvironmentVariable("ASB_TEST_IMPORT_BABIES") == "1";
            Properties.Settings.Default.SaveImportCryo = true;

            var collection = new CreatureCollection();
            var changed = await ImportSavegame.ImportCollectionFromSavegame(collection, savePath, "testserver");
            Assert.IsTrue(changed, "The first import of the savegame should add creatures.");

            var imported = collection.creatures.Where(c => c.Species != null).ToList();
            Console.WriteLine($"Imported {imported.Count} creatures ({collection.creatures.Count - imported.Count} unknown species skipped)");
            foreach (var c in imported.OrderBy(c => c.Species.name))
                Console.WriteLine($"  {c.Species.name} '{c.name}' lvl {c.Level}, tribe '{c.tribe}', owner '{c.owner}', status {c.Status}, parents '{c.motherName}'/'{c.fatherName}'");

            Assert.IsTrue(imported.Count > 0, "Expected at least one recognized creature in the savegame.");
            Assert.AreEqual(collection.creatures.Count, collection.creatures.Select(c => c.guid).Distinct().Count(),
                "The library must not contain creatures with duplicate guids.");

            // Regression check: mating cooldowns must not be shifted by the save GameTime offset or use stale cryo values
            var maxPlausibleCooldownEnd = DateTime.Now.AddDays(30);
            var implausibleCooldowns = imported
                .Where(c => c.cooldownUntil.HasValue && c.cooldownUntil.Value > maxPlausibleCooldownEnd)
                .Select(c => $"{c.name} ({c.Species.name}): {c.cooldownUntil:u}")
                .ToList();
            Assert.AreEqual(0, implausibleCooldowns.Count,
                "Imported mating cooldowns must be within a plausible range: " + string.Join(", ", implausibleCooldowns));
            Assert.IsFalse(imported.Any(c => (c.Status == CreatureStatus.Dead || c.Status == CreatureStatus.Cryopod) && c.cooldownUntil.HasValue),
                "Dead or cryopodded creatures should not have a mating cooldown.");

            // importing the same savegame again silently must not add, duplicate or update creatures
            var countBefore = collection.creatures.Count;
            var changedOnSecondImport = await ImportSavegame.ImportCollectionFromSavegame(collection, savePath, "testserver", silent: true);
            Assert.IsFalse(changedOnSecondImport, "Importing the unchanged savegame again should not change the collection.");
            Assert.AreEqual(countBefore, collection.creatures.Count, "Importing the same savegame twice should not duplicate creatures.");
        }
    }
}
