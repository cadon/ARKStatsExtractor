using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.ocr;
using ARKBreedingStats.ocr.PatternMatching;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using static ARKBreedingStats.ocr.OcrTemplate;

namespace ASB.Application
{
    /// <param name="Area">Position on the screen.</param>
    /// <param name="Text">Recognized characters.</param>
    public sealed record ScreenText(OcrLabels Label, Rectangle Area, string Text);

    /// <summary>
    /// A character that is not in the template.
    /// </summary>
    public sealed record UnknownCharacter(bool[,] Pixels, byte Offset);

    /// <summary>
    /// What was read from the inventory of a creature.
    /// </summary>
    public sealed class ScreenReading
    {
        public int Level { get; init; }

        /// <summary>
        /// Values like the game displays them, i.e. 150 for 150 %. Null for stats that are not displayed or not readable.
        /// </summary>
        public double?[] Values { get; init; }

        /// <summary>
        /// In percent, null if the creature is not imprinted.
        /// </summary>
        public double? Imprinting { get; init; }
        public string Name { get; init; }
        public string SpeciesName { get; init; }
        public Sex Sex { get; init; }
        public string Owner { get; init; }
        public string Tribe { get; init; }
        public IReadOnlyList<ScreenText> Texts { get; init; }
        public IReadOnlyList<UnknownCharacter> Unknown { get; init; }

        public bool HasCreature => Level > 0 && Values[Stats.Health] > 0;

        public CreatureValues ToValues(Species species, bool ignoreImprinting)
        {
            var isBred = !ignoreImprinting && Imprinting != null;
            return new CreatureValues
            {
                Species = species,
                name = Name,
                sex = Sex,
                owner = Owner,
                tribe = Tribe,
                level = Level,
                // a wild creature has no inventory
                isTamed = true,
                isBred = isBred,
                imprintingBonus = isBred ? Imprinting.Value / 100 : 0,
                tamingEffMin = 0,
                tamingEffMax = 1,
                statValues = Values.Select((v, s) => (v ?? 0) / (Stats.IsPercentage(s) ? 100 : 1)).ToArray()
            };
        }
    }

    /// <summary>
    /// Reads the inventory of a creature from a picture of the game. The characters are recognized by the original <see cref="PatternOcr"/>.
    /// </summary>
    public sealed class ScreenReader
    {
        public const byte DefaultWhiteThreshold = 160;

        /// <summary>
        /// Order on the screen. Creatures that don't need oxygen have no line for it.
        /// </summary>
        private static readonly int[] StatOfRow = { Stats.Health, Stats.Stamina, Stats.Oxygen, Stats.Food, Stats.Weight, Stats.MeleeDamageMultiplier, Stats.SpeedMultiplier, Stats.Torpidity };
        public static int StatOf(OcrLabels label) => StatOfRow[(int)label];

        /// <summary>
        /// Stats in the order the game displays them.
        /// </summary>
        public static IEnumerable<int> RowsOf(Species species) => StatOfRow.Where(s => s != Stats.Oxygen || species.DisplaysStat(Stats.Oxygen));

        private const int OxygenRow = (int)OcrLabels.Oxygen;
        private const int WeightRow = (int)OcrLabels.Weight;
        private const int RowCount = (int)OcrLabels.Imprinting + 1;
        private const string UnknownMark = "�";

        private static readonly Regex NumberPattern = new(@"(?:[\d.,%\/]*\/)?(\d+[\.,']?\d?)(%)?\.?");
        private static readonly Regex LevelPattern = new(@".*\D(\d+)");
        private static readonly Regex NamePattern = new(@".*?([♂♀])?[_.,-\/\\]*([^♂♀]+?)(?:[\(\[]([^\[\(\]\)]+)[\)\]]$|$)");
        private static readonly Regex Border = new(@"^[_\/\\]*(.*?)[_\/\\]*$");

        // the recognition uses static fields
        private readonly object _lock = new();

