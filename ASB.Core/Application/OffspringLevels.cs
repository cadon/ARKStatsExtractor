using System;
using System.Collections.Generic;
using System.Linq;

namespace ASB.Application
{
    /// <summary>
    /// How probable the levels of an offspring are.
    /// </summary>
    public static class OffspringLevels
    {
        /// <summary>
        /// Probability of each possible level at birth, without new mutations. Sorted by level.
        /// </summary>
        public static IReadOnlyList<(int level, double probability)> Of(PairSuggestion pair)
        {
            var levels = new SortedDictionary<int, double> { [1] = 1 };
            foreach (var s in pair.Stats)
            {
                var next = new SortedDictionary<int, double>();
                foreach (var (level, probability) in levels)
                {
                    Add(next, level + Math.Max(0, s.Best) + s.BestMutated, probability * s.Chance);
                    if (s.Chance < 1) Add(next, level + Math.Max(0, s.Other) + s.OtherMutated, probability * (1 - s.Chance));
                }
                levels = next;
            }
            return levels.Select(l => (l.Key, l.Value)).ToArray();
        }

        private static void Add(SortedDictionary<int, double> levels, int level, double probability) =>
            levels[level] = levels.GetValueOrDefault(level) + probability;
    }
}
