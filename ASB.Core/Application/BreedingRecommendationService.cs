using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.Properties;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using static ARKBreedingStats.uiControls.StatWeighting;

namespace ASB.Application
{
    /// <summary>
    /// Selects the creatures that can be used for breeding, ranks the pairs with <see cref="BreedingScore"/> and explains them.
    /// </summary>
    public sealed class BreedingRecommendationService
    {
        /// <param name="partnerOf">Only suggest partners for this creature.</param>
        /// <param name="colors">Wanted color per region, used if the options ask for it.</param>
        /// <param name="only">Creatures that are considered, null: all.</param>
        public BreedingPlanResult Suggest(CreatureCollection library, Species species, BreedingOptions options, double[] weights, StatValueEvenOdd[] oddEven,
            Creature partnerOf = null, int maxPairs = 100, byte?[] colors = null, IReadOnlySet<Guid> only = null)
        {
            ArgumentNullException.ThrowIfNull(library);
            ArgumentNullException.ThrowIfNull(species);
            ArgumentNullException.ThrowIfNull(options);

            weights = Normalize(weights);
            var excluded = new Dictionary<ExclusionReason, int>();
            var candidates = CompatibleCreatures(library, species, options).Where(c => only?.Contains(c.guid) != false).ToArray();
            var available = Keep(candidates, c => ReasonNotAvailable(c, species, options), excluded);

            var bestLevels = new int[Stats.StatsCount];
            var bestMutated = new int[Stats.StatsCount];
            BreedingScore.SetBestLevels(available, bestLevels, bestMutated, weights, oddEven);

            var ignoreSex = options.IgnoreSex || species.NoGender;
            var suitable = Keep(available, c => ReasonNotSuitable(c, species, options, ignoreSex), excluded);
            var females = suitable.Where(c => species.NoGender || c.sex == Sex.Female).ToArray();
            var males = suitable.Where(c => !species.NoGender && c.sex == Sex.Male).ToArray();
            if (partnerOf != null)
            {
                if (species.NoGender || partnerOf.sex == Sex.Female) females = new[] { partnerOf };
                if (!species.NoGender && partnerOf.sex == Sex.Male) males = new[] { partnerOf };
                if (species.NoGender) males = suitable.Where(c => c != partnerOf).ToArray();
            }
            var usable = females.Concat(males).ToArray();
            if (ignoreSex && partnerOf == null)
            {
                females = usable;
                males = usable;
            }
            else if (ignoreSex)
            {
                // the chosen creature with all others, no matter which sex they have
                females = new[] { partnerOf };
                males = suitable.Where(c => c != partnerOf).ToArray();
            }

            var regions = options.ByColors ? ColorGoals.Regions(species, colors, options.InvisibleColorRegions) : Array.Empty<int>();
            var pairs = !options.ByColors ? Rank(library, species, options, weights, oddEven, bestLevels, females, males, partnerOf != null)
                : regions.Length == 0 ? new List<BreedingPair>() : RankByColors(species, options, females, males, colors, regions, partnerOf != null);
            return new BreedingPlanResult
            {
                Species = species,
                Pairs = pairs.Take(maxPairs).Select((p, i) => Explain(p, i + 1, options, weights, oddEven, bestLevels, bestMutated) with { Colors = ColorGoals.Compare(p.Mother, p.Father, colors, regions) }).ToArray(),
                TotalPairs = pairs.Count,
                Creatures = candidates.Length,
                Females = suitable.Count(c => c.sex == Sex.Female),
                Males = suitable.Count(c => c.sex == Sex.Male),
                BestLevels = bestLevels,
                Excluded = excluded,
                AlreadyPerfect = usable.FirstOrDefault(c => RelevantStats(species, weights).All(s => c.levelsWild[s] == bestLevels[s])),
                NextAvailable = candidates.Select(c => WaitsUntil(c, DateTime.Now)).Where(t => t != null).DefaultIfEmpty(null).Min()
            };
        }

        /// <summary>
        /// Like in the original application, so pairs with nearly the same score have the same order.
        /// </summary>
        private static double[] Normalize(double[] weights)
        {
            var used = weights.Select((w, s) => s is Stats.Torpidity or Stats.Water or Stats.Temperature or Stats.TemperatureFortitude ? 0 : w).ToArray();
            var average = used.Sum(Math.Abs) / Stats.StatsCount;
            return average > 0 ? used.Select(w => w / average).ToArray() : used;
        }

        /// <summary>
        /// Stats that are considered for records.
        /// </summary>
        public static IEnumerable<int> RelevantStats(Species species, double[] weights) =>
            Enumerable.Range(0, Stats.StatsCount).Where(s => s != Stats.Torpidity && species.UsesStat(s) && species.CanLevelUpWildOrHaveMutations(s) && weights[s] != 0);

