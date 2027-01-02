using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;

namespace ASB.Application
{
    /// <summary>
    /// Determines the levels of a creature by its stat values. The calculation is done by <see cref="Extraction"/>,
    /// this class contains the decisions the original application makes in its main window.
    /// </summary>
    public sealed class ExtractionService
    {
        private const double ValueCapTolerance = 0.001;

        private readonly Lazy<Dictionary<string, string>> _speciesIssues = new(() =>
            FileService.LoadJsonFile(FileService.GetJsonPath("speciesSpecificExtractionFails.json"), out Dictionary<string, string> issues, out _) ? issues : new());

        public ExtractionOutcome Extract(ExtractionRequest request, CreatureCollection library)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(library);

            var outcome = new ExtractionOutcome(request, new Extraction());
            var imprintingChanged = Calculate(outcome, library);
            var extraction = outcome.Extraction;
            var species = request.Species;

            var issues = ExtractionIssue.CreatureLevel;
            if (request.ExactImprinting) issues |= ExtractionIssue.ImprintingLocked;
            // manually entered values could be of a mod that is not loaded
            if (!request.HighPrecision) issues |= ExtractionIssue.ModValues;
            if (imprintingChanged && !request.HighPrecision) issues |= ExtractionIssue.ImprintingNotPossible;

            var hadResults = extraction.EveryStatHasAtLeastOneResult;
            extraction.RemoveImpossibleTEsAccordingToMaxWildLevel(MaxWildLevel(outcome, library));
            if (hadResults && !extraction.EveryStatHasAtLeastOneResult) issues |= ExtractionIssue.MaxWildLevel;

            if (!extraction.SetStatLevelBoundsAndFilter(out var failedStat))
            {
                if (failedStat == -1)
                    return Fail(outcome, library, issues | ExtractionIssue.Origin | (outcome.Origin == CreatureOrigin.Tamed ? ExtractionIssue.TamingEffectiveness : 0));
                issues |= ExtractionIssue.Typo;
            }

            issues |= ChooseMostProbableResults(outcome);
            if (!extraction.ValidResults)
            {
                SetChosenLevels(outcome);
                return Fail(outcome, library, issues | ExtractionIssue.Typo | ExtractionIssue.Origin | ExtractionIssue.LockedDomLevels | ExtractionIssue.OutdatedGameValues | ExtractionIssue.ImprintingNotUpdated);
            }

            extraction.UniqueResults = outcome.HasUniqueResults;
            MatchDomLevels(extraction);
            MatchWildLevels(extraction);
            ApplyChosenResults(outcome, library);
            return outcome;
        }

        /// <summary>
        /// Uses another of the possible results of a stat.
        /// </summary>
        public void Choose(ExtractionOutcome outcome, int stat, int resultIndex, CreatureCollection library)
        {
            outcome.Extraction.ChosenResults[stat] = resultIndex;
            outcome.MutationsFromParents = false;
            ApplyChosenResults(outcome, library);
        }

        /// <summary>
        /// Runs the calculation, again with other assumptions if the creature seems to be affected by a peculiarity of the game.
        /// </summary>
        /// <returns>True if the entered imprinting is not possible and was changed.</returns>
        private static bool Calculate(ExtractionOutcome outcome, CreatureCollection library)
        {
            var request = outcome.Request;
            var extraction = outcome.Extraction;
            var troodonism = Troodonism.AffectedStats.None;

            while (true)
            {
                var tamed = outcome.Origin == CreatureOrigin.Tamed;
                extraction.ExtractLevels(request.Species, request.Level, request.StatValues, request.DomLevelsLockedToZero, request.TamingEffectiveness,
                    tamed, outcome.Origin == CreatureOrigin.Bred, request.Imprinting, !request.ExactImprinting,
                    library.allowMoreThanHundredImprinting, library.serverMultipliers.BabyImprintingStatScaleMultiplier,
                    library.considerWildLevelSteps, library.wildLevelStep, request.HighPrecision, request.MutagenApplied,
                    out var imprintingChanged, troodonism, tamed ? Ark.ImprintingPerBondedTamingRank(request.BondedTamingRank) : -1);

                // Claimed wild babies look like bred creatures in export files, but have the values of tamed creatures.
                if (outcome.Origin == CreatureOrigin.Bred && request.Imprinting == 0 && request.HighPrecision)
                {
                    var statsWithoutResult = StatsWithoutResult(extraction);
                    if (statsWithoutResult.Length == 0 || statsWithoutResult.Any(s => !extraction.StatsWithTE.Contains(s)))
                        return imprintingChanged;
                    extraction.Clear();
                    outcome.Origin = CreatureOrigin.Tamed;
                    continue;
                }

                // the game displays wrong values for a few species, see Troodonism
                if (troodonism == Troodonism.AffectedStats.None && request.Species.altBaseStatsRaw?.Any(kv => extraction.Results[kv.Key].Count == 0) == true)
                {
                    troodonism = outcome.Origin == CreatureOrigin.Wild ? Troodonism.AffectedStats.WildCombination : Troodonism.AffectedStats.UncryoCombination;
                    extraction.Clear();
                    continue;
                }

                return imprintingChanged;
            }
        }

