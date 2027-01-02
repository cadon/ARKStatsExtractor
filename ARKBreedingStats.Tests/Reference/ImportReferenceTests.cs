using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ARKBreedingStats.importExported;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// Creates export files with fictional content like the game does.
    /// </summary>
    internal static class ExportFile
    {
        public static string Create(TestCreature c, string name, int id, bool female, int motherId = 0, int fatherId = 0, int mutationsMother = 0, int mutationsFather = 0)
        {
            string F(double v) => v.ToString("0.000000", CultureInfo.InvariantCulture);
            var lines = new List<string>
            {
                "[Dino Data]", "DinoID1=" + id, "DinoID2=" + (id + 1000), $"DinoClass={c.Species.blueprintPath}_C",
                "bIsFemale=" + female, "bNeutered=False", "TamerString=" + (c.Origin == "wild" ? "" : "Test Tribe"), "TamedName=" + name,
                "ImprinterName=" + (c.Bred && c.Imprinting > 0 ? "Test Player" : ""), "RandomMutationsMale=" + mutationsFather, "RandomMutationsFemale=" + mutationsMother,
                "BabyAge=1.000000", "CharacterLevel=" + c.Level, "DinoImprintingQuality=" + F(c.Imprinting),
                "[Colorization]", "ColorSet[0]=(R=1.000000,G=0.000000,B=0.000000,A=1.000000)", "ColorSet[1]=(R=0.000000,G=0.000000,B=0.000000,A=1.000000)",
                "[Max Character Status Values]"
            };
            for (var s = 0; s < Stats.StatsCount; s++)
                lines.Add($"Stat{s}={F(c.Species.UsesStat(s) ? c.Values[s] - (Stats.IsPercentage(s) ? 1 : 0) : 0)}");
            lines.Add("[DinoAncestors]");
            lines.Add("DinoAncestorsCount=" + (motherId == 0 ? 0 : 1));
            if (motherId != 0)
                lines.Add($"DinoAncestorsMale0=MaleName=Father - Lvl 1;MaleDinoID1={fatherId};MaleDinoID2={fatherId + 1000};FemaleName=Mother - Lvl 1;FemaleDinoID1={motherId};FemaleDinoID2={motherId + 1000}");
            return string.Join("\r\n", lines);
        }

        public static CreatureValues Read(string content)
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, content);
                return ImportExported.ReadExportedCreature(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// All imported values that don't depend on the current time.
        /// </summary>
        public static string Describe(CreatureValues cv) => cv == null ? "not a creature file"
            : $"{cv.speciesBlueprint} known {cv.Species != null} id {cv.ARKID} {cv.guid} name '{cv.name}' owner '{cv.owner}' tribe '{cv.tribe}' imprinter '{cv.imprinterName}' {cv.sex} level {cv.level} "
              + $"te {TestGame.Format(cv.tamingEffMin)}-{TestGame.Format(cv.tamingEffMax)} imprinting {TestGame.Format(cv.imprintingBonus)} tamed {cv.isTamed} bred {cv.isBred} flags {cv.flags} "
              + $"mutations {cv.mutationCounterMother}/{cv.mutationCounterFather} parents {cv.motherArkId} '{cv.motherName}' {cv.fatherArkId} '{cv.fatherName}' colors {string.Join(",", cv.colorIDs ?? new byte[0])} values {TestGame.Format(cv.statValues)}";
    }

    [TestClass]
    public class ImportReferenceTests
    {
        [TestMethod]
        public void ExportedFile_MatchesReference()
        {
            var lines = new List<string>();
            foreach (var game in TestGame.Games)
            {
                TestGame.Load(game);
                var species = Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]);
                foreach (var origin in TestGame.Origins)
                {
                    var c = TestGame.Create(species, origin, game, TestGame.Seed("export", origin));
                    lines.Add($"{game} {origin} {ExportFile.Describe(ExportFile.Read(ExportFile.Create(c, "Creature é ü", 123, true, origin == "bred" ? 11 : 0, 12, 3, 4)))}");
                }

                var content = ExportFile.Create(TestGame.Create(species, "tamed", game, 5), "Creature", 123, false);
                var contentLines = content.Split("\r\n");
                var incomplete = new (string, string)[]
                {
                    ("empty", ""),
                    ("text", "this is not an export file"),
                    ("cut in header", string.Join("\r\n", contentLines.Take(3))),
                    ("cut in stats", string.Join("\r\n", contentLines.TakeWhile(l => !l.StartsWith("Stat5")))),
                    ("without ids", string.Join("\r\n", contentLines.Where(l => !l.StartsWith("DinoID")))),
                    ("invalid numbers", content.Replace("CharacterLevel=", "CharacterLevel=x").Replace("Stat0=", "Stat0=x")),
                    ("unknown species", content.Replace(species.blueprintPath, "/Game/Mods/Unknown/Unknown_Character_BP.Unknown_Character_BP")),
                    ("neutered", content.Replace("bNeutered=False", "bNeutered=True")),
                    ("decimal comma", content.Replace("DinoImprintingQuality=0.000000", "DinoImprintingQuality=0,500000"))
                };
                foreach (var (name, text) in incomplete)
                    lines.Add($"{game} {name}: {ExportFile.Describe(ExportFile.Read(text))}");
            }
            ReferenceFile.Verify("import-exported.txt", lines);
        }

        [TestMethod]
        public void ExportGun_KeepsTheCreature()
        {
            foreach (var game in TestGame.Games)
            {
                TestGame.Load(game);
                foreach (var species in TestGame.AvailableSampleSpecies())
                    foreach (var origin in TestGame.Origins)
                    {
                        var arkId = Utils.ConvertArkIdsToLongArkId(123, 456);
                        var expected = TestGame.Create(species, origin, game, 7).ToCreature("Creature", Sex.Female, Utils.ConvertArkIdToGuid(arkId));
                        expected.ArkId = arkId;
                        expected.colors = new byte[] { 1, 2, 3, 4, 5, 6 };
                        expected.RecalculateCreatureValues(null);
                        var json = JsonConvert.SerializeObject(ImportExportGun.ConvertCreatureToExportGunFile(expected, out var exportError));
                        Assert.IsNull(exportError);

                        var actual = ImportExportGun.LoadCreatureFromExportGunJson(json, out var error, out _);

                        Assert.IsNotNull(actual, error);
                        var text = $"{game} {origin} {species.name}";
                        Assert.AreEqual(species, actual.Species, text);
                        Assert.AreEqual(expected.guid, actual.guid, text);
                        Assert.AreEqual(expected.isBred, actual.isBred, text);
                        Assert.AreEqual(expected.isDomesticated, actual.isDomesticated, text);
                        CollectionAssert.AreEqual(expected.levelsWild, actual.levelsWild, text);
                        CollectionAssert.AreEqual(expected.levelsMutated, actual.levelsMutated, text);
                        CollectionAssert.AreEqual(expected.levelsDom, actual.levelsDom, text);
                        CollectionAssert.AreEqual(expected.colors, actual.colors, text);
                        // the taming effectiveness is a float in the file
                        for (var s = 0; s < Stats.StatsCount; s++)
                            Assert.AreEqual(expected.valuesCurrent[s], actual.valuesCurrent[s], 1e-6 * Math.Abs(expected.valuesCurrent[s]), text);
                    }
            }
        }

        [TestMethod]
        public void ExportGun_InvalidFiles_AreRejectedWithMessage()
        {
            TestGame.Load(Ark.Asa);
            foreach (var json in new[] { "", "null", "{", "[]", "{}", "{\"BlueprintPath\":\"/Game/Mods/Unknown/U.U\"}" })
            {
                Assert.IsNull(ImportExportGun.LoadCreatureFromExportGunJson(json, out var message, out _), json);
                Assert.IsFalse(string.IsNullOrEmpty(message), json);
            }
        }
    }
}