        private static IEnumerable<Creature> CompatibleCreatures(CreatureCollection library, Species species, BreedingOptions options)
        {
            var blueprints = new HashSet<string> { species.blueprintPath };
            if (species.matesWith != null && !options.OnlySameSpecies) blueprints.UnionWith(species.matesWith);
            return library.creatures.Where(c => blueprints.Contains(c.speciesBlueprint) && c.levelsWild != null && !c.flags.HasFlag(CreatureFlags.Placeholder));
        }

        private static Creature[] Keep(IEnumerable<Creature> creatures, Func<Creature, ExclusionReason?> reason, Dictionary<ExclusionReason, int> excluded) =>
            creatures.Where(c =>
            {
                if (reason(c) is not { } r) return true;
                excluded[r] = excluded.GetValueOrDefault(r) + 1;
                return false;
            }).ToArray();

        private static ExclusionReason? ReasonNotAvailable(Creature c, Species species, BreedingOptions options)
        {
            if (c.flags.HasFlag(CreatureFlags.Neutered)) return ExclusionReason.Neutered;
            if (c.Status == CreatureStatus.Cryopod && !options.IncludeCryopods) return ExclusionReason.InCryopod;
            if (c.Status is not (CreatureStatus.Available or CreatureStatus.Cryopod)) return ExclusionReason.NotAvailable;
            if (options.IncludeWaiting) return null;
            if (c.growingUntil > DateTime.Now) return ExclusionReason.Growing;
            // for species without sex only one of the partners must be able to mate, this is checked per pair
            if (!species.NoGender && c.cooldownUntil > DateTime.Now) return ExclusionReason.OnCooldown;
            return null;
        }

        private static ExclusionReason? ReasonNotSuitable(Creature c, Species species, BreedingOptions options, bool ignoreSex)
        {
            if (!species.NoGender && c.sex is not (Sex.Female or Sex.Male)) return ExclusionReason.UnknownSex;
            if (options.MutationLimit >= 0 && !options.MutationLimitForOnePartner && c.Mutations > options.MutationLimit) return ExclusionReason.TooManyMutations;
            if (options.HiddenServers.Contains(c.server) || options.HiddenOwners.Contains(c.owner) || options.HiddenTribes.Contains(c.tribe) || IsExcludedByTags(c, options))
                return ExclusionReason.Filtered;
            if (!options.ByColors && options.Mode != BreedingScore.BreedingMode.BestNextGen && c.topStatsCountBP == 0) return ExclusionReason.NoRecord;
            return null;
        }

        private static bool IsExcludedByTags(Creature c, BreedingOptions options)
        {
            var tags = c.tags ?? new List<string>();
            return (options.OnlyIncludedTags || tags.Any(options.ExcludedTags.Contains)) && !tags.Any(options.IncludedTags.Contains);
        }

        private static List<BreedingPair> Rank(CreatureCollection library, Species species, BreedingOptions options, double[] weights, StatValueEvenOdd[] oddEven,
            int[] bestLevels, Creature[] females, Creature[] males, bool forOneCreature)
        {
            if (females.Length == 0 || males.Length == 0) return new List<BreedingPair>();
            return WithSexOption(options, () =>
            {
                var limitExceeded = false;
                return BreedingScore.CalculateBreedingScores(females, males, species, new short[Stats.StatsCount], weights, bestLevels, options.Mode,
                    forOneCreature, options.MutationLimit >= 0, options.MutationLimit, ref limitExceeded,
                    Math.Max(0, library.maxServerLevel - library.maxDomLevel), options.AvoidLevelLimit, options.OnlyBestPairOfFemale, oddEven,
                    !options.IncludeWaiting && species.NoGender, options.ConsiderMutationLevels);
            });
        }

        /// <summary>
        /// Pairs without any of the wanted colors are not returned.
        /// </summary>
        private static List<BreedingPair> RankByColors(Species species, BreedingOptions options, Creature[] females, Creature[] males, byte?[] colors, int[] regions, bool forOneCreature)
        {
            var pairs = WithSexOption(options, () => BreedingScore.CalculateBreedingScoresColors(females, males, species, colors.Select(c => c ?? 0).ToArray(),
                Enumerable.Range(0, Ark.ColorRegionCount).Select(regions.Contains).ToArray(), options.InvisibleColorRegions, forOneCreature,
                options.CombineColors ? BreedingScore.BreedingMode.TopStatsConservative : BreedingScore.BreedingMode.BestNextGen));
            var possible = pairs.Where(p => regions.Any(r => p.Mother.colors[r] == colors[r] || p.Father.colors[r] == colors[r]));
            if (options.MutationLimit >= 0) possible = possible.Where(p => Math.Min(p.Mother.Mutations, p.Father.Mutations) <= options.MutationLimit);
            if (options.OnlyBestPairOfFemale) possible = possible.DistinctBy(p => p.Mother);
            return possible.ToList();
        }