        /// <param name="replacements">Lines "regular expression@replacement", used for the names.</param>
        public ScreenReading Read(ScreenImage image, OcrTemplate template, byte whiteThreshold = DefaultWhiteThreshold, string replacements = null)
        {
            lock (_lock)
            {
                ArkOcr.Ocr.ocrConfig = template;
                HammingWeight.InitializeBitCounts();
                RecognitionTrainingForm.Unknown.Clear();

                var texts = new List<ScreenText>();
                foreach (var label in Enum.GetValues<OcrLabels>())
                {
                    var settings = template.RecognitionPatterns.TrainingSettings;
                    if (label == OcrLabels.NameSpecies && settings.SkipName || label == OcrLabels.Tribe && settings.SkipTribe || label == OcrLabels.Owner && settings.SkipOwner) continue;
                    var area = template.UsedLabelRectangles.ElementAtOrDefault((int)label);
                    if (area.IsEmpty) continue;
                    var isNumber = label <= OcrLabels.Level;
                    texts.Add(new ScreenText(label, area, Border.Replace(ReadText(image, area, isNumber, whiteThreshold), "$1")));
                }

                var rows = Enumerable.Range(0, RowCount).Select(i => TextOf((OcrLabels)i).Trim('.')).ToList();
                // the first value with "%" is the damage
                if (NumberPattern.Match(rows[WeightRow]).Groups[2].Success)
                {
                    rows.Insert(OxygenRow, string.Empty);
                    rows.RemoveAt(RowCount);
                }
                var values = new double?[Stats.StatsCount];
                for (var i = 0; i < StatOfRow.Length; i++) values[StatOfRow[i]] = NumberOf(rows[i]);

                var name = NamePattern.Match(TextOf(OcrLabels.NameSpecies));
                var species = name.Groups[3].Length > 0 ? name.Groups[3].Value : name.Groups[2].Value;
                var rules = RulesOf(replacements).ToArray();
                return new ScreenReading
                {
                    Level = LevelPattern.Match(TextOf(OcrLabels.Level).Replace(".", ": ")) is { Success: true } level && int.TryParse(level.Groups[1].Value, out var l) ? l : 0,
                    Values = values,
                    Imprinting = NumberOf(rows[RowCount - 1]),
                    Name = Clean(name.Groups[2].Value),
                    // an I between small letters is a wrong l
                    SpeciesName = Clean(Regex.Replace(Regex.Replace(species, "[^a-zA-Z]", string.Empty), "(?<=[a-z])I(?=[a-z])", "l")),
                    Sex = name.Groups[1].Value switch { "♀" => Sex.Female, "♂" => Sex.Male, _ => Sex.Unknown },
                    Owner = Clean(TextOf(OcrLabels.Owner)),
                    Tribe = Clean(TextOf(OcrLabels.Tribe)),
                    Texts = texts,
                    Unknown = RecognitionTrainingForm.Unknown.Select(c => new UnknownCharacter(c.Pattern, c.YOffset)).DistinctBy(c => new Pattern(c.Pixels, c.Offset).ToString()).ToArray()
                };

                string TextOf(OcrLabels label) => texts.Find(t => t.Label == label)?.Text ?? string.Empty;

                string Clean(string text)
                {
                    text = text.Replace(UnknownMark, string.Empty).Trim();
                    foreach (var (search, replacement) in rules) text = search.Replace(text, replacement);
                    return text;
                }
            }
        }

        /// <summary>
        /// Checks only the level, because this is done often.
        /// </summary>
        public bool ShowsInventory(ScreenImage image, OcrTemplate template, byte whiteThreshold = DefaultWhiteThreshold)
        {
            lock (_lock)
            {
                ArkOcr.Ocr.ocrConfig = template;
                HammingWeight.InitializeBitCounts();
                var isShown = Regex.IsMatch(ReadText(image, template.UsedLabelRectangles[(int)OcrLabels.Level], true, whiteThreshold), @":\d+$");
                RecognitionTrainingForm.Unknown.Clear();
                return isShown;
            }
        }

