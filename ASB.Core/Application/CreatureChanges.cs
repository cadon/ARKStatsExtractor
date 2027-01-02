using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;

namespace ASB.Application
{
    /// <summary>
    /// Changes the original application offers for the selected creatures.
    /// </summary>
    public static class CreatureChanges
    {
        /// <summary>
        /// Last color id of the game that is repeated from the first ones. Dyes have higher ids.
        /// </summary>
        private const int LastRepeatedColor = 200;
        private const int DifferentColors = 56;

        public static bool CanGetMutagen(Creature creature) => creature.isDomesticated && !creature.flags.HasFlag(CreatureFlags.MutagenApplied);

        /// <summary>
        /// A tamed creature gets 5 levels in health, stamina, weight and melee damage, a bred one gets 1 level in each of them.
        /// </summary>
        public static void ApplyMutagen(Creature creature, int? wildLevelStep)
        {
            if (!CanGetMutagen(creature)) return;
            var levels = creature.isBred ? Ark.MutagenLevelUpsBred : Ark.MutagenLevelUpsNonBred;
            var wild = creature.levelsWild.ToArray();
            foreach (var s in Ark.StatIndicesAffectedByMutagen)
                if (wild[s] >= 0) wild[s] += levels;
            wild[Stats.Torpidity] += Ark.StatIndicesAffectedByMutagen.Length * levels;
            creature.levelsWild = wild;
            creature.flags |= CreatureFlags.MutagenApplied;
            creature.RecalculateCreatureValues(wildLevelStep);
        }

        /// <summary>
        /// Old versions of the game repeated the colors. The ids are changed to the first one with the same color, that is only correct without mods that add colors.
        /// </summary>
        public static byte[] FirstOfSameColors(byte[] colors) =>
            colors?.Select(id => id is 0 or > LastRepeatedColor ? id : (byte)((id - 1) % DifferentColors + 1)).ToArray();
    }
}
