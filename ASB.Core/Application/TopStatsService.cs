using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using static ARKBreedingStats.uiControls.StatWeighting;

namespace ASB.Application
{
    /// <summary>
    /// Finds the best levels of each species and marks the creatures that have them.
    /// </summary>
    public sealed class TopStatsService
    {
        private readonly Preferences _preferences;

        public TopStatsService(Preferences preferences) => _preferences = preferences;

        public void Update(CreatureCollection library)
        {
            library.TopLevels.Clear();
            var considered = Enumerable.Range(0, Stats.StatsCount).Select(s => _preferences.ConsideredStats.Contains(s)).ToArray();

            foreach (var species in library.creatures.Select(c => c.Species).Where(s => s != null).Distinct().ToArray())
            {
                var creatures = library.GetSpeciesCompatibleCreatures(species);
                if (creatures.Count > 0)
                    library.TopLevels[species] = Update(species, creatures, considered);
            }

            foreach (var creature in library.creatures)
                if (creature.Species != null && !creature.flags.HasFlag(CreatureFlags.Placeholder))
                    creature.SetTopStatCount(considered, ARKBreedingStats.Properties.Settings.Default.ConsiderWastedStatsForTopCreatures);
        }

        private TopLevels Update(Species species, List<Creature> creatures, bool[] considered)
        {
            var (weights, oddEven) = _preferences.StatWeightsOf(species);
            var usedStats = Enumerable.Range(0, Stats.StatsCount).Where(species.UsesStat).ToArray();
            var breedable = creatures.Where(c => c.Status is CreatureStatus.Available or CreatureStatus.Cryopod or CreatureStatus.Obelisk).ToArray();

            foreach (var c in creatures)
            {
                c.ResetTopStats();
                c.ResetTopMutationStats();
            }

            var top = new TopLevels
            {
                WildLevelsHighest = Enumerable.Repeat(-1, Stats.StatsCount).ToArray(),
                WildLevelsLowest = Enumerable.Repeat(-1, Stats.StatsCount).ToArray(),
                MutationLevelsHighest = new int[Stats.StatsCount],
                MutationLevelsLowest = new int[Stats.StatsCount],
                MinLevelForTopCreature = 1
            };

            foreach (var s in usedStats)
            {
                var preference = PreferenceOf(weights[s]);
                if (preference == StatValuePreference.Indifferent) continue;

                var known = breedable.Where(c => c.levelsWild[s] >= 0).ToArray();
                if (known.Length > 0) top.WildLevelsLowest[s] = known.Min(c => c.levelsWild[s]);
                // the preference for odd or even levels only affects high levels
                top.WildLevelsHighest[s] = known.Where(c => preference == StatValuePreference.Low || Matches(oddEven[s], c.levelsWild[s]))
                    .Select(c => c.levelsWild[s]).DefaultIfEmpty(-1).Max();
                if (preference == StatValuePreference.High)
                    top.MutationLevelsHighest[s] = breedable.Select(c => c.levelsMutated?[s] ?? 0).DefaultIfEmpty(0).Max();

                var bestWild = preference == StatValuePreference.High ? top.WildLevelsHighest[s] : top.WildLevelsLowest[s];
                foreach (var c in known.Where(c => c.levelsWild[s] == bestWild)) c.SetTopStat(s, true);

                foreach (var c in breedable.Where(c => c.levelsMutated != null))
                    if (preference == StatValuePreference.High ? c.levelsMutated[s] > 0 && c.levelsMutated[s] == top.MutationLevelsHighest[s] : c.levelsMutated[s] == 0)
                        c.SetTopMutationStat(s, true);

                if (s != Stats.Torpidity) top.MinLevelForTopCreature += Math.Max(0, bestWild);
            }

            SetPotential(creatures, usedStats.Where(s => considered[s]).ToArray(), weights, top);
            return top;
        }

        /// <summary>
        /// Potential of a creature: its levels compared to the best levels of the species, in permille.
        /// </summary>
        private static void SetPotential(List<Creature> creatures, int[] stats, double[] weights, TopLevels top)
        {
            var bestSum = stats.Sum(s => PreferenceOf(weights[s]) switch
            {
                StatValuePreference.High => Math.Max(0, top.WildLevelsHighest[s]) + top.MutationLevelsHighest[s],
                StatValuePreference.Low when top.WildLevelsHighest[s] > 0 && top.WildLevelsLowest[s] >= 0 => top.WildLevelsHighest[s] - top.WildLevelsLowest[s],
                _ => 0
            });
            if (bestSum <= 0) return;

            foreach (var c in creatures.Where(c => c.levelsWild != null))
            {
                var sum = stats.Sum(s => PreferenceOf(weights[s]) switch
                {
                    StatValuePreference.High => Math.Max(0, c.levelsWild[s]) + (c.levelsMutated?[s] ?? 0),
                    StatValuePreference.Low when c.levelsWild[s] >= 0 => top.WildLevelsHighest[s] - c.levelsWild[s] - (c.levelsMutated?[s] ?? 0),
                    _ => 0
                });
                c.topness = (short)(1000 * sum / bestSum);
            }
        }

        private static StatValuePreference PreferenceOf(double weight) =>
            weight > 0 ? StatValuePreference.High : weight < 0 ? StatValuePreference.Low : StatValuePreference.Indifferent;

        private static bool Matches(StatValueEvenOdd oddEven, int level) => oddEven switch
        {
            StatValueEvenOdd.Odd => level % 2 == 1,
            StatValueEvenOdd.Even => level % 2 == 0,
            _ => true
        };
    }
}
