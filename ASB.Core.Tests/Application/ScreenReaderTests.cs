using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ARKBreedingStats.ocr.OcrTemplate;

namespace ASB.Core.Tests.Application
{
    [TestClass]
    public class ScreenReaderTests
    {
        private static readonly Dictionary<OcrLabels, string> Rows = new()
        {
            [OcrLabels.Health] = "3500.5/4200.5",
            [OcrLabels.Stamina] = "650.0/650.0",
            [OcrLabels.Oxygen] = "240.0/240.0",
            [OcrLabels.Food] = "5000.0/5400.0",
            [OcrLabels.Weight] = "20.0/610.0",
            [OcrLabels.MeleeDamage] = "287.6%",
            [OcrLabels.MovementSpeed] = "100.0%",
            [OcrLabels.Torpidity] = "0.0/9300.0",
            [OcrLabels.Level] = "LEVEL:187",
            [OcrLabels.NameSpecies] = "♀ Mock (Rex)",
            [OcrLabels.Tribe] = "Mock Tribe",
            [OcrLabels.Owner] = "Mock Owner"
        };

        private readonly ScreenReader _reader = new();
        private string _folder;
        private ScreenTemplates _templates;
        private LibraryService _library;

        [TestInitialize]
        public void Prepare()
        {
            _folder = Path.Combine(Path.GetTempPath(), "asb-screen-" + Guid.NewGuid().ToString("N"));
            var preferences = new PreferencesStore(Path.Combine(_folder, "preferences.json"));
            _library = new LibraryService(new GameData(), preferences, new TopStatsService(preferences.Current));
            _library.Create(Path.Combine(_folder, "Test.asb"), Ark.Asa);
            _templates = new ScreenTemplates(Path.Combine(_folder, "ocr"));
        }

        [TestCleanup]
        public void CleanUp()
        {
            _library.Dispose();
            Directory.Delete(_folder, true);
        }

        [TestMethod]
        [DataRow(1920, 1080)]
        [DataRow(2560, 1440)]
        public void ReadsAnInventory(int width, int height)
        {
            var template = _templates.Find(width, height);
            var reading = _reader.Read(GameScreenPicture.Draw(template, Rows), template);
            Assert.AreEqual(187, reading.Level, string.Join("\n", reading.Texts));
            Assert.AreEqual(4200.5, reading.Values[Stats.Health]);
            Assert.AreEqual(650, reading.Values[Stats.Stamina]);
            Assert.AreEqual(240, reading.Values[Stats.Oxygen]);
            Assert.AreEqual(5400, reading.Values[Stats.Food]);
            Assert.AreEqual(610, reading.Values[Stats.Weight]);
            Assert.AreEqual(287.6, reading.Values[Stats.MeleeDamageMultiplier]);
            Assert.AreEqual(100, reading.Values[Stats.SpeedMultiplier]);
            Assert.AreEqual(9300, reading.Values[Stats.Torpidity]);
            Assert.IsNull(reading.Imprinting);
            Assert.AreEqual(Sex.Female, reading.Sex);
            Assert.AreEqual("Mock", reading.Name);
            Assert.AreEqual("Rex", reading.SpeciesName);
            Assert.AreEqual("Mock Tribe", reading.Tribe);
            Assert.AreEqual("Mock Owner", reading.Owner);
            Assert.IsTrue(reading.HasCreature);
            Assert.IsTrue(_reader.ShowsInventory(GameScreenPicture.Draw(template, Rows), template));
            Assert.IsFalse(_reader.ShowsInventory(GameScreenPicture.Draw(template, new Dictionary<OcrLabels, string>()), template));
            Assert.AreEqual("Rex", ScreenReader.SpeciesOf(reading, null).First().name);
        }

