using System;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.miscClasses;
using ARKBreedingStats.species;

namespace ASB.Application
{
    public enum CreatureOrigin { Wild, Tamed, Bred }

    /// <summary>
    /// Everything the extraction needs to know about a creature.
    /// </summary>
    public sealed record ExtractionRequest
    {
        public required Species Species { get; init; }
        public required CreatureOrigin Origin { get; init; }
        public required int Level { get; init; }

        /// <summary>
        /// Percentage values as factor, i.e. 1.5 for 150 %.
        /// </summary>
        public required double[] StatValues { get; init; }

        /// <summary>
        /// True for stats where the player never spent a level.
        /// </summary>
        public bool[] DomLevelsLockedToZero { get; init; } = DefaultDomLevelsLocked();

        /// <summary>
        /// Lowest and highest possible taming effectiveness.
        /// </summary>
        public MinMaxDouble TamingEffectiveness { get; init; } = new(0, 1);

        public double Imprinting { get; init; }

        /// <summary>
        /// The imprinting is not adjusted to match the values.
        /// </summary>
        public bool ExactImprinting { get; init; }

        /// <summary>
        /// Values of export files are more precise than the values displayed in the game.
        /// </summary>
        public bool HighPrecision { get; init; }

        public bool MutagenApplied { get; init; }

        /// <summary>
        /// Rank of the ASA skill Bonded Taming (0 to 3).
        /// </summary>
        public int BondedTamingRank { get; init; }

        /// <summary>
        /// If the creature is already in the library, its levels are preferred.
        /// </summary>
        public Creature ExistingCreature { get; init; }

        /// <summary>
        /// Oxygen and food are rarely leveled. If they are locked, the extraction has fewer possible solutions.
        /// </summary>
        public static bool[] DefaultDomLevelsLocked() =>
            Enumerable.Range(0, Stats.StatsCount).Select(s => s is Stats.Oxygen or Stats.Food).ToArray();
    }
}
