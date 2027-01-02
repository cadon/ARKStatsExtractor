using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.Infrastructure;

namespace ASB.DevHost
{
    /// <summary>
    /// Fictional library and export files, so the pages can be tested without personal data.
    /// </summary>
    internal static class Samples
    {
        private static readonly string[] SpeciesNames = { "Rex", "Argentavis", "Raptor", "Ankylosaurus", "Therizinosaur", "Yutyrannus", "Pteranodon", "Megatherium" };

        public static void Create(LibraryService library, PreferencesStore preferences, string libraryPath, string folder, int count)
        {
            library.Create(libraryPath, Ark.Asa);
            var species = SpeciesNames.Select(SpeciesOf).ToArray();
            foreach (var s in species)
                foreach (var creature in DummyCreatures.CreateCreatures(Math.Max(1, count / species.Length), s, breedGenerations: 1))
                    library.Add(creature);
            library.SaveAsync().GetAwaiter().GetResult();

            var exports = Path.Combine(folder, "exports");
            Directory.CreateDirectory(exports);
            var rex = species[0];
            WriteExport(exports, 1, "Aurora", rex, new[] { 31, 28, 0, 27, 25, 0, 0, 25, 31, 0, 0, 0 }, new[] { 12, 0, 0, 0, 0, 0, 0, 0, 20, 0, 0, 0 }, 0.95, 0);
            WriteExport(exports, 2, "Brasa", rex, new[] { 40, 25, 0, 30, 22, 0, 0, 33, 44, 0, 0, 0 }, new int[Stats.StatsCount], 1, 0.6);
            WriteExport(exports, 3, "Ventania", species[1], new[] { 22, 30, 0, 18, 26, 0, 0, 35, 21, 0, 0, 0 }, new[] { 0, 10, 0, 0, 0, 0, 0, 15, 0, 0, 0, 0 }, 0.9, 0);
            // the values don't match, because the server has other multipliers
            WriteExport(exports, 4, "Trovão", rex, new[] { 20, 20, 0, 20, 20, 0, 0, 20, 20, 0, 0, 0 }, new[] { 30, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 0.9, 0, 1.37);
            preferences.Update(p => p.ExportFolder = exports);
        }

        private static Species SpeciesOf(string name) => Values.V.Species.First(s => s.name == name && s.IsDomesticable && string.IsNullOrEmpty(s.VariantInfo));

        private static void WriteExport(string folder, int id, string name, Species species, int[] wild, int[] dom, double effectiveness, double imprinting, double factor = 1)
        {
            string F(double v) => v.ToString("0.000000", CultureInfo.InvariantCulture);
            wild = wild.ToArray();
            wild[Stats.Torpidity] = wild.Sum();
            var lines = new List<string>
            {
                "[Dino Data]", "DinoID1=" + id, "DinoID2=" + (id + 1000), $"DinoClass={species.blueprintPath}_C",
                "bIsFemale=" + (id % 2 == 1), "bNeutered=False", "TamerString=Tribo de Teste", "TamedName=" + name,
                "ImprinterName=" + (imprinting > 0 ? "Jogador de Teste" : ""), "RandomMutationsMale=0", "RandomMutationsFemale=0",
                "BabyAge=1.000000", "CharacterLevel=" + (1 + wild[Stats.Torpidity] + dom.Sum()), "DinoImprintingQuality=" + F(imprinting),
                "[Colorization]", "ColorSet[0]=(R=1.000000,G=0.000000,B=0.000000,A=1.000000)",
                "[Max Character Status Values]"
            };
            for (var s = 0; s < Stats.StatsCount; s++)
            {
                var value = species.UsesStat(s) ? StatValueCalculation.CalculateValue(species, s, wild[s], 0, dom[s], true, effectiveness, imprinting, false) : 0;
                if (dom[s] > 0) value *= factor;
                lines.Add($"Stat{s}={F(value - (Stats.IsPercentage(s) && value > 0 ? 1 : 0))}");
            }
            lines.Add("[DinoAncestors]");
            lines.Add("DinoAncestorsCount=0");
            File.WriteAllLines(Path.Combine(folder, $"DinoExport_{id}{id + 1000}.ini"), lines);
        }
    }
}
