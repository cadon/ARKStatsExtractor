using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.multiplierTesting;
using ARKBreedingStats.species;
using ARKBreedingStats.values;

namespace ASB.Application
{
    /// <summary>
    /// The numbers a stat value depends on, besides the levels.
    /// </summary>
    public enum StatFactor
    {
        // species
        Base, PerWildLevel, PerDomLevel, TamingAdd, TamingAffinity, TamedHealth, ImprintingOfStat,
        // server
        ServerWildLevel, ServerDomLevel, ServerTamingAdd, ServerTamingAffinity, ServerImprinting,
        // creature
        TamingEffectiveness, Imprinting
    }

    /// <summary>
    /// Value the game displays for a tamed creature with these levels.
    /// </summary>
    public sealed record StatMeasurement(double Value, int Wild, int Mutated, int Dom, double TamingEffectiveness, double Imprinting);

    /// <summary>
    /// The formula of the game for one stat. Every factor can be calculated if the value of the stat and all other factors are known.
    /// Used to find out the multipliers of a server or the values of a species, see also <see cref="StatValueCalculation"/>.
    /// </summary>
    public sealed class StatEquation
    {
        private static readonly int FactorCount = Enum.GetValues<StatFactor>().Length;
        private readonly double[] _factors = new double[FactorCount];

        /// <summary>
        /// Additional multipliers of the single player option: taming add, taming affinity, level dom, level wild.
        /// </summary>
        private readonly double[] _singlePlayer;
        private readonly double _mutationMultiplier;
        private readonly double _atlasBase;
        private readonly double _atlasDom;
        private readonly bool _isPercentageIncrease;

        /// <summary>
        /// Uses the raw values of the species, including the ones changed by the user, and the multipliers of the server.
        /// </summary>
        public StatEquation(Species species, int stat, ServerMultipliers server, double?[] overrides = null, double?[] imprintingOverrides = null, bool switchFood = false)
        {
            Stat = stat;
            var raw = species.fullStatsRaw[stat] ?? new double[5];
            double Raw(int index) => overrides?.ElementAtOrDefault(index) ?? raw[index];
            var (add, affinity) = (Raw(Species.StatsRawIndexAdditiveBonus), Raw(Species.StatsRawIndexMultiplicativeBonus));
            if (switchFood && stat == Stats.Food && add == 0 && affinity > 0) (add, affinity) = (affinity, add);
            this[StatFactor.Base] = Raw(Species.StatsRawIndexBase);
            this[StatFactor.PerWildLevel] = Raw(Species.StatsRawIndexIncPerWildLevel);
            this[StatFactor.PerDomLevel] = Raw(Species.StatsRawIndexIncPerDomLevel);
            this[StatFactor.TamingAdd] = add;
            this[StatFactor.TamingAffinity] = affinity;
            this[StatFactor.TamedHealth] = stat == Stats.Health ? species.TamedBaseHealthMultiplier ?? 1 : 1;
            this[StatFactor.ImprintingOfStat] = imprintingOverrides?.ElementAtOrDefault(stat) ?? species.StatImprintMultipliers[stat];

            var multipliers = server.statMultipliers?[stat] ?? new[] { 1d, 1, 1, 1 };
            this[StatFactor.ServerTamingAdd] = multipliers[ServerMultipliers.IndexTamingAdd];
            this[StatFactor.ServerTamingAffinity] = multipliers[ServerMultipliers.IndexTamingMult];
            this[StatFactor.ServerDomLevel] = multipliers[ServerMultipliers.IndexLevelDom];
            this[StatFactor.ServerWildLevel] = multipliers[ServerMultipliers.IndexLevelWild];
            this[StatFactor.ServerImprinting] = server.BabyImprintingStatScaleMultiplier;

            _singlePlayer = server.SinglePlayerSettings ? Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Singleplayer)?.statMultipliers?[stat] : null;
            _mutationMultiplier = species.mutationMult?[stat] ?? 1;
            _isPercentageIncrease = species.stats[stat]?.IncreaseStatAsPercentage != false;
            _atlasBase = server.AtlasSettings && stat == Stats.Health ? 1.25 : 1;
            _atlasDom = server.AtlasSettings && stat is Stats.Health or Stats.Weight or Stats.MeleeDamageMultiplier ? 1.5 : 1;
        }

        public int Stat { get; }

        public double this[StatFactor factor]
        {
            get => _factors[(int)factor];
            set => _factors[(int)factor] = value;
        }