        private static int[] StatsWithoutResult(Extraction extraction) =>
            Enumerable.Range(0, Stats.StatsCount).Where(s => extraction.Results[s].Count == 0).ToArray();

        private static int MaxWildLevel(ExtractionOutcome outcome, CreatureCollection library)
        {
            var mutagenLevels = outcome.Request.MutagenApplied ? outcome.Origin == CreatureOrigin.Bred ? 5 : 20 : 0;
            // Tek variants have 20 % higher levels
            var factor = outcome.Request.Species.name.StartsWith("Tek ") ? 1.2 : 1;
            return (int)Math.Ceiling((library.maxWildLevel + mutagenLevels) * factor);
        }

        /// <summary>
        /// Chooses the levels nearest to the average, or the levels of the existing creature.
        /// </summary>
        /// <returns>Possible issues of stats without a result.</returns>
        private static ExtractionIssue ChooseMostProbableResults(ExtractionOutcome outcome)
        {
            var (species, extraction, existing) = (outcome.Request.Species, outcome.Extraction, outcome.Request.ExistingCreature);
            var issues = ExtractionIssue.None;
            var statsWithLevels = Enumerable.Range(0, Stats.StatsCount).Count(s => s != Stats.Torpidity && species.CanLevelUpWildOrHaveMutations(s));
            var averageLevel = Math.Round((double)extraction.LevelWildMutSum / statsWithLevels, 1);

            for (var s = 0; s < Stats.StatsCount; s++)
            {
                if (!species.UsesStat(s)) continue;

                var results = extraction.Results[s];
                if (results.Count == 0)
                {
                    outcome.Levels[s].State = StatState.Failed;
                    outcome.Levels[s].Wild = -1;
                    extraction.ValidResults = false;
                    if (outcome.Origin == CreatureOrigin.Tamed && extraction.StatsWithTE.Contains(s)) issues |= ExtractionIssue.TamingEffectiveness;
                    if (s is Stats.Health or Stats.MeleeDamageMultiplier) issues |= ExtractionIssue.SinglePlayer;
                    if (s == Stats.SpeedMultiplier && outcome.Request.Imprinting > 0) issues |= ExtractionIssue.SpeedLeveling;
                    continue;
                }

                outcome.Levels[s].State = results.Count == 1 ? StatState.Unique : StatState.Ambiguous;
                extraction.ChosenResults[s] = existing != null
                    ? Math.Max(0, results.FindIndex(1, r => r.LevelWild == existing.levelsWild[s]
                                                            && r.LevelDom >= existing.levelsDom[s]
                                                            && (r.Te.Mean < 0 || r.Te.Includes(existing.tamingEff))))
                    : results.IndexOf(results.MinBy(r => Math.Abs(averageLevel - r.LevelWild)));
            }
            return issues;
        }

