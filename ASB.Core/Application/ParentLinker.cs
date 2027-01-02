using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;

namespace ASB.Application
{
    /// <summary>
    /// Connects creatures with their parents. Unknown parents are added as placeholders, so siblings are recognized.
    /// </summary>
    public static class ParentLinker
    {
        /// <summary>
        /// Call after a library was loaded.
        /// </summary>
        /// <returns>Number of creatures that were removed because they existed more than once.</returns>
        public static int LinkAll(CreatureCollection library)
        {
            var removed = RemoveDuplicates(library);
            Link(library, library.creatures.ToArray());

            var byGuid = library.creatures.ToDictionary(c => c.guid);
            foreach (var timer in library.incubationListEntries)
            {
                if (byGuid.TryGetValue(timer.motherGuid, out var mother)) timer.Mother = mother;
                if (byGuid.TryGetValue(timer.fatherGuid, out var father)) timer.Father = father;
            }
            foreach (var timer in library.timerListEntries)
                if (byGuid.TryGetValue(timer.creatureGuid, out var creature)) timer.creature = creature;
            return removed;
        }

        public static void Link(CreatureCollection library, IEnumerable<Creature> creatures)
        {
            var byGuid = library.creatures.ToDictionary(c => c.guid);
            foreach (var c in creatures)
            {
                if (c.motherGuid == Guid.Empty && c.fatherGuid == Guid.Empty) continue;
                c.Mother = Find(library, byGuid, c, c.motherGuid, c.motherName, Sex.Female);
                c.Father = Find(library, byGuid, c, c.fatherGuid, c.fatherName, Sex.Male);
            }
        }

        private static Creature Find(CreatureCollection library, Dictionary<Guid, Creature> byGuid, Creature child, Guid guid, string name, Sex sex)
        {
            if (guid == Guid.Empty) return null;
            if (byGuid.TryGetValue(guid, out var parent)) return parent;
            if (FindArchetype(library, child.speciesBlueprint, name, sex) is { } archetype) return archetype;

            var placeholder = new Creature(child.Species, string.IsNullOrEmpty(name) ? $"{(sex == Sex.Female ? "Mother" : "Father")} of {child.name}" : name, sex: sex, levelStep: library.getWildLevelStep())
            {
                guid = guid,
                speciesBlueprint = child.speciesBlueprint,
                Status = CreatureStatus.Unavailable,
                flags = CreatureFlags.Placeholder
            };
            byGuid.Add(guid, placeholder);
            library.creatures.Add(placeholder);
            return placeholder;
        }

        /// <summary>
        /// An archetype is a creature the user created to represent all creatures with this name.
        /// </summary>
        public static Creature FindArchetype(CreatureCollection library, string speciesBlueprint, string name, Sex sex) =>
            string.IsNullOrEmpty(name) ? null
                : library.creatures.FirstOrDefault(c => c.flags.HasFlag(CreatureFlags.Archetype) && c.speciesBlueprint == speciesBlueprint
                                                        && c.name == name && (c.sex == sex || c.sex == Sex.Unknown));

        /// <summary>
        /// A placeholder is removed if the creature itself exists. If different creatures have the same id, all of them are kept and get a new id.
        /// </summary>
        private static int RemoveDuplicates(CreatureCollection library)
        {
            var kept = new List<Creature>(library.creatures.Count);
            foreach (var group in library.creatures.GroupBy(c => c.guid))
            {
                var creatures = group.OrderBy(c => c.flags.HasFlag(CreatureFlags.Placeholder)).ToArray();
                var first = creatures[0];
                kept.Add(first);
                foreach (var other in creatures.Skip(1).Where(c => !c.flags.HasFlag(CreatureFlags.Placeholder) && !IsSame(first, c)))
                {
                    other.guid = Guid.NewGuid();
                    kept.Add(other);
                }
            }
            var removed = library.creatures.Count - kept.Count;
            if (removed > 0 || kept.Select(c => c.guid).Distinct().Count() != library.creatures.Select(c => c.guid).Distinct().Count())
                library.creatures = kept;
            return removed;
        }

        private static bool IsSame(Creature a, Creature b) =>
            a.name?.Trim() == b.name?.Trim()
            && (a.levelsWild ?? Array.Empty<int>()).SequenceEqual(b.levelsWild ?? Array.Empty<int>())
            && (a.colors ?? Array.Empty<byte>()).SequenceEqual(b.colors ?? Array.Empty<byte>());
    }
}