        /// <summary>
        /// The classes of the original application read this option from the settings.
        /// </summary>
        private static T WithSexOption<T>(BreedingOptions options, Func<T> calculate)
        {
            var settings = Settings.Default;
            var ignoreSexBefore = settings.IgnoreSexInBreedingPlan;
            settings.IgnoreSexInBreedingPlan = options.IgnoreSex;
            try
            {
                return calculate();
            }
            finally
            {
                settings.IgnoreSexInBreedingPlan = ignoreSexBefore;
            }
        }

        private static PairSuggestion Explain(BreedingPair pair, int rank, BreedingOptions options, double[] weights, StatValueEvenOdd[] oddEven, int[] bestLevels, int[] bestMutated)
        {
            var (mother, father) = (pair.Mother, pair.Father);
            var relevant = RelevantStats(mother.Species, weights).ToHashSet();
            var stats = Enumerable.Range(0, Stats.StatsCount)
                .Where(s => s != Stats.Torpidity && mother.Species.UsesStat(s) && mother.Species.CanLevelUpWildOrHaveMutations(s))
                .Select(s => Inherit(s, mother, father, weights[s] >= 0, oddEven[s], bestLevels[s], bestMutated[s], relevant.Contains(s))).ToArray();

            var records = stats.Where(s => s.IsRecord && s.Counts).ToArray();
            var onlyRecords = options.Mode != BreedingScore.BreedingMode.BestNextGen;
            return new PairSuggestion
            {
                Rank = rank,
                Mother = mother,
                Father = father,
                Score = pair.BreedingScore.OneNumber,
                Stats = stats,
                Chance = stats.Where(s => s.Counts && (!onlyRecords || s.IsRecord)).Aggregate(1d, (chance, s) => chance * s.Chance),
                MutationProbability = pair.MutationProbability,
                LowestLevel = 1 + stats.Sum(s => Math.Max(0, Math.Min(s.Best, s.Other)) + s.OtherMutated),
                HighestLevel = 1 + stats.Sum(s => Math.Max(0, Math.Max(s.Best, s.Other)) + s.BestMutated),
                CombinesRecords = records.Any(s => s.From == InheritedFrom.Mother) && records.Any(s => s.From == InheritedFrom.Father),
                ExceedsLevelLimit = pair.HighestOffspringOverLevelLimit
            };
        }

        private static InheritedStat Inherit(int s, Creature mother, Creature father, bool higherIsBetter, StatValueEvenOdd oddEven, int bestLevel, int bestMutated, bool counts)
        {
            var (m, f) = (mother.levelsWild[s], father.levelsWild[s]);
            var best = higherIsBetter ? BreedingScore.GetHigherBestLevel(m, f, oddEven) : Math.Min(m, f);
            if (best < 0) best = Math.Max(m, f);
            var other = best == m ? f : m;
            var (mMutated, fMutated) = (Math.Max(0, mother.levelsMutated?[s] ?? 0), Math.Max(0, father.levelsMutated?[s] ?? 0));

            var higherChance = Ark.ProbabilityInheritHigherLevel + mother.ProbabilityOffsetInheritingHigherLevel(s) + father.ProbabilityOffsetInheritingHigherLevel(s);
            var chance = m == f ? 1 : best > other ? higherChance : 1 - higherChance;
            return new InheritedStat(s, best, other, Math.Max(mMutated, fMutated), Math.Min(mMutated, fMutated), chance, best > 0 && best == bestLevel || !higherIsBetter && best == bestLevel,
                m == f ? InheritedFrom.Both : best == m ? InheritedFrom.Mother : InheritedFrom.Father, counts);
        }

        /// <summary>
        /// Time when a growing creature or a creature on cooldown can mate, null if it can mate already or never.
        /// </summary>
        public static DateTime? WaitsUntil(Creature c, DateTime now)
        {
            if (c.flags.HasFlag(CreatureFlags.Neutered) || c.Status is not (CreatureStatus.Available or CreatureStatus.Cryopod)) return null;
            var until = c.growingUntil > c.cooldownUntil || c.cooldownUntil == null ? c.growingUntil : c.cooldownUntil;
            return until > now ? until : null;
        }
    }
}
