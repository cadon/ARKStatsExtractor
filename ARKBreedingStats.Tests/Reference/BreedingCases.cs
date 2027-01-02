using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using static ARKBreedingStats.uiControls.StatWeighting;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// Creatures and options for the comparison of the suggested pairs and their order.
    /// </summary>
    internal sealed class BreedingCase
    {
        /// <summary>The original application draws every pair, more of them would take too long.</summary>
        public const int MaxPairs = 15;
        public const string HiddenServer = "Server 2";

        public string Name;
        public BreedingScore.BreedingMode Mode;
        public int MutationLimit = -1;
        public bool MutationLimitForOnePartner, IncludeWaiting, IncludeCryopods, OnlyBestPairOfFemale, AvoidLevelLimit, ConsiderMutationLevels, IgnoreSex, OnlySameSpecies, HideServer;
        public Func<Creature, bool> OnlyWith;
        public double[] Weights = Enumerable.Repeat(1d, Stats.StatsCount).ToArray();
        public StatValueEvenOdd[] OddEven = new StatValueEvenOdd[Stats.StatsCount];

        /// <summary>
        /// The original application shows no pairs for a chosen creature of a species without sex, that is not a reference.
        /// </summary>
        public static IEnumerable<BreedingCase> For(Species species) => All().Where(c => !species.NoGender || c.OnlyWith == null);

        private static IEnumerable<BreedingCase> All()
        {
            foreach (var mode in Enum.GetValues<BreedingScore.BreedingMode>())
            {
                BreedingCase New(string name) => new BreedingCase { Mode = mode, Name = $"{mode} {name}" };
                BreedingCase With(string name, Action<BreedingCase> change)
                {
                    var c = New(name);
                    change(c);
                    return c;
                }

                yield return New("default");
                yield return With("weighted", c =>
                {
                    c.Weights[Stats.Health] = 3;
                    c.Weights[Stats.Stamina] = 0.5;
                    c.Weights[Stats.Oxygen] = 0;
                    c.Weights[Stats.Food] = -1;
                    c.Weights[Stats.MeleeDamageMultiplier] = 2;
                });
                yield return With("odd and even", c => (c.OddEven[Stats.Health], c.OddEven[Stats.Weight]) = (StatValueEvenOdd.Odd, StatValueEvenOdd.Even));
                yield return With("limit 2", c => c.MutationLimit = 2);
                yield return With("limit 2 for one partner", c => (c.MutationLimit, c.MutationLimitForOnePartner) = (2, true));
                yield return With("waiting", c => c.IncludeWaiting = true);
                yield return With("cryopods", c => c.IncludeCryopods = true);
                yield return With("best of female", c => c.OnlyBestPairOfFemale = true);
                yield return With("level limit", c => c.AvoidLevelLimit = true);
                yield return With("mutation levels", c => c.ConsiderMutationLevels = true);
                yield return With("ignore sex", c => c.IgnoreSex = true);
                yield return With("same species", c => c.OnlySameSpecies = true);
                yield return With("server hidden", c => c.HideServer = true);
                yield return With("for a female", c => c.OnlyWith = x => x.sex == Sex.Female);
                yield return With("for a male", c => c.OnlyWith = x => x.sex == Sex.Male);
            }
        }

        public static Species[] SpeciesOf(string game)
        {
            var species = new List<Species> { Values.V.SpeciesByBlueprint(TestGame.SampleSpecies[0]) };
            species.Add(Values.V.Species.Where(s => s.NoGender && s.IsDomesticable && s.breeding != null && s.matesWith == null).OrderBy(s => s.blueprintPath, StringComparer.Ordinal).First());
            if (game == Ark.Asa)
                species.Add(Values.V.Species.Where(s => s.matesWith?.Any(m => Values.V.SpeciesByBlueprint(m) != null) == true && !s.NoGender).OrderBy(s => s.blueprintPath, StringComparer.Ordinal).First());
            return species.Where(s => s != null).ToArray();
        }

        public static void AddCreatures(CreatureCollection library, IEnumerable<Species> allSpecies, string game)
        {
            library.maxServerLevel = 300;
            library.maxDomLevel = 88;
            foreach (var species in allSpecies)
            {
                var variants = new[] { species }.Concat((species.matesWith ?? Array.Empty<string>()).Select(m => Values.V.SpeciesByBlueprint(m)).Where(s => s != null && s != species)).Take(2).ToArray();
                for (var i = 0; i < 20; i++)
                {
                    var random = new TestGame.Lcg(TestGame.Seed(species.blueprintPath, game, "breeding", i));
                    var c = TestGame.Create(variants[i % 4 == 3 ? variants.Length - 1 : 0], "bred", game, TestGame.Seed(species.blueprintPath, game, i));
                    var guid = new Guid(TestGame.Seed(species.blueprintPath, i), (short)i, 1, new byte[8]);
                    // names have different levels in the species, so pairs with the same score are not sorted by chance
                    var creature = c.ToCreature($"{(char)('A' + i)}", i % 2 == 0 ? Sex.Female : Sex.Male, guid);
                    creature.server = "Server " + (1 + i % 3);
                    creature.mutationsMaternal = random.Next(0, 5);
                    creature.Status = i == 5 ? CreatureStatus.Cryopod : i == 6 ? CreatureStatus.Dead : i == 7 ? CreatureStatus.Obelisk : CreatureStatus.Available;
                    if (i == 8) creature.flags |= CreatureFlags.Neutered;
                    if (i == 9) creature.cooldownUntil = new DateTime(2999, 1, 1);
                    if (i == 10) creature.growingUntil = new DateTime(2999, 1, 1);
                    library.creatures.Add(creature);
                }
            }
        }

        public string Describe(string game, Species species, IReadOnlyCollection<BreedingPair> pairs) => Describe(game, species, pairs.Select(p => (p.Mother, p.Father)).ToArray());

        public string Describe(string game, Species species, IReadOnlyCollection<(Creature mother, Creature father)> pairs) =>
            $"{game} {species.name} {Name}: {pairs.Count} pairs {string.Join(" ", pairs.Select(p => p.mother.name + p.father.name))}";
    }
}
