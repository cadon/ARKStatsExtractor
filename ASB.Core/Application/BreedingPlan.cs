using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;

namespace ASB.Application
{
    public enum InheritedFrom { Mother, Father, Both }

    /// <summary>
    /// What the offspring can inherit in one stat.
    /// </summary>
    /// <param name="Best">Preferred level of the parents.</param>
    /// <param name="Other">Level of the other parent.</param>
    /// <param name="BestMutated">Highest mutation levels of the parents.</param>
    /// <param name="Chance">Probability of inheriting the preferred level.</param>
    /// <param name="IsRecord">The preferred level is the best of the species.</param>
    /// <param name="Counts">The stat is important for the user.</param>
    public sealed record InheritedStat(int Stat, int Best, int Other, int BestMutated, int OtherMutated, double Chance, bool IsRecord, InheritedFrom From, bool Counts);

    public sealed record PairSuggestion
    {
        public required int Rank { get; init; }
        public required Creature Mother { get; init; }
        public required Creature Father { get; init; }
        public required double Score { get; init; }
        public required IReadOnlyList<InheritedStat> Stats { get; init; }

        /// <summary>
        /// Probability of an offspring with the best levels in all relevant stats.
        /// </summary>
        public required double Chance { get; init; }
        public required double MutationProbability { get; init; }
        public required int LowestLevel { get; init; }
        public required int HighestLevel { get; init; }

        /// <summary>
        /// Both parents have records the other one doesn't have.
        /// </summary>
        public required bool CombinesRecords { get; init; }
        public required bool ExceedsLevelLimit { get; init; }

        /// <summary>
        /// Wanted colors, empty if the pairs are ranked by stats.
        /// </summary>
        public IReadOnlyList<InheritedColor> Colors { get; init; } = Array.Empty<InheritedColor>();

        /// <summary>
        /// Probability of an offspring with all wanted colors at least one parent has.
        /// </summary>
        public double ColorChance => Colors.Where(c => c.IsPossible).Aggregate(1d, (chance, c) => chance * c.Chance);
    }

    /// <summary>
    /// Why creatures were not considered. A creature is counted once, for the first reason.
    /// </summary>
    public enum ExclusionReason { NotAvailable, Neutered, InCryopod, Growing, OnCooldown, UnknownSex, TooManyMutations, Filtered, NoRecord }

    public sealed record BreedingPlanResult
    {
        public required Species Species { get; init; }
        public required IReadOnlyList<PairSuggestion> Pairs { get; init; }

        /// <summary>
        /// Number of pairs before the list was cut.
        /// </summary>
        public required int TotalPairs { get; init; }
        public required int Creatures { get; init; }
        public required int Females { get; init; }
        public required int Males { get; init; }

        /// <summary>
        /// Best wild levels of the creatures that can be used, -1 if unknown.
        /// </summary>
        public required int[] BestLevels { get; init; }
        public required IReadOnlyDictionary<ExclusionReason, int> Excluded { get; init; }

        /// <summary>
        /// A creature that already has all records, so breeding cannot improve the wild levels.
        /// </summary>
        public Creature AlreadyPerfect { get; init; }
        public DateTime? NextAvailable { get; init; }
    }
}