        [TestMethod]
        public void OxygenCanBeMissing()
        {
            var template = _templates.Find(1920, 1080);
            // the other lines move up
            var rows = new Dictionary<OcrLabels, string>
            {
                [OcrLabels.Health] = "4200.5", [OcrLabels.Stamina] = "650.0", [OcrLabels.Oxygen] = "5400.0", [OcrLabels.Food] = "610.0", [OcrLabels.Weight] = "287.6%",
                [OcrLabels.MeleeDamage] = "100.0%", [OcrLabels.MovementSpeed] = "9300.0", [OcrLabels.Torpidity] = "84.0%", [OcrLabels.Level] = "LEVEL:187"
            };
            var reading = _reader.Read(GameScreenPicture.Draw(template, rows), template);
            Assert.IsNull(reading.Values[Stats.Oxygen]);
            Assert.AreEqual(5400, reading.Values[Stats.Food]);
            Assert.AreEqual(610, reading.Values[Stats.Weight]);
            Assert.AreEqual(287.6, reading.Values[Stats.MeleeDamageMultiplier]);
            Assert.AreEqual(9300, reading.Values[Stats.Torpidity]);
            Assert.AreEqual(84, reading.Imprinting);
        }

        [TestMethod]
        public void UnknownCharactersCanBeTaught()
        {
            var template = _templates.Find(1920, 1080);
            var picture = GameScreenPicture.Draw(template, Rows);
            template.RecognitionPatterns.Texts.RemoveAll(t => t.Text == "4");
            template.RecognitionPatterns.TrainingSettings.IsTrainingEnabled = true;
            var unknown = _reader.Read(picture, template).Unknown;
            Assert.IsTrue(unknown.Count > 0);
            foreach (var c in unknown) ScreenReader.Teach(template, c, "4");
            Assert.AreEqual(4200.5, _reader.Read(picture, template).Values[Stats.Health]);

            Assert.IsTrue(_templates.Save(template));
            var saved = new ScreenTemplates(Path.Combine(_folder, "ocr")).Find(1920, 1080);
            Assert.AreEqual(4200.5, _reader.Read(picture, saved).Values[Stats.Health], "saved in the folder of the user");
            _templates.Reset(template);
            Assert.IsFalse(_templates.IsChanged(template));
        }

        [TestMethod]
        public void ATemplateForAnotherResolutionIsCreated()
        {
            Assert.IsNull(_templates.Find(3440, 1440));
            var template = _templates.Create(3440, 1440);
            // the interface is in the center
            Assert.AreEqual(_templates.Find(2560, 1440).UsedLabelRectangles[0].X + (3440 - 2560) / 2, template.UsedLabelRectangles[0].X);
            Assert.AreEqual(187, _reader.Read(GameScreenPicture.Draw(template, Rows), template).Level);
            CollectionAssert.Contains(new ScreenTemplates(Path.Combine(_folder, "ocr")).Resolutions.ToArray(), (3440, 1440));
        }

        [TestMethod]
        public void ReplacementsAreAppliedToNames()
        {
            var template = _templates.Find(1920, 1080);
            var picture = GameScreenPicture.Draw(template, Rows);
            Assert.AreEqual("Test Tribe", _reader.Read(picture, template, replacements: "^Mock@Test\nz@y").Tribe);
            Assert.AreEqual("(", ScreenReader.FindInvalidReplacement("^Mock@Test\n(@y"));
        }

        [TestMethod]
        public void TheSpeciesIsFoundByTheValues()
        {
            var rex = Values.V.Species.First(s => s.name == "Rex" && s.IsDomesticable);
            var creature = new Creature(rex, "Mock", levelsWild: Enumerable.Repeat(20, Stats.StatsCount).ToArray(), levelsDom: new int[Stats.StatsCount], tamingEff: 1);
            creature.RecalculateCreatureValues(null);
            var values = new double?[Stats.StatsCount];
            foreach (var s in Enumerable.Range(0, Stats.StatsCount).Where(rex.DisplaysStat)) values[s] = Math.Round(creature.valuesCurrent[s] * (Stats.IsPercentage(s) ? 100 : 1), 1);
            var reading = new ScreenReading { Level = 400, Values = values, SpeciesName = "Mock" };
            var species = ScreenReader.SpeciesOf(reading, null);
            CollectionAssert.Contains(species.ToArray(), rex);
            Assert.IsTrue(species.Count < Values.V.Species.Count(s => s.IsDomesticable) / 2, species.Count + " possible species");
        }

