using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.Properties;
using ARKBreedingStats.species;

namespace ASB.Application
{
    /// <summary>
    /// The values of a creature only reveal the sum of its wild and mutated levels. The levels of its parents allow to separate them (ASA only).
    /// </summary>
    public sealed class MutationResolutionService
    {
        private const int MaxNewMutationLevels = Ark.MutationRolls * Ark.LevelsAddedPerMutation;

        private readonly record struct Inheritance(int Wild, int Mutated, int NewLevels);

        /// <summary>
        /// Separates the levels if there is only one possibility.
        /// </summary>
        /// <param name="mutationsMaternal">Mutation counter of the creature.</param>
        /// <param name="existing">The creature in the library, if it was imported before.</param>
        /// <returns>True if levels were changed.</returns>
        public bool Resolve(ExtractionOutcome outcome, Creature mother, Creature father, int mutationsMaternal, int mutationsPaternal, Creature existing, CreatureCollection library)
        {
            ArgumentNullException.ThrowIfNull(outcome);
            if (!Settings.Default.MoveMutationLevelsOnExtractionIfUnique || library.Game == Ark.Ase) return false;

            // without mutation levels it's not known if there are none or if they could not be separated before
            var isKnown = HasMutationLevels(existing);
            var changed = isKnown
                ? UseKnownMutations(outcome.Levels, existing.levelsMutated)
                : HasReliableMutations(mother) && HasReliableMutations(father)
                  && DeriveFromParents(outcome.Levels, mother, father, NewMutations(mother, father, mutationsMaternal, mutationsPaternal));

            if (!changed) return false;
            foreach (var (levels, s) in outcome.Levels.Select((levels, s) => (levels, s)))
                if (outcome.Request.Species.UsesStat(s) && levels.Wild >= 0) levels.BreedingValue = ExtractionService.BreedingValue(outcome.Request.Species, s, levels);
            outcome.MutationsFromParents = !isKnown;
            return true;
        }

        /// <summary>
        /// Separates the levels of a creature in the library, e.g. because its parents were added after it. Known mutation levels are not changed.
        /// </summary>
        /// <returns>True if levels were changed.</returns>
        public static bool Resolve(Creature creature, CreatureCollection library)
        {
            ArgumentNullException.ThrowIfNull(creature);
            if (!Settings.Default.MoveMutationLevelsOnExtractionIfUnique || library.Game == Ark.Ase || creature.levelsWild == null || HasMutationLevels(creature)
                || !HasReliableMutations(creature.Mother) || !HasReliableMutations(creature.Father)) return false;

            var combination = Combine(creature.levelsWild, creature.Mother, creature.Father, NewMutations(creature.Mother, creature.Father, creature.mutationsMaternal, creature.mutationsPaternal));
            if (combination == null || combination.All(i => i.Mutated == 0)) return false;
            creature.levelsWild = combination.Select(i => i.Wild).ToArray();
            creature.levelsMutated = combination.Select(i => i.Mutated).ToArray();
            creature.RecalculateCreatureValues(library.getWildLevelStep());
            return true;
        }

        private static bool HasMutationLevels(Creature creature) => creature?.levelsMutated?.Any(l => l > 0) == true;

        private static int NewMutations(Creature mother, Creature father, int mutationsMaternal, int mutationsPaternal) =>
            Math.Max(mutationsMaternal - mother.Mutations, 0) + Math.Max(mutationsPaternal - father.Mutations, 0);

        private static bool UseKnownMutations(StatLevels[] levels, int[] knownMutations)
        {
            var changed = false;
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                if (knownMutations[s] <= 0 || levels[s].Wild < knownMutations[s]) continue;
                levels[s].Mutated = knownMutations[s];
                levels[s].Wild -= knownMutations[s];
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// ARK doesn't always export the mutation counter. A counter of 0 is only reliable if there is a hint that the information is complete.
        /// </summary>
        private static bool HasReliableMutations(Creature creature) =>
            creature?.levelsWild != null
            && (creature.Mutations > 0
                || creature.motherGuid != Guid.Empty || creature.fatherGuid != Guid.Empty
                // tamed, i.e. it has no ancestors
                || (!string.IsNullOrEmpty(creature.tribe) && string.IsNullOrEmpty(creature.imprinterName)));

        private static bool DeriveFromParents(StatLevels[] levels, Creature mother, Creature father, int newMutations)
        {
            var combination = Combine(levels.Select(l => l.Wild).ToArray(), mother, father, newMutations);
            if (combination == null) return false;

            for (var s = 0; s < Stats.StatsCount; s++)
            {
                levels[s].Wild = combination[s].Wild;
                levels[s].Mutated = combination[s].Mutated;
                if (levels[s].State == StatState.Ambiguous) levels[s].State = StatState.Unique;
            }
            return true;
        }

        /// <param name="levels">Sum of the wild and mutation levels of each stat.</param>
        /// <returns>Null if there is no or more than one possibility.</returns>
        private static Inheritance[] Combine(int[] levels, Creature mother, Creature father, int newMutations)
        {
            var possibilities = Enumerable.Range(0, Stats.StatsCount).Select(s => PossibleInheritances(s, levels[s], mother, father)).ToArray();
            return possibilities.Any(p => p.Count == 0) ? null
                : possibilities.All(p => p.Count == 1) ? possibilities.Select(p => p[0]).ToArray()
                : OnlyCombinationWithSum(possibilities, newMutations * Ark.LevelsAddedPerMutation);
        }

        /// <summary>
        /// The wild levels are inherited from one of the parents. More levels than this parent has are new mutations.
        /// </summary>
        private static List<Inheritance> PossibleInheritances(int stat, int levels, Creature mother, Creature father)
        {
            if (stat == Stats.Torpidity) return new List<Inheritance> { new(levels, 0, 0) };

            var wild = new[] { mother.levelsWild[stat], father.levelsWild[stat] };
            var mutated = new[] { mother.levelsMutated?[stat] ?? 0, father.levelsMutated?[stat] ?? 0 };
            return new[] { From(wild.Min(), mutated.Min()), From(wild.Max(), mutated.Max()) }
                .Distinct()
                .Where(i => i.NewLevels is >= 0 and <= MaxNewMutationLevels && i.NewLevels % Ark.LevelsAddedPerMutation == 0)
                .ToList();

            Inheritance From(int parentWild, int parentMutated)
            {
                var newLevels = levels - parentWild - parentMutated;
                return new Inheritance(parentWild, parentMutated + newLevels, newLevels);
            }
        }

        /// <returns>Null if several combinations are possible.</returns>
        private static Inheritance[] OnlyCombinationWithSum(List<Inheritance>[] possibilities, int newLevels)
        {
            var combinations = possibilities.CartesianProduct().Where(c => c.Sum(i => i.NewLevels) == newLevels).Take(2).ToArray();
            return combinations.Length == 1 ? combinations[0].ToArray() : null;
        }
    }
}