        /// <summary>
        /// Value without rounding.
        /// </summary>
        public double Value(int wild, int mutated, int dom, bool isTamed)
        {
            var baseValue = this[StatFactor.Base] * _atlasBase;
            var wildIncrease = (wild + mutated * _mutationMultiplier) * this[StatFactor.PerWildLevel] * this[StatFactor.ServerWildLevel] * Single(ServerMultipliers.IndexLevelWild);
            var wildValue = _isPercentageIncrease ? baseValue * (1 + wildIncrease) : baseValue + wildIncrease;
            if (!isTamed) return Math.Max(0, wildValue);

            var (add, affinity) = (this[StatFactor.TamingAdd], this[StatFactor.TamingAffinity]);
            // negative values of the species are not changed by the server
            if (add > 0) add *= this[StatFactor.ServerTamingAdd] * Single(ServerMultipliers.IndexTamingAdd);
            if (affinity > 0) affinity *= this[StatFactor.ServerTamingAffinity] * Single(ServerMultipliers.IndexTamingMult) * this[StatFactor.TamingEffectiveness];
            var tamed = (wildValue * this[StatFactor.TamedHealth] * (1 + this[StatFactor.Imprinting] * this[StatFactor.ImprintingOfStat] * this[StatFactor.ServerImprinting]) + add) * (1 + affinity);
            var domIncrease = dom * this[StatFactor.PerDomLevel] * this[StatFactor.ServerDomLevel] * Single(ServerMultipliers.IndexLevelDom) * _atlasDom;
            return Math.Max(0, _isPercentageIncrease ? tamed * (1 + domIncrease) : tamed + domIncrease);
        }

        private double Single(int index) => _singlePlayer?[index] ?? 1;

        /// <summary>
        /// The factor that results in the value, if all others are correct.
        /// </summary>
        /// <returns>Null if the value doesn't depend on the factor, e.g. there are no levels.</returns>
        public double? Solve(StatFactor factor, double value, int wild, int mutated, int dom, bool isTamed)
        {
            var before = this[factor];
            try
            {
                // the value is a linear function of each factor. The two taming values of a species are treated differently if they are negative.
                return Line(1, 2) is >= 0 and var positive ? positive
                    : factor is StatFactor.TamingAdd or StatFactor.TamingAffinity && Line(-.1, -.2) is < 0 and var negative ? negative
                    : null;
            }
            finally
            {
                this[factor] = before;
            }

            double? Line(double first, double second)
            {
                this[factor] = first;
                var firstValue = Value(wild, mutated, dom, isTamed);
                this[factor] = second;
                var slope = (Value(wild, mutated, dom, isTamed) - firstValue) / (second - first);
                return Math.Abs(slope) < 1e-12 ? null : first + (value - firstValue) / slope;
            }
        }

        /// <summary>
        /// Calculates both taming multipliers of the server with the values of two creatures.
        /// </summary>
        /// <returns>Null if the creatures are too similar or their values are not possible.</returns>
        public (double add, double affinity)? SolveTaming(StatMeasurement first, StatMeasurement second)
        {
            // the solver only knows stats that are increased by a percentage
            if (!_isPercentageIncrease) return null;
            var solver = new TaTmSolver();
            var perWild = this[StatFactor.ServerWildLevel] * Single(ServerMultipliers.IndexLevelWild);
            var perDom = this[StatFactor.ServerDomLevel] * Single(ServerMultipliers.IndexLevelDom) * _atlasDom;
            var baseValue = this[StatFactor.Base] * _atlasBase;
            solver.SetFirstEquation(first.Value, baseValue, first.Wild, this[StatFactor.PerWildLevel], perWild, first.Mutated, _mutationMultiplier, this[StatFactor.TamedHealth],
                first.Imprinting, this[StatFactor.ImprintingOfStat], this[StatFactor.ServerImprinting], first.TamingEffectiveness, first.Dom, this[StatFactor.PerDomLevel], perDom);
            var problem = solver.CalculateTaTm(second.Value, baseValue, second.Wild, this[StatFactor.PerWildLevel], perWild, second.Mutated, _mutationMultiplier, this[StatFactor.TamedHealth],
                second.Imprinting, this[StatFactor.ImprintingOfStat], this[StatFactor.ServerImprinting], second.TamingEffectiveness, second.Dom, this[StatFactor.PerDomLevel], perDom, out var add, out var affinity);
            if (!string.IsNullOrEmpty(problem)) return null;

            // multipliers of values that are not used or negative can't be determined
            var result = (add: this[StatFactor.TamingAdd] > 0 ? add / (this[StatFactor.TamingAdd] * Single(ServerMultipliers.IndexTamingAdd)) : this[StatFactor.ServerTamingAdd],
                affinity: this[StatFactor.TamingAffinity] > 0 ? affinity / (this[StatFactor.TamingAffinity] * Single(ServerMultipliers.IndexTamingMult)) : this[StatFactor.ServerTamingAffinity]);
            return double.IsFinite(result.add) && double.IsFinite(result.affinity) && result.add >= 0 && result.affinity >= 0 ? result : null;
        }

        /// <summary>
        /// The value is the same as the one displayed in the game.
        /// </summary>
        public bool Matches(double displayed, double calculated) => Math.Abs(displayed - calculated) <= StatValueCalculation.DisplayedAberration(displayed, Stats.IsPercentage(Stat) ? 3 : 1);

        /// <summary>
        /// Combinations of levels with a value next to the given one, the best ones first.
        /// </summary>
        public IReadOnlyList<(int wild, int dom, double value)> ClosestLevels(double value, bool isTamed, int maxWild, int maxDom, int count = 8) =>
            (from wild in Enumerable.Range(0, maxWild + 1)
             from dom in Enumerable.Range(0, isTamed ? maxDom + 1 : 1)
             let calculated = Value(wild, 0, dom, isTamed)
             orderby Math.Abs(calculated - value), wild + dom
             select (wild, dom, calculated)).Take(count).ToArray();
    }
}