        /// <summary>
        /// If the levels spent by the player don't add up, damage is the stat that most likely has other possibilities.
        /// </summary>
        private static void MatchDomLevels(Extraction extraction)
        {
            var domLevels = Enumerable.Range(0, Stats.StatsCount).Where(s => s != Stats.Torpidity && extraction.Results[s].Count > 0)
                .Sum(s => extraction.Results[s][extraction.ChosenResults[s]].LevelDom);
            if (domLevels == extraction.LevelDomSum) return;

            const int damage = Stats.MeleeDamageMultiplier;
            var damageResults = extraction.Results[damage];
            if (damageResults.Count == 0) return;
            domLevels -= damageResults[extraction.ChosenResults[damage]].LevelDom;
            var index = damageResults.FindIndex(r => domLevels + r.LevelDom == extraction.LevelDomSum);
            if (index >= 0) extraction.ChosenResults[damage] = index;
        }

        /// <summary>
        /// If only one stat has several possible results, the levels of the other stats determine the correct one.
        /// </summary>
        private static void MatchWildLevels(Extraction extraction)
        {
            if (!extraction.Results.All(r => r.Count >= 1 && r[0].LevelWild != -1)) return;
            var ambiguousStats = Enumerable.Range(0, Stats.StatsCount).Where(s => extraction.Results[s].Count != 1).ToArray();
            if (ambiguousStats.Length != 1) return;

            var stat = ambiguousStats[0];
            var levelsLeft = extraction.Results[Stats.Torpidity][0].LevelWild
                             - Enumerable.Range(0, Stats.StatsCount).Where(s => s != Stats.Torpidity && s != stat)
                                 .Sum(s => extraction.Results[s][0].LevelWild + extraction.Results[s][0].LevelMut);
            if (levelsLeft < 0) return;

            var results = extraction.Results[stat];
            var domLevels = results[extraction.ChosenResults[stat]].LevelDom;
            var index = results.FindIndex(r => r.LevelWild == levelsLeft && r.LevelDom == domLevels);
            if (index >= 0) extraction.ChosenResults[stat] = index;
        }

