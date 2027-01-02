using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;

namespace ASB.Application
{
    /// <param name="Results">Index of the result for each ambiguous stat.</param>
    /// <param name="Levels">Levels of each ambiguous stat.</param>
    public sealed record LevelCombination(IReadOnlyDictionary<int, int> Results, IReadOnlyDictionary<int, StatResult> Levels);

    /// <summary>
    /// Some values can be the result of different levels. Usually only a few combinations of the stats match the total level,
    /// so the user can choose between these instead of choosing in each stat.
    /// </summary>
    public sealed class CombinationService
    {
        private const int MaxTested = 5000;

        private readonly CreatureImportService _import;

        public CombinationService(CreatureImportService import) => _import = import;

        /// <summary>
        /// Uses the only combination that is possible, so the user isn't asked about single stats.
        /// </summary>
        public void ChooseIfOnlyOne(CreatureDraft draft, CreatureCollection library)
        {
            if (draft?.Outcome is not { Success: true, HasUniqueResults: false } outcome || Find(draft, library, 1) is not { Count: 1 } combinations) return;
            foreach (var (stat, result) in combinations[0].Results) _import.Choose(draft, stat, result, library);
            foreach (var stat in combinations[0].Results.Keys) outcome.Levels[stat].State = StatState.Unique;
        }

        /// <returns>Null if there are more combinations than the maximum.</returns>
        public IReadOnlyList<LevelCombination> Find(CreatureDraft draft, CreatureCollection library, int max)
        {
            var outcome = draft.Outcome;
            var stats = Enumerable.Range(0, Stats.StatsCount).Where(s => outcome.Levels[s].State == StatState.Ambiguous).ToArray();
            if (stats.Length == 0 || stats.Aggregate(1L, (n, s) => n * outcome.ResultsOf(s).Count) > MaxTested) return null;

            var before = stats.ToDictionary(s => s, outcome.ChosenResultOf);
            var found = new List<LevelCombination>();
            try
            {
                foreach (var indices in Product(stats.Select(s => outcome.ResultsOf(s).Count).ToArray()))
                {
                    var levels = stats.Select((s, i) => outcome.ResultsOf(s)[indices[i]]).ToArray();
                    if (!SameEffectiveness(levels)) continue;
                    for (var i = 0; i < stats.Length; i++)
                        if (outcome.ChosenResultOf(stats[i]) != indices[i]) _import.Choose(draft, stats[i], indices[i], library);
                    if (!outcome.IsConsistent) continue;

                    if (found.Count == max) return null;
                    found.Add(new LevelCombination(stats.Select((s, i) => (s, indices[i])).ToDictionary(x => x.s, x => x.Item2),
                        stats.Select((s, i) => (s, levels[i])).ToDictionary(x => x.s, x => x.Item2)));
                }
            }
            finally
            {
                foreach (var (stat, index) in before) _import.Choose(draft, stat, index, library);
            }
            return found;
        }

        /// <summary>
        /// The taming effectiveness of a creature is the same in all stats.
        /// </summary>
        private static bool SameEffectiveness(IEnumerable<StatResult> levels)
        {
            var ranges = levels.Select(l => l.Te).Where(te => te.Max >= 0).ToArray();
            return ranges.Length < 2 || ranges.Max(te => te.Min) <= ranges.Min(te => te.Max);
        }

        private static IEnumerable<int[]> Product(int[] counts)
        {
            var indices = new int[counts.Length];
            while (true)
            {
                yield return indices;
                var i = counts.Length - 1;
                while (i >= 0 && ++indices[i] == counts[i]) indices[i--] = 0;
                if (i < 0) yield break;
            }
        }
    }
}
