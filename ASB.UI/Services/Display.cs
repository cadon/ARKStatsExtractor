using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Names and formats of the values of a creature in the language of the user.
    /// </summary>
    public sealed class Display
    {
        /// <summary>
        /// Order of the stats like in the inventory of the game.
        /// </summary>
        public static readonly int[] StatOrder =
        {
            Stats.Health, Stats.Stamina, Stats.Oxygen, Stats.Food, Stats.Water, Stats.Weight, Stats.MeleeDamageMultiplier,
            Stats.SpeedMultiplier, Stats.CraftingSpeedMultiplier, Stats.TemperatureFortitude, Stats.Temperature, Stats.Torpidity
        };

        /// <summary>
        /// Stats of the library table. Others are rarely used.
        /// </summary>
        public static readonly int[] MainStats = { Stats.Health, Stats.Stamina, Stats.Oxygen, Stats.Food, Stats.Weight, Stats.MeleeDamageMultiplier };

        private readonly Texts _texts;

        public Display(Texts texts) => _texts = texts;

        private CultureInfo Culture => _texts.Culture;

        /// <summary>
        /// Stats with levels that can be inherited.
        /// </summary>
        public static IEnumerable<int> InheritableStats(Species species) =>
            StatOrder.Where(s => s != Stats.Torpidity && species.UsesStat(s) && species.CanLevelUpWildOrHaveMutations(s));

        /// <summary>
        /// Some species use other names, e.g. charge instead of stamina.
        /// </summary>
        public string Stat(int stat, Species species = null)
        {
            if (species?.statNames != null && species.statNames.TryGetValue(stat.ToString(), out var name) && !string.IsNullOrEmpty(name)) return name;
            return stat switch
            {
                Stats.Health => _texts["Vida"],
                Stats.Stamina => _texts["Energia"],
                Stats.Torpidity => _texts["Torpor"],
                Stats.Oxygen => _texts["Oxigênio"],
                Stats.Food => _texts["Comida"],
                Stats.Water => _texts["Água"],
                Stats.Temperature => _texts["Temperatura"],
                Stats.Weight => _texts["Peso"],
                Stats.MeleeDamageMultiplier => _texts["Dano"],
                Stats.SpeedMultiplier => _texts["Velocidade"],
                Stats.TemperatureFortitude => _texts["Resistência térmica"],
                Stats.CraftingSpeedMultiplier => _texts["Fabricação"],
                _ => stat.ToString(Culture)
            };
        }

        public string StatNames(IEnumerable<int> stats, Species species = null) => _texts.List(stats.Select(s => Stat(s, species)));

        /// <summary>
        /// Name with the variant and the mod. The suffix of Ascended is only useful if the library has species of both games.
        /// </summary>
        public static string Species(Species species) => species.Mod?.Id == Ark.Asa ? species.DescriptiveName : species.DescriptiveNameAndMod;

        /// <summary>
        /// Temperature range, given in degree Celsius.
        /// </summary>
        public string Temperature(double min, double max, bool celsius)
        {
            double Convert(double t) => celsius ? t : t * 9 / 5 + 32;
            return $"{Number(Convert(min))} – {Number(Convert(max))} {(celsius ? "°C" : "°F")}";
        }

        public string Number(double value, int decimals = 1) => value.ToString("#,0." + new string('#', decimals), Culture);

        public string StatValue(int stat, double value) => Stats.IsPercentage(stat) ? Number(value * 100) + "%" : Number(value);

        public string Percent(double value)
        {
            var percent = value * 100;
            return percent.ToString(percent is > 0 and < 10 ? "0.#" : "0", Culture) + "%";
        }

        /// <summary>
        /// One decimal, because growing can take days. Only an adult creature has 100%.
        /// </summary>
        public string GrowthPercent(double value) => (Math.Floor(value * 1000) / 10).ToString("0.0", Culture) + "%";

        /// <summary>
        /// Percentage with two decimals, for the small values per level.
        /// </summary>
        public string Percent2(double value) => Number(value * 100, 2) + "%";

        public string Sex(Sex sex) => sex switch
        {
            ARKBreedingStats.Library.Sex.Female => _texts["Fêmea"],
            ARKBreedingStats.Library.Sex.Male => _texts["Macho"],
            _ => _texts["Sexo não informado"]
        };

        public string Status(CreatureStatus status) => status switch
        {
            CreatureStatus.Available => _texts["Disponível"],
            CreatureStatus.Cryopod => _texts["Em criopod"],
            CreatureStatus.Obelisk => _texts["No obelisco"],
            CreatureStatus.Dead => _texts["Morta"],
            _ => _texts["Indisponível"]
        };

        public string Origin(CreatureOrigin origin) => origin switch
        {
            CreatureOrigin.Wild => _texts["Selvagem"],
            CreatureOrigin.Tamed => _texts["Domada"],
            _ => _texts["Criada por você"]
        };

        public static CreatureOrigin OriginOf(Creature c) => c.isBred ? CreatureOrigin.Bred : c.isDomesticated ? CreatureOrigin.Tamed : CreatureOrigin.Wild;

        /// <summary>
        /// e.g. "2 d 3 h", "3 h 20 min", "45 s"
        /// </summary>
        public string Duration(TimeSpan time) => Duration(time, 2);

        /// <summary>
        /// Duration down to the seconds, for remaining times that are displayed again every second.
        /// </summary>
        public string Countdown(TimeSpan time) => Duration(time, 4);

        private string Duration(TimeSpan time, int units)
        {
            if (time <= TimeSpan.Zero) return _texts["agora"];
            var parts = new (int value, string unit)[] { ((int)time.TotalDays, "d"), (time.Hours, "h"), (time.Minutes, "min"), (time.Seconds, "s") };
            var first = Array.FindIndex(parts, p => p.value > 0);
            return first < 0 ? "1 s" : string.Join(" ", parts.Skip(first).Take(units).Where(p => p.value > 0).Select(p => $"{p.value} {p.unit}"));
        }

        public string Date(DateTime date)
        {
            var time = date.ToString("t", Culture);
            var days = (date.Date - DateTime.Today).Days;
            return days switch
            {
                0 => _texts["Hoje, {0}", time],
                1 => _texts["Amanhã, {0}", time],
                -1 => _texts["Ontem, {0}", time],
                _ => $"{date.ToString("d", Culture)}, {time}"
            };
        }

        /// <summary>
        /// Wild levels and mutations, i.e. the levels the offspring can inherit.
        /// </summary>
        public static int InheritableLevel(Creature c, int stat) => Math.Max(0, c.levelsWild[stat]) + MutationLevel(c, stat);

        public static int MutationLevel(Creature c, int stat) => c.levelsMutated?[stat] ?? 0;

        /// <summary>
        /// Wild and mutation levels, e.g. "45+2".
        /// </summary>
        public static string SplitLevel(int wild, int mutated) => mutated > 0 ? $"{Math.Max(0, wild)}+{mutated}" : Math.Max(0, wild).ToString();

        /// <summary>
        /// Numbers can be entered with comma or point as decimal separator, e.g. "9.460", "9460,5" or "1,234.5".
        /// </summary>
        public bool TryParse(string text, out double value)
        {
            value = 0;
            text = text?.Trim().TrimEnd('%').Replace(" ", string.Empty).Replace("\u00a0", string.Empty);
            if (string.IsNullOrEmpty(text)) return false;

            var (point, comma) = (text.LastIndexOf('.'), text.LastIndexOf(','));
            var decimalSeparator = point >= 0 && comma >= 0 ? point > comma ? '.' : ','
                : point < 0 && comma < 0 ? '\0'
                : IsGrouping(text, point >= 0 ? '.' : ',') ? '\0'
                : point >= 0 ? '.' : ',';
            var normalized = new string(text.Where(c => c == decimalSeparator || c is not ('.' or ',')).ToArray()).Replace(',', '.');
            return double.TryParse(normalized, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>
        /// "9.460" is 9460 for someone who uses the comma for decimals. The game displays at most one decimal digit, so three digits are a group in any language.
        /// </summary>
        private static bool IsGrouping(string text, char separator)
        {
            var parts = text.TrimStart('-').Split(separator);
            return parts[0].Length is > 0 and <= 3 && parts[0] != "0" && parts.Skip(1).All(p => p.Length == 3);
        }
    }
}
