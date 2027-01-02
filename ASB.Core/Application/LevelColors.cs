using System;
using System.Text.RegularExpressions;
using ARKBreedingStats.species;

namespace ASB.Application
{
    /// <summary>
    /// Scale of colors for levels, from the lowest to the highest one.
    /// </summary>
    public sealed class LevelColors
    {
        public const string DefaultLow = "#e5484d";
        public const string DefaultHigh = "#30a46c";
        private static readonly Regex Color = new("^#[0-9a-fA-F]{6}$");

        public int From { get; set; }
        public int To { get; set; } = 50;
        public string Low { get; set; } = DefaultLow;
        public string High { get; set; } = DefaultHigh;

        /// <summary>
        /// Other colors for odd levels, e.g. to breed only even levels.
        /// </summary>
        public bool HasOdd { get; set; }
        public string OddLow { get; set; } = "#8e4ec6";
        public string OddHigh { get; set; } = "#0091ff";

        /// <summary>
        /// Other colors for levels with mutations.
        /// </summary>
        public bool HasMutated { get; set; }
        public string MutatedLow { get; set; } = "#00a2c7";
        public string MutatedHigh { get; set; } = "#e93d82";

        /// <returns>Two colors and the position between them, 0 to 1.</returns>
        public (string low, string high, double position) Of(int level, bool isMutated)
        {
            var (low, high) = isMutated && HasMutated ? (MutatedLow, MutatedHigh) : HasOdd && level % 2 == 1 ? (OddLow, OddHigh) : (Low, High);
            // the settings can be from a file of someone else
            return (IsColor(low) ? low : DefaultLow, IsColor(high) ? high : DefaultHigh, To <= From ? level >= To ? 1 : 0 : Math.Clamp((double)(level - From) / (To - From), 0, 1));
        }

        /// <summary>
        /// Key for <see cref="Preferences.LevelColors"/>.
        /// </summary>
        /// <param name="species">Null: all species</param>
        /// <param name="stat">Null: all stats</param>
        public static string KeyOf(Species species, int? stat) => species?.blueprintPath + "#" + stat;

        public static bool IsColor(string text) => text != null && Color.IsMatch(text);

        public LevelColors Copy() => (LevelColors)MemberwiseClone();
    }
}