        public static void Teach(OcrTemplate template, UnknownCharacter character, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var pattern = new Pattern(character.Pixels, character.Offset);
            var known = template.RecognitionPatterns.Texts.Find(t => t.Text == text);
            if (known == null) template.RecognitionPatterns.Texts.Add(pattern.CreateTextData(text));
            else if (!known.Patterns.Any(pattern.Equals)) known.Patterns.Add(pattern);
        }

        /// <summary>
        /// Heights of the texts of a template and the characters that can be there.
        /// </summary>
        public static IReadOnlyList<(int height, string characters)> CharactersOf(OcrTemplate template)
        {
            const string statCharacters = "0123456789.,%/";
            const string levelCharacters = "0123456789:LEV";
            // printable ASCII characters
            var all = string.Concat(Enumerable.Range('!', '~' - '!' + 1).Select(c => (char)c));
            return new[] { (OcrLabels.Health, statCharacters), (OcrLabels.Level, levelCharacters), (OcrLabels.NameSpecies, all), (OcrLabels.Tribe, all), (OcrLabels.Owner, all) }
                .Select(l => (template.UsedLabelRectangles[(int)l.Item1].Height, characters: l.Item2)).Where(l => l.Height > 0)
                .GroupBy(l => l.Height, (height, l) => (height, string.Concat(l.SelectMany(x => x.characters).Distinct()))).ToArray();
        }

        /// <summary>
        /// Adds the character of a picture that shows only this one.
        /// </summary>
        /// <returns>False if the picture is empty or the character has separate parts next to each other, these cannot be recognized.</returns>
        public bool Teach(OcrTemplate template, ScreenImage picture, string text)
        {
            lock (_lock)
            {
                // without known characters every part is unknown
                ArkOcr.Ocr.ocrConfig = new OcrTemplate(true);
                HammingWeight.InitializeBitCounts();
                RecognitionTrainingForm.Unknown.Clear();
                ReadText(picture, new Rectangle(0, 0, picture.Width, picture.Height), false, DefaultWhiteThreshold);
                var parts = RecognitionTrainingForm.Unknown.ToArray();
                RecognitionTrainingForm.Unknown.Clear();
                if (parts.Length != 1) return false;
                Teach(template, new UnknownCharacter(parts[0].Pattern, parts[0].YOffset), text);
                return true;
            }
        }

        /// <returns>The rule that is not a regular expression, null if all are valid.</returns>
        public static string FindInvalidReplacement(string replacements)
        {
            foreach (var line in Lines(replacements))
            {
                try { _ = new Regex(line.search); }
                catch (ArgumentException) { return line.search; }
            }
            return null;
        }

        /// <summary>
        /// Species the creature could be, the most likely first. The displayed name is used if it's similar to a species, otherwise the values.
        /// </summary>
        public static IReadOnlyList<Species> SpeciesOf(ScreenReading reading, Species preferred)
        {
            if (Values.V.TryGetSpeciesByName(reading.SpeciesName, out var byName))
                // keep the variant the user selected
                return new[] { preferred?.name == byName.name ? preferred : byName };

            var hasOxygen = reading.Values[Stats.Oxygen] > 0;
            var candidates = Values.V.Species.Where(s => s.IsDomesticable && s.DisplaysStat(Stats.Oxygen) == hasOxygen).ToArray();
            const double minimumSimilarity = 0.5;
            var similar = candidates.Select(s => (species: s, similarity: DiceCoefficient.diceCoefficient(s.name.Replace(" ", string.Empty), reading.SpeciesName)))
                .Where(s => s.similarity > minimumSimilarity).OrderByDescending(s => s.similarity).ThenBy(s => s.species.Mod == null).ThenBy(s => s.species.variants?.Length ?? 0)
                .Select(s => s.species).ToArray();
            if (similar.Length > 0) return similar;
            // the values of an imprinted creature don't allow a conclusion
            if (reading.Imprinting > 0) return preferred == null ? Array.Empty<Species>() : new[] { preferred };

            return candidates.Where(s => IsPossible(s, reading))
                .OrderByDescending(s => s == preferred).ThenByDescending(s => IsLikely(s, reading)).ThenBy(s => s.Mod == null).ThenBy(s => s.variants?.Length ?? 0).ToArray();
        }

