using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ARKBreedingStats.Library;
using ARKBreedingStats.mods;
using ARKBreedingStats.species;
using ARKBreedingStats.values;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// Loads the game values offline and creates fictional creatures that are possible in the game.
    /// </summary>
    internal static class TestGame
    {
        public static readonly string[] Games = { Ark.Ase, Ark.Asa };
        public static readonly string[] Servers = { "official", "custom", "singleplayer" };
        public static readonly string[] Origins = { "wild", "tamed", "bred" };

        /// <summary>
        /// Species with different stat behaviour, e.g. flyers, negative taming bonuses, stats that cannot be leveled.
        /// </summary>
        public static readonly string[] SampleSpecies =
        {
            "/Game/PrimalEarth/Dinos/Rex/Rex_Character_BP.Rex_Character_BP",
            "/Game/PrimalEarth/Dinos/Rex/BionicRex_Character_BP.BionicRex_Character_BP",
            "/Game/PrimalEarth/Dinos/Giganotosaurus/Gigant_Character_BP.Gigant_Character_BP",
            "/Game/PrimalEarth/Dinos/Griffin/Griffin_Character_BP.Griffin_Character_BP",
            "/Game/PrimalEarth/Dinos/Ptero/Ptero_Character_BP.Ptero_Character_BP",
            "/Game/PrimalEarth/Dinos/Quetzalcoatlus/Quetz_Character_BP.Quetz_Character_BP",
            "/Game/PrimalEarth/Dinos/Otter/Otter_Character_BP.Otter_Character_BP",
            "/Game/PrimalEarth/Dinos/Diplodocus/Diplodocus_Character_BP.Diplodocus_Character_BP",
            "/Game/PrimalEarth/Dinos/Procoptodon/Procoptodon_Character_BP.Procoptodon_Character_BP",
            "/Game/PrimalEarth/Dinos/Oviraptor/Oviraptor_Character_BP.Oviraptor_Character_BP",
            "/Game/PrimalEarth/Dinos/Troodon/Troodon_Character_BP.Troodon_Character_BP",
            "/Game/Aberration/Dinos/Basilisk/Basilisk_Character_BP.Basilisk_Character_BP",
            "/Game/Extinction/Dinos/IceJumper/IceJumper_Character_BP.IceJumper_Character_BP",
            "/Game/Extinction/Dinos/Owl/Owl_Character_BP.Owl_Character_BP",
            "/Game/ASA/Dinos/Acrocanthosaurus/Acrocanthosaurus_Character_BP.Acrocanthosaurus_Character_BP"
        };

        /// <summary>
        /// Loads the values of the game and applies the multipliers. No file is downloaded.
        /// </summary>
        public static CreatureCollection Load(string game, string server = "official", params string[] modFiles)
        {
            // set explicitly, the results must not depend on local settings
            var settings = Properties.Settings.Default;
            settings.SwitchFoodTaTm = true;
            settings.IgnoreSexInBreedingPlan = false;
            settings.MoveMutationLevelsOnExtractionIfUnique = true;
            settings.ImportLowerBoundTE = 0;
            settings.ImportExportUseTamerStringForOwner = false;

            var manifest = ModsManifest.TryLoadModManifestFile().GetAwaiter().GetResult();
            // OnlineAvailable is not set on purpose, so missing or outdated files are never downloaded
            manifest.Initialize();
            Values.V.SetModsManifest(manifest);
            Values.V.LoadValues(true, out var error, out _);
            if (error != null) throw new InvalidOperationException(error);

            var files = (game == Ark.Asa ? new[] { "ASA-values.json" } : Array.Empty<string>()).Concat(modFiles).ToArray();
            var mods = new List<Mod>();
            if (files.Any()) Values.V.LoadModValues(files, true, out mods, out _);

            var collection = new CreatureCollection
            {
                Game = game,
                ModList = mods,
                serverMultipliers = Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official)
            };
            SetServer(collection, server);
            return collection;
        }

        public static void SetServer(CreatureCollection collection, string server)
        {
            var multipliers = Values.V.serverMultipliersPresets.GetPreset(ServerMultipliersPresets.Official);
            multipliers.SinglePlayerSettings = server == "singleplayer";
            if (server == "custom")
            {
                multipliers.BabyImprintingStatScaleMultiplier = 1.5;
                multipliers.AllowFlyerSpeedLeveling = true;
                multipliers.AllowSpeedLeveling = true;
                for (var s = 0; s < Stats.StatsCount; s++)
                {
                    multipliers.statMultipliers[s][ServerMultipliers.IndexLevelDom] *= 1.7;
                    if (s != Stats.Torpidity) multipliers.statMultipliers[s][ServerMultipliers.IndexLevelWild] *= 1.2;
                }
            }
            collection.serverMultipliers = multipliers;
            CreatureCollection.CurrentCreatureCollection = collection;
            Values.V.ApplyMultipliers(collection);
        }

        public static IEnumerable<Species> AvailableSampleSpecies() =>
            SampleSpecies.Select(Values.V.SpeciesByBlueprint).Where(s => s != null);

        /// <summary>
        /// Creates a creature like the game does: the taming bonus is added to the wild level, the resulting levels are distributed.
        /// </summary>
        public static TestCreature Create(Species species, string origin, string game, int seed)
        {
            var random = new Lcg(seed);
            var c = new TestCreature { Species = species, Origin = origin };
            var wildLevel = 5 * random.Next(4, 31);
            c.TamingEffectiveness = origin == "tamed" ? random.Next(300, 1000) / 1000d : origin == "bred" ? 1 : 0;
            c.Imprinting = origin == "bred" ? random.Next(0, 5) / 4d : 0;
            var levels = origin == "tamed" ? (int)Math.Floor(wildLevel * (1 + c.TamingEffectiveness / 2)) : wildLevel;

            // speed levels exist in ASE, but don't change the value
            var wildStats = Enumerable.Range(0, Stats.StatsCount)
                .Where(s => s != Stats.Torpidity && species.UsesStat(s) && species.CanLevelUpWildOrHaveMutations(s)).ToArray();
            for (var i = 1; i < levels; i++) c.Wild[wildStats[random.Next(0, wildStats.Length)]]++;
            if (origin == "bred" && game == Ark.Asa)
                foreach (var s in wildStats.Where(s => s != Stats.SpeedMultiplier))
                    if (random.Next(0, 3) == 0) c.Mutated[s] = 2 * random.Next(1, 5);
            c.Wild[Stats.Torpidity] = c.Wild.Sum() + c.Mutated.Sum();

            if (origin != "wild")
                foreach (var s in new[] { Stats.Health, Stats.Weight, Stats.MeleeDamageMultiplier })
                    if (species.UsesStat(s) && species.stats[s].IncPerTamedLevel > 0) c.Dom[s] = random.Next(0, 10);
            c.CalculateValues();
            return c;
        }

        public static int Seed(params object[] parts) =>
            string.Join("|", parts).Aggregate(17, (hash, ch) => unchecked(hash * 31 + ch)) & 0x7fffffff;

        /// <summary>
        /// 9 significant digits are more precise than the float values of the game, but independent of the last bits of a double.
        /// </summary>
        public static string Format(double value) => value.ToString("G9", CultureInfo.InvariantCulture);
        public static string Format(IEnumerable<double> values) => string.Join(",", values.Select(Format));

        /// <summary>
        /// Small random number generator, so the test creatures don't depend on the .NET version.
        /// </summary>
        public sealed class Lcg
        {
            private uint _state;
            public Lcg(int seed) { _state = (uint)seed; Next(0, 2); }
            public int Next(int min, int max)
            {
                _state = unchecked(_state * 1664525 + 1013904223);
                return min + (int)((_state >> 8) % (uint)(max - min));
            }
        }
    }

    internal sealed class TestCreature
    {
        public Species Species;
        public string Origin;
        public double TamingEffectiveness;
        public double Imprinting;
        public readonly int[] Wild = new int[Stats.StatsCount];
        public readonly int[] Mutated = new int[Stats.StatsCount];
        public readonly int[] Dom = new int[Stats.StatsCount];
        /// <summary>
        /// The values as float, like in an export file.
        /// </summary>
        public double[] Values;
        public int Level => 1 + Wild[Stats.Torpidity] + Dom.Sum();
        public bool Bred => Origin == "bred";
        public bool Tamed => Origin == "tamed";

        public void CalculateValues(bool asDisplayed = false) =>
            Values = Enumerable.Range(0, Stats.StatsCount).Select(s => !Species.UsesStat(s) ? 0
                : asDisplayed ? StatValueCalculation.CalculateValue(Species, s, Wild[s], Mutated[s], Dom[s], Origin != "wild", TamingEffectiveness, Imprinting, true)
                : (float)StatValueCalculation.CalculateValue(Species, s, Wild[s], Mutated[s], Dom[s], Origin != "wild", TamingEffectiveness, Imprinting, false)).ToArray();

        /// <summary>
        /// Values of a creature affected by the troodonism bug of the game.
        /// Calculated here to be independent of StatValueCalculation, which is checked with these values, too.
        /// </summary>
        public void CalculateTroodonismValues(Troodonism.AffectedStats affectedStats)
        {
            var stats = Troodonism.SelectStats(Species.stats, Species.altStats, affectedStats);
            Values = Enumerable.Range(0, Stats.StatsCount).Select(s =>
            {
                if (!Species.UsesStat(s)) return 0;
                var stat = stats[s];
                var value = stat.BaseValue * (1 + Wild[s] * stat.IncPerWildLevel);
                if (Tamed)
                    value = (value * (s == Stats.Health ? Species.TamedBaseHealthMultiplier ?? 1 : 1) + stat.AddWhenTamed)
                        * (1 + stat.MultAffinity * (stat.MultAffinity > 0 ? TamingEffectiveness : 1)) * (1 + Dom[s] * stat.IncPerTamedLevel);
                return (double)(float)value;
            }).ToArray();
        }

        public Creature ToCreature(string name, Sex sex, Guid guid) =>
            new Creature(Species, name, "Owner", "Tribe", sex, Wild, Dom, Mutated, Origin == "wild" ? -3 : TamingEffectiveness, Bred, Imprinting) { guid = guid };
    }
}
