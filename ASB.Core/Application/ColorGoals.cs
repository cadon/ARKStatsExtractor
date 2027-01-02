using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.BreedingPlanning;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using Newtonsoft.Json;

namespace ASB.Application
{
    /// <summary>
    /// Colors with a name, so they can be used for several species.
    /// </summary>
    /// <param name="Colors">Color id per region, null if the region doesn't matter.</param>
    public sealed record SavedColorPattern(string Name, byte?[] Colors);

    /// <summary>
    /// What the offspring can inherit in one color region.
    /// </summary>
    /// <param name="Mother">The mother has the color.</param>
    public sealed record InheritedColor(int Region, byte Wanted, bool Mother, bool Father)
    {
        public bool IsPossible => Mother || Father;

        /// <summary>
        /// Without mutations. The color of a region is from either of the parents with the same probability.
        /// </summary>
        public double Chance => Mother && Father ? 1 : IsPossible ? .5 : 0;
    }

    /// <summary>
    /// Colors the user wants to combine by breeding.
    /// </summary>
    public static class ColorGoals
    {
        /// <summary>
        /// Regions with a wanted color the species has. Regions that are not visible are only used if the user wants that.
        /// </summary>
        public static int[] Regions(Species species, byte?[] colors, bool includeInvisible) => Enumerable.Range(0, Ark.ColorRegionCount)
            .Where(r => colors?.ElementAtOrDefault(r) != null && (includeInvisible || species.EnabledColorRegions?.ElementAtOrDefault(r) != false)).ToArray();

        public static InheritedColor[] Compare(Creature mother, Creature father, byte?[] colors, IEnumerable<int> regions) =>
            regions.Select(r => new InheritedColor(r, colors[r]!.Value, mother.colors?[r] == colors[r], father.colors?[r] == colors[r])).ToArray();

        /// <summary>
        /// Reads the color patterns saved by the original application (colorPatterns.json).
        /// </summary>
        /// <exception cref="InvalidDataException"></exception>
        public static IReadOnlyList<SavedColorPattern> ReadOriginal(string path)
        {
            try
            {
                var patterns = JsonConvert.DeserializeObject<List<ARKBreedingStats.BreedingPlanning.ColorPattern>>(File.ReadAllText(path)) ?? new();
                return patterns.Where(p => p?.ColorIds?.Length == Ark.ColorRegionCount && !string.IsNullOrWhiteSpace(p.Name))
                    .Select(p => new SavedColorPattern(p.Name, p.ColorIds.Select((id, r) => p.ConsideredRegions?.ElementAtOrDefault(r) == false ? null : (byte?)id).ToArray())).ToArray();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException(ex.Message, ex);
            }
        }
    }
}