        private static bool IsPossible(Species species, ScreenReading reading)
        {
            var healthFactor = species.TamedBaseHealthMultiplier is { } f and < 1 and > 0 ? 1 / f : 1;
            for (var s = 0; s < Stats.StatsCount; s++)
                if (ValueOf(reading, s) is { } value && species.stats[s] is { IncPerWildLevel: > 0 } values && value * (s == Stats.Health ? healthFactor : 1) < values.BaseValue)
                    return false;
            return ValueOf(reading, Stats.Torpidity) is not { } torpidity || (IsLevel(torpidity, species, Stats.Torpidity, reading.Level - 1, 0) || IsLevel(torpidity, species, Stats.Torpidity, reading.Level - 1, species.stats[Stats.Torpidity]?.AddWhenTamed ?? 0));
        }

        /// <summary>
        /// Oxygen is rarely leveled by the player, so it fits to a wild level.
        /// </summary>
        private static bool IsLikely(Species species, ScreenReading reading) => ValueOf(reading, Stats.Oxygen) is not { } oxygen || !species.UsesStat(Stats.Oxygen)
            || IsLevel(oxygen, species, Stats.Oxygen, reading.Level / 2d, species.stats[Stats.Oxygen]?.AddWhenTamed ?? 0);

        private static bool IsLevel(double value, Species species, int stat, double maxLevel, double bonus)
        {
            if (species.stats[stat] is not { IncPerWildLevel: > 0 } values) return true;
            var perLevel = values.BaseValue * values.IncPerWildLevel;
            var level = (value - bonus - values.BaseValue) / perLevel;
            // the game displays one decimal
            var tolerance = 0.06 / perLevel;
            return level > -tolerance && level < maxLevel + tolerance && Math.Abs(level - Math.Round(level)) <= tolerance;
        }

        private static double? ValueOf(ScreenReading reading, int stat) => Stats.IsPercentage(stat) ? reading.Values[stat] / 100 : reading.Values[stat];

        private static string ReadText(ScreenImage image, Rectangle area, bool isNumber, byte whiteThreshold) =>
            image.Crop(area) is { } part ? PatternOcr.ReadImageOcr(new Bitmap(part.Width, part.Height, part.Pixels), isNumber, whiteThreshold) : string.Empty;

        /// <summary>
        /// The last number, e.g. 9460 of "9000/9460".
        /// </summary>
        private static double? NumberOf(string text)
        {
            if (!NumberPattern.IsMatch(text)) return null;
            var parts = text.Split('/', ',', ':');
            var part = parts[^1] == "%" && parts.Length > 1 ? parts[^2] : parts[^1];
            return double.TryParse(PatternOcr.RemoveNonNumeric(part), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : null;
        }

        private static IEnumerable<(Regex search, string replacement)> RulesOf(string replacements) =>
            FindInvalidReplacement(replacements) != null ? Array.Empty<(Regex, string)>() : Lines(replacements).Select(l => (new Regex(l.search, RegexOptions.None, TimeSpan.FromSeconds(1)), l.replacement));

        private static IEnumerable<(string search, string replacement)> Lines(string replacements) => (replacements ?? string.Empty).Split('\n').Select(l => l.TrimEnd('\r'))
            .Select(l => (text: l, at: l.IndexOf('@'))).Where(l => l.at > 0).Select(l => (l.text[..l.at], l.text[(l.at + 1)..]));
    }
}
