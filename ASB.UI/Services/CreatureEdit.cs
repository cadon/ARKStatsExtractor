using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.UI.Components;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Options and conversions for the forms that edit a creature.
    /// </summary>
    internal static class CreatureEdit
    {
        private static readonly CreatureStatus[] Statuses = { CreatureStatus.Available, CreatureStatus.Cryopod, CreatureStatus.Obelisk, CreatureStatus.Unavailable, CreatureStatus.Dead };

        public static Option<CreatureStatus>[] StatusOptions(Display display) => Statuses.Select(s => new Option<CreatureStatus>(s, display.Status(s))).ToArray();

        /// <param name="child">Its descendants cannot be its parents, null for a new creature.</param>
        public static IEnumerable<Option<Creature>> ParentOptions(Texts texts, LibraryService library, Species species, Sex sex, Creature child) =>
            library.Creatures.Where(c => (c.Species == species || species.matesWith?.Contains(c.Species.blueprintPath) == true)
                                         && (species.NoGender || c.sex == sex) && (child == null || !LibraryService.IsAncestor(child, c)))
                .OrderBy(c => c.name, StringComparer.CurrentCultureIgnoreCase)
                .Select(c => new Option<Creature>(c, texts["{0} (nível {1})", c.name, c.LevelHatched]))
                .Prepend(new Option<Creature>(null, texts["Não informado"]));

        public static List<string> ParseTags(string text) =>
            (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
    }
}