        [TestMethod]
        [DataRow(0.0)]
        [DataRow(1.0)]
        public void TheLevelsOfAReadCreatureAreFound(double imprinting)
        {
            var rex = Values.V.Species.First(s => s.name == "Rex" && s.IsDomesticable);
            var wild = new int[Stats.StatsCount];
            (wild[Stats.Health], wild[Stats.Stamina], wild[Stats.Food], wild[Stats.Weight], wild[Stats.MeleeDamageMultiplier]) = (30, 22, 25, 21, 31);
            wild[Stats.Torpidity] = wild.Sum();
            // level 88 before taming
            var creature = new Creature(rex, "Mock", levelsWild: wild, levelsDom: new int[Stats.StatsCount], levelsMutated: new int[Stats.StatsCount], tamingEff: 0.96, isBred: imprinting > 0, imprinting: imprinting);
            creature.RecalculateCreatureValues(null);
            var texts = new Dictionary<OcrLabels, string> { [OcrLabels.Level] = "LEVEL:" + creature.Level, [OcrLabels.NameSpecies] = "Mock (Rex)" };
            var row = 0;
            foreach (var s in ScreenReader.RowsOf(rex))
                texts[(OcrLabels)row++] = FormattableString.Invariant($"{creature.valuesCurrent[s] * (Stats.IsPercentage(s) ? 100 : 1):0.0}") + (Stats.IsPercentage(s) ? "%" : null);
            if (imprinting > 0) texts[(OcrLabels)row] = "100.0%";

            var template = _templates.Find(1920, 1080);
            var values = _reader.Read(GameScreenPicture.Draw(template, texts), template).ToValues(rex, false);
            var draft = new ExtractionDiagnosisService(new CreatureImportService(new ExtractionService(), new MutationResolutionService()), _library).Prepare(values, null, false);
            Assert.IsTrue(draft.Outcome.Success);
            Assert.AreEqual(30, draft.Levels[Stats.Health].Wild + draft.Levels[Stats.Health].Mutated);
            Assert.AreEqual(imprinting > 0 ? CreatureOrigin.Bred : CreatureOrigin.Tamed, draft.Origin);
        }

        [TestMethod]
        public void PicturesCanBeSavedAsBmp()
        {
            var image = new ScreenImage(3, 2, Enumerable.Range(0, 24).Select(i => (byte)i).ToArray());
            CollectionAssert.AreEqual(image.Pixels, ScreenImage.FromBmp(image.ToBmp()).Pixels);
            CollectionAssert.AreEqual(new byte[] { 16, 17, 18, 19, 20, 21, 22, 23 }, image.Crop(new System.Drawing.Rectangle(1, 1, 9, 9)).Pixels);
            Assert.IsNull(image.Crop(new System.Drawing.Rectangle(5, 0, 2, 2)));
        }

        [TestMethod]
        public void CharactersOfAFontAreLearned()
        {
            var template = _templates.Find(1920, 1080);
            Assert.IsTrue(ScreenReader.CharactersOf(template).Any(c => c.height == template.UsedLabelRectangles[(int)OcrLabels.NameSpecies].Height && c.characters.Contains('a')));
            // two shapes next to each other are not one character
            Assert.IsFalse(_reader.Teach(template, Picture((2, 4, 3, 12), (10, 4, 3, 12)), "Ω"));
            Assert.IsFalse(_reader.Teach(template, Picture(), "Ω"));
            // an unusual shape, so no known character is similar
            var shape = Picture((2, 4, 14, 2), (2, 6, 2, 8), (14, 6, 2, 8), (2, 14, 14, 2), (8, 8, 2, 6));
            Assert.IsTrue(_reader.Teach(template, shape, "Ω"));
            Assert.AreEqual(1, template.RecognitionPatterns.Texts.Single(x => x.Text == "Ω").Patterns.Count);
            Assert.IsTrue(_reader.Teach(template, shape, "Ω"));
            Assert.AreEqual(1, template.RecognitionPatterns.Texts.Single(x => x.Text == "Ω").Patterns.Count);

            static ScreenImage Picture(params (int x, int y, int width, int height)[] parts)
            {
                const int size = 20;
                var pixels = new byte[size * size * 4];
                foreach (var (x, y, width, height) in parts)
                    for (var j = y; j < y + height; j++) pixels.AsSpan((j * size + x) * 4, width * 4).Fill(255);
                return new ScreenImage(size, size, pixels);
            }
        }
    }
}
