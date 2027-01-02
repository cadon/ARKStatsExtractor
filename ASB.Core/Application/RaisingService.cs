using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.raising;
using ARKBreedingStats.species;
using ARKBreedingStats.uiControls;
using ARKBreedingStats.values;

namespace ASB.Application
{
    /// <param name="IsPregnancy">The mother is pregnant instead of laying an egg.</param>
    public sealed record RaisingTimes(TimeSpan Mating, bool IsPregnancy, TimeSpan Incubation, TimeSpan Baby, TimeSpan Maturation, TimeSpan CooldownMin, TimeSpan CooldownMax)
    {
        public TimeSpan Total => Mating + Incubation + Maturation;
    }

    public enum GrowthPhase { Baby, Juvenile, Adolescent, Adult }

    /// <summary>
    /// Times and food from mating to the adult creature.
    /// </summary>
    public sealed class RaisingService
    {
        private const double BabyUntil = 0.1;
        private const double JuvenileUntil = 0.5;
        private static readonly TimeSpan CuddleInterval = TimeSpan.FromHours(8);

        /// <returns>Null if the species cannot be bred.</returns>
        public RaisingTimes TimesOf(Species species) =>
            Raising.GetRaisingTimes(species, out var mating, out var mode, out var incubation, out var baby, out var maturation, out var min, out var max)
                ? new RaisingTimes(mating, mode == "Gestation", incubation, baby, maturation, min, max)
                : null;

        /// <summary>
        /// Temperature for the eggs in °C.
        /// </summary>
        public (double min, double max)? EggTemperature(Species species) =>
            species?.breeding is { } b && (b.eggTempMin != 0 || b.eggTempMax != 0) ? (b.eggTempMin, b.eggTempMax) : null;

        /// <summary>
        /// 0 to 1
        /// </summary>
        public double MaturationOf(Creature creature)
        {
            if (creature.growingUntil == null) return 1;
            var total = creature.Species?.breeding?.maturationTimeAdjusted ?? 0;
            return total <= 0 ? 1 : Math.Clamp(1 - Remaining(creature).TotalSeconds / total, 0, 1);
        }

        public TimeSpan Remaining(Creature creature) => creature.growingPaused ? creature.growingLeft
            : creature.growingUntil is { } until && until > DateTime.Now ? until - DateTime.Now : TimeSpan.Zero;

        public bool IsGrowing(Creature creature) => Remaining(creature) > TimeSpan.Zero;

        public static GrowthPhase PhaseOf(double maturation) =>
            maturation < BabyUntil ? GrowthPhase.Baby : maturation < JuvenileUntil ? GrowthPhase.Juvenile : maturation < 1 ? GrowthPhase.Adolescent : GrowthPhase.Adult;

        /// <summary>
        /// Time until the creature eats from a trough.
        /// </summary>
        public TimeSpan UntilJuvenile(Creature creature) =>
            MaturationOf(creature) is var maturation && maturation < BabyUntil ? TimeSpan.FromSeconds((BabyUntil - maturation) * creature.Species.breeding.maturationTimeAdjusted) : TimeSpan.Zero;

        public DateTime GrownAt(Species species, double maturation) => DateTime.Now.AddSeconds((1 - maturation) * species.breeding.maturationTimeAdjusted);

        /// <summary>
        /// Food the species eats while it is growing.
        /// </summary>
        public IReadOnlyList<string> FoodsOf(Species species) =>
            (species?.taming?.eats ?? Array.Empty<string>()).Concat(species?.taming?.eatsAlsoPostTame ?? Array.Empty<string>()).Distinct()
            .Where(f => Values.V.GetTamingFood(species, f)?.foodValue > 0).ToArray();

        /// <returns>Null if the values are unknown.</returns>
        public int? FoodNeeded(Species species, string food, double from, double until)
        {
            var multipliers = Values.V.currentServerMultipliers;
            var value = Values.V.GetTamingFood(species, food)?.foodValue ?? 0;
            return value > 0 && Trough.FoodAmountFromUntil(species, multipliers.BabyFoodConsumptionSpeedMultiplier, multipliers.DinoCharacterFoodDrainMultiplier,
                multipliers.TamedDinoCharacterFoodDrainMultiplier, from, until, out var total)
                ? (int)Math.Ceiling(total / value)
                : null;
        }

        /// <summary>
        /// Imprinting per cuddle, 0 to 1, and the time between two cuddles.
        /// </summary>
        public (double gain, TimeSpan interval)? Imprinting(Species species) => species?.breeding is { maturationTimeAdjusted: > 0 } b
            ? (Ark.ImprintingGainPerCuddle(b.maturationTimeAdjusted), CuddleInterval * Values.V.currentServerMultipliers.BabyCuddleIntervalMultiplier)
            : null;
    }
}