        private static void SetChosenLevels(ExtractionOutcome outcome)
        {
            var species = outcome.Request.Species;
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                if (!species.UsesStat(s) || outcome.Extraction.Results[s].Count == 0) continue;
                var (levels, result) = (outcome.Levels[s], outcome.Extraction.Results[s][outcome.Extraction.ChosenResults[s]]);
                levels.Wild = result.LevelWild;
                levels.Mutated = result.LevelMut;
                levels.Dom = result.LevelDom;
                levels.BreedingValue = BreedingValue(species, s, levels);
            }
        }

        private void ApplyChosenResults(ExtractionOutcome outcome, CreatureCollection library)
        {
            SetChosenLevels(outcome);
            var notDistributed = SetLevelsWithoutEffect(outcome);
            CheckSums(outcome, notDistributed);

            outcome.Issues = ExtractionIssue.None;
            if (notDistributed != 0 && outcome.HasUniqueResults)
                Fail(outcome, library, ExtractionIssue.SpeedLeveling | (outcome.Origin == CreatureOrigin.Tamed ? ExtractionIssue.TamingEffectiveness | ExtractionIssue.ImpossibleTamingEffectiveness : 0), false);
        }

        internal static double BreedingValue(Species species, int stat, StatLevels levels) =>
            StatValueCalculation.CalculateValue(species, stat, levels.Wild, levels.Mutated, 0, true, 1, 0);

        /// <summary>
        /// Some levels don't change the value of the stat, e.g. wild speed levels or mutated levels of a stat that reached its limit.
        /// If there is only one of these stats, its levels are the ones missing in the sum of all levels.
        /// </summary>
        /// <returns>Number of levels that cannot be assigned to any stat, 0 if the levels are possible.</returns>
        private static int SetLevelsWithoutEffect(ExtractionOutcome outcome)
        {
            var species = outcome.Request.Species;
            var undeterminedStats = new List<(int stat, bool capped)>();
            var missingLevels = outcome.Levels[Stats.Torpidity].Wild;
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                if (s == Stats.Torpidity || species.stats[s] == null || !species.CanLevelUpWildOrHaveMutations(s)) continue;

                var levels = outcome.Levels[s];
                var capped = Math.Abs(outcome.Request.StatValues[s] - species.stats[s].ValueCap) < ValueCapTolerance;
                if (levels.Wild < 0 || species.stats[s].IncPerWildLevel == 0 || capped)
                {
                    undeterminedStats.Add((s, capped));
                    if (!capped) continue;
                }
                missingLevels -= levels.Wild + levels.Mutated;
            }

            switch (undeterminedStats.Count)
            {
                case 0:
                    return missingLevels;
                case 1:
                    var (stat, isCapped) = undeterminedStats[0];
                    // the player cannot spend levels on a stat that reached its limit, so these have to be mutations
                    if (isCapped) outcome.Levels[stat].Mutated += Math.Max(0, missingLevels);
                    else outcome.Levels[stat].Wild = Math.Max(0, missingLevels);
                    outcome.Levels[stat].BreedingValue = BreedingValue(species, stat, outcome.Levels[stat]);
                    return 0;
                default:
                    foreach (var (s, capped) in undeterminedStats)
                        if (!capped) outcome.Levels[s].Wild = -1;
                    return 0;
            }
        }

        private static void CheckSums(ExtractionOutcome outcome, int notDistributed)
        {
            var extraction = outcome.Extraction;
            var stats = Enumerable.Range(0, Stats.StatsCount).Where(s => s != Stats.Torpidity).ToArray();
            var wild = stats.Sum(s => Math.Max(0, outcome.Levels[s].Wild) + outcome.Levels[s].Mutated);
            // the levels of speed are calculated from the other stats, they are only reliable if these are unique
            if (!outcome.HasUniqueResults && outcome.Levels[Stats.SpeedMultiplier].Wild > 0)
                wild -= outcome.Levels[Stats.SpeedMultiplier].Wild;

            var tooMany = wild - extraction.LevelWildMutSum;
            // too few levels are possible, they can be in stats where they have no effect
            outcome.WildLevelsDifference = tooMany > 0 ? tooMany : notDistributed > 0 ? -notDistributed : 0;
            outcome.DomLevelsDifference = stats.Sum(s => outcome.Levels[s].Dom) - extraction.LevelDomSum;
            outcome.IsConsistent = extraction.ValidResults && outcome.WildLevelsDifference == 0 && outcome.DomLevelsDifference == 0
                                   && outcome.Request.Level > outcome.Levels[Stats.Torpidity].Wild;
        }

        private ExtractionOutcome Fail(ExtractionOutcome outcome, CreatureCollection library, ExtractionIssue issues, bool abort = true)
        {
            var request = outcome.Request;
            issues |= ExtractionIssue.StatMultipliers;
            // don't suggest to change values that are already the least restrictive ones
            if (request.TamingEffectiveness.Min <= 0 && request.TamingEffectiveness.Max >= 1) issues &= ~ExtractionIssue.TamingEffectiveness;
            if (!request.DomLevelsLockedToZero.Any(locked => locked)) issues &= ~ExtractionIssue.LockedDomLevels;
            if (outcome.Origin != CreatureOrigin.Bred) issues &= ~(ExtractionIssue.ImprintingNotUpdated | ExtractionIssue.ImprintingLocked | ExtractionIssue.ImprintingNotPossible);
            if (outcome.Origin == CreatureOrigin.Tamed)
            {
                if (library.considerWildLevelSteps) issues |= ExtractionIssue.WildLevelSteps;
                if (library.Game == Ark.Asa) issues |= ExtractionIssue.BondedTaming;
            }
            if (outcome.Extraction.ResultWasSortedOutBecauseOfImpossibleTe) issues |= ExtractionIssue.ImpossibleTamingEffectiveness;
            if (outcome.Origin != CreatureOrigin.Wild && request.Species.altBaseStatsRaw?.Any(kv => outcome.Levels[kv.Key].State == StatState.Failed) == true)
                issues |= ExtractionIssue.Troodonism;

            outcome.Issues = issues;
            outcome.SpeciesIssue = _speciesIssues.Value.GetValueOrDefault(request.Species.name);
            outcome.IsConsistent = false;
            if (abort) outcome.Abort();
            return outcome;
        }
    }
}
