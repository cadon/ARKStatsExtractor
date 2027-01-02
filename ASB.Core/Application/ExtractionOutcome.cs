using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.species;

namespace ASB.Application
{
    /// <summary>
    /// Possible reasons of a failed extraction. The order is the order they are displayed, i.e. common issues first.
    /// </summary>
    [Flags]
    public enum ExtractionIssue
    {
        None = 0,
        ImprintingNotPossible = 1 << 0,
        Typo = 1 << 1,
        CreatureLevel = 1 << 2,
        Origin = 1 << 3,
        LockedDomLevels = 1 << 4,
        SinglePlayer = 1 << 5,
        MaxWildLevel = 1 << 6,
        SpeedLeveling = 1 << 7,
        StatMultipliers = 1 << 8,
        ImprintingNotUpdated = 1 << 9,
        TamingEffectiveness = 1 << 10,
        ImprintingLocked = 1 << 11,
        ModValues = 1 << 12,
        WildLevelSteps = 1 << 13,
        OutdatedGameValues = 1 << 15,
        ImpossibleTamingEffectiveness = 1 << 16,
        BondedTaming = 1 << 17,
        Troodonism = 1 << 18
    }

    public enum StatState { Unused, Unique, Ambiguous, Failed }

    /// <summary>
    /// Levels of one stat as chosen by the extraction or the user.
    /// </summary>
    public sealed class StatLevels
    {
        /// <summary>
        /// -1 if the levels cannot be determined, e.g. because they don't change the value.
        /// </summary>
        public int Wild { get; internal set; }
        public int Mutated { get; internal set; }
        public int Dom { get; internal set; }

        /// <summary>
        /// Value of the stat relevant for the offspring.
        /// </summary>
        public double BreedingValue { get; internal set; }
        public StatState State { get; internal set; }
    }

    /// <summary>
    /// Result of an extraction. If a stat has several possible results, one can be chosen with <see cref="ExtractionService.Choose"/>.
    /// </summary>
    public sealed class ExtractionOutcome
    {
        internal ExtractionOutcome(ExtractionRequest request, Extraction extraction)
        {
            Request = request;
            Origin = request.Origin;
            Extraction = extraction;
            Levels = Enumerable.Range(0, Stats.StatsCount).Select(_ => new StatLevels()).ToArray();
        }

        public ExtractionRequest Request { get; }
        internal Extraction Extraction { get; }

        /// <summary>
        /// Can differ from the requested origin: claimed wild babies look like bred creatures in export files.
        /// </summary>
        public CreatureOrigin Origin { get; internal set; }

        public StatLevels[] Levels { get; }

        /// <summary>
        /// At least one result was found for each stat. The chosen combination can still be invalid, see <see cref="IsConsistent"/>.
        /// </summary>
        public bool Success => Extraction.ValidResults && !_aborted;

        /// <summary>
        /// The chosen levels of all stats add up to the level of the creature.
        /// </summary>
        public bool IsConsistent { get; internal set; }

        public ExtractionIssue Issues { get; internal set; }

        /// <summary>
        /// Known issue of this species, in English.
        /// </summary>
        public string SpeciesIssue { get; internal set; }

        /// <summary>
        /// Difference of the chosen wild and mutated levels to the sum of the creature, 0 if correct. Negative values: levels are missing.
        /// </summary>
        public int WildLevelsDifference { get; internal set; }

        /// <summary>
        /// Difference of the chosen levels spent by the player to the sum of the creature, 0 if correct.
        /// </summary>
        public int DomLevelsDifference { get; internal set; }

        public double Imprinting => Extraction.ImprintingBonus;

        /// <summary>
        /// -1: unknown, -2: the chosen results need a different effectiveness.
        /// </summary>
        public double TamingEffectiveness => Extraction.UniqueTamingEffectiveness();

        public bool HasUniqueResults => Levels.All(l => l.State != StatState.Ambiguous);

        /// <summary>
        /// The levels of the parents were used to separate wild and mutated levels.
        /// </summary>
        public bool MutationsFromParents { get; internal set; }

        public IReadOnlyList<StatResult> ResultsOf(int stat) => Extraction.Results[stat];

        public int ChosenResultOf(int stat) => Extraction.ChosenResults[stat];

        public int[] WildLevels => Levels.Select(l => l.Wild).ToArray();
        public int[] MutatedLevels => Levels.Select(l => l.Mutated).ToArray();
        public int[] DomLevels => Levels.Select(l => l.Dom).ToArray();

        internal void Abort() => _aborted = true;
        private bool _aborted;
    }
}
