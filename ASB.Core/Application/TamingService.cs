using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.species;
using ARKBreedingStats.values;

namespace ASB.Application
{
    /// <param name="Food">Null for the result of several foods.</param>
    /// <param name="Hunger">How much the food value of the creature has to decrease.</param>
    public sealed record TamingResult(string Food, int Amount, TimeSpan Duration, double Effectiveness, int BonusLevels, int Narcoberries, int AscerbicMushrooms, int Narcotics, int BioToxins, double Hunger, bool Enough);

    public enum KnockoutWeapon { Club, Slingshot, Bow, Crossbow, TranqDart, ShockingDart, SpearBolt, ElectricProd }

    /// <summary>
    /// Food and time needed to tame a creature.
    /// </summary>
    public sealed class TamingService
    {
        /// <summary>
        /// Torpor per hit, the same values as in the original application.
        /// </summary>
        private static readonly IReadOnlyDictionary<KnockoutWeapon, double> TorporPerHit = new Dictionary<KnockoutWeapon, double>
        {
            [KnockoutWeapon.Club] = 10,
            [KnockoutWeapon.Slingshot] = 24.5,
            [KnockoutWeapon.Bow] = 90,
            [KnockoutWeapon.Crossbow] = 157.5,
            [KnockoutWeapon.TranqDart] = 221,
            [KnockoutWeapon.ShockingDart] = 442,
            [KnockoutWeapon.SpearBolt] = 306,
            [KnockoutWeapon.ElectricProd] = 226
        };

        /// <summary>
        /// Result for each food if only this food is used, the best first.
        /// </summary>
        public IReadOnlyList<TamingResult> Compare(Species species, int level, bool sanguineElixir)
        {
            if (species?.taming?.eats == null) return Array.Empty<TamingResult>();
            return species.taming.eats
                .Select(food => (food, amount: Taming.FoodAmountNeeded(species, level, Multipliers.TamingSpeedMultiplier, food, species.taming.nonViolent, sanguineElixir)))
                .Where(f => f.amount > 0)
                .Select(f => Calculate(species, level, new Dictionary<string, int> { [f.food] = f.amount }, sanguineElixir) with { Food = f.food, Amount = f.amount })
                .Where(r => r.Enough)
                .OrderByDescending(r => Math.Round(r.Effectiveness, 3)).ThenBy(r => r.Duration)
                .ToArray();
        }

        /// <summary>
        /// Result if several foods are used, in the order of the list.
        /// </summary>
        public TamingResult Calculate(Species species, int level, IReadOnlyDictionary<string, int> foods, bool sanguineElixir)
        {
            Taming.TamingTimes(species, level, Multipliers, foods.Keys.ToList(), foods.Values.ToList(), out var used, out var duration, out var narcoberries, out var mushrooms,
                out var narcotics, out var bioToxins, out var effectiveness, out var hunger, out var bonusLevels, out var enough, sanguineElixir);
            return new TamingResult(null, used.Sum(), duration, effectiveness, bonusLevels, narcoberries, mushrooms, narcotics, bioToxins, hunger, enough);
        }

        public static double TotalTorpor(Species species, int level)
        {
            var torpidity = species.stats[Stats.Torpidity];
            return torpidity.BaseValue * (1 + torpidity.IncPerWildLevel * (level - 1));
        }

        /// <param name="damageFactor">Quality of the weapon, 1 is 100 %.</param>
        /// <param name="bodyPartFactor">Multiplier of the hit part of the body.</param>
        public static IReadOnlyDictionary<KnockoutWeapon, int> HitsUntilUnconscious(Species species, int level, double damageFactor, double bodyPartFactor)
        {
            var torpor = TotalTorpor(species, level);
            return TorporPerHit.ToDictionary(w => w.Key, w => (int)Math.Ceiling(torpor / (w.Value * damageFactor * bodyPartFactor)));
        }

        public static TimeSpan UntilWakingUp(Species species, int level, double torpor) =>
            TimeSpan.FromSeconds(Taming.SecondsUntilWakingUp(species, Multipliers, level, torpor));

        private static ServerMultipliers Multipliers => Values.V.currentServerMultipliers;
    }
}
