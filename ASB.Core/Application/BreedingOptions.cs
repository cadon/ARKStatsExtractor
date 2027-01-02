using System.Collections.Generic;
using ARKBreedingStats.BreedingPlanning;

namespace ASB.Application
{
    /// <summary>
    /// Which creatures and pairs are considered for the breeding suggestions. The default values are the ones of the original application,
    /// except the number of suggestions.
    /// </summary>
    public sealed record BreedingOptions
    {
        public const int NoMutationLimit = -1;

        public BreedingScore.BreedingMode Mode { get; set; } = BreedingScore.BreedingMode.TopStatsConservative;

        /// <summary>
        /// Also consider creatures that are growing or cannot mate yet.
        /// </summary>
        public bool IncludeWaiting { get; set; }
        public bool IncludeCryopods { get; set; }

        /// <summary>
        /// Creatures with more mutations are not considered.
        /// </summary>
        public int MutationLimit { get; set; } = NoMutationLimit;

        /// <summary>
        /// One of the partners can have more mutations than the limit.
        /// </summary>
        public bool MutationLimitForOnePartner { get; set; }
        public bool ConsiderMutationLevels { get; set; }

        /// <summary>
        /// For servers with mods that can change the sex of a creature.
        /// </summary>
        public bool IgnoreSex { get; set; }
        public bool OnlyBestPairOfFemale { get; set; }

        /// <summary>
        /// Prefer offspring that stays below the level limit of the server after leveling.
        /// </summary>
        public bool AvoidLevelLimit { get; set; }
        public bool OnlySameSpecies { get; set; }

        /// <summary>
        /// Creatures with one of these tags are not considered, except if they have one of <see cref="IncludedTags"/>.
        /// </summary>
        public List<string> ExcludedTags { get; set; } = new();
        public List<string> IncludedTags { get; set; } = new();
        public bool OnlyIncludedTags { get; set; }
        public List<string> HiddenServers { get; set; } = new();
        public List<string> HiddenOwners { get; set; } = new();
        public List<string> HiddenTribes { get; set; } = new();

        /// <summary>
        /// Rank the pairs by the wanted colors instead of the stats.
        /// </summary>
        public bool ByColors { get; set; }

        /// <summary>
        /// Pairs where one parent already has all wanted colors of the pair are listed last.
        /// </summary>
        public bool CombineColors { get; set; } = true;
        public bool InvisibleColorRegions { get; set; }
    }
}
