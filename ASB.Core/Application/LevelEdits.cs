using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;

namespace ASB.Application
{
    /// <summary>
    /// Wild levels and levels of mutations, written as "40+5".
    /// </summary>
    public readonly record struct SplitLevels(int Wild, int Mutated)
    {
        /// <summary>
        /// Digits for each of the two numbers. A part of asb.js ignores more digits while typing.
        /// </summary>
        private const int MaxDigits = 3;
        private const char Separator = '+';

        /// <summary>
        /// Everything except digits and the first separator is ignored.
        /// </summary>
        /// <returns>Null if there is no number.</returns>
        public static SplitLevels? Parse(string text)
        {
            var parts = (text ?? string.Empty).Split(Separator, 2);
            var (wild, mutated) = (Digits(parts[0]), parts.Length > 1 ? Digits(parts[1]) : string.Empty);
            return wild.Length + mutated.Length == 0 ? null : new SplitLevels(Number(wild), Number(mutated));
        }

        private static string Digits(string text) => string.Concat(text.Where(char.IsAsciiDigit).Take(MaxDigits));

        private static int Number(string digits) => digits.Length == 0 ? 0 : int.Parse(digits);

        /// <param name="stat">Negative wild levels are unknown.</param>
        public static SplitLevels Of(Creature creature, int stat) => new(creature.levelsWild[stat], creature.levelsMutated?[stat] ?? 0);

        /// <returns>Empty if the levels are unknown.</returns>
        public override string ToString() => Wild < 0 ? string.Empty : Mutated > 0 ? $"{Wild}{Separator}{Mutated}" : Wild.ToString();
    }

    /// <summary>
    /// Levels the user entered for several creatures and that are not saved yet. Only the changed stats are kept, so other changes of the creatures don't get lost.
    /// </summary>
    public sealed class LevelEdits
    {
        private readonly Dictionary<Guid, Dictionary<int, SplitLevels>> _edits = new();

        public bool IsChanged(Creature creature, int stat) => _edits.TryGetValue(creature.guid, out var stats) && stats.ContainsKey(stat);

        public SplitLevels Of(Creature creature, int stat) =>
            _edits.TryGetValue(creature.guid, out var stats) && stats.TryGetValue(stat, out var levels) ? levels : SplitLevels.Of(creature, stat);

        /// <summary>
        /// A text without a number changes back to the saved levels.
        /// </summary>
        public void Set(Creature creature, int stat, string text)
        {
            var saved = SplitLevels.Of(creature, stat);
            var levels = SplitLevels.Parse(text) ?? saved;
            if (levels != saved)
            {
                if (!_edits.TryGetValue(creature.guid, out var stats)) _edits[creature.guid] = stats = new();
                stats[stat] = levels;
            }
            else if (_edits.TryGetValue(creature.guid, out var stats) && stats.Remove(stat) && stats.Count == 0) _edits.Remove(creature.guid);
        }

        /// <summary>
        /// The creatures with changes. Creatures that were removed in the meantime are ignored.
        /// </summary>
        public Creature[] ChangedOf(IEnumerable<Creature> creatures) => _edits.Count == 0 ? Array.Empty<Creature>() : creatures.Where(c => _edits.ContainsKey(c.guid)).ToArray();

        /// <summary>
        /// The torpor level is the sum of all wild and mutation levels, so the level of the creature changes too if the sum is another one.
        /// </summary>
        public void ApplyTo(Creature creature)
        {
            if (!_edits.TryGetValue(creature.guid, out var stats)) return;
            // the arrays are replaced, so the old ones can be used to undo it
            var wild = creature.levelsWild.ToArray();
            var mutated = creature.levelsMutated?.ToArray() ?? new int[Stats.StatsCount];
            foreach (var (s, levels) in stats)
            {
                wild[Stats.Torpidity] += Math.Max(0, levels.Wild) + levels.Mutated - Math.Max(0, wild[s]) - mutated[s];
                (wild[s], mutated[s]) = (levels.Wild, levels.Mutated);
            }
            (creature.levelsWild, creature.levelsMutated) = (wild, mutated);
        }
    }
}
