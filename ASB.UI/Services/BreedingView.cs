using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;

namespace ASB.UI.Services
{
    /// <summary>
    /// Species and creature of the breeding page. They are kept when the user visits another page.
    /// </summary>
    public sealed class BreedingView
    {
        private readonly LibraryService _library;
        private Guid _partnerOf;
        private Species _species;
        private HashSet<Guid> _only;

        public BreedingView(LibraryService library) => _library = library;

        /// <summary>
        /// Species of the suggestions, at first the one with the most creatures.
        /// </summary>
        public Species Species
        {
            get => PartnerOf?.Species ?? (_species != null && _library.Creatures.Any(c => c.Species == _species) ? _species
                : _library.Creatures.GroupBy(c => c.Species).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key);
            set => (_species, _partnerOf, _only) = (value, Guid.Empty, null);
        }

        /// <summary>
        /// Only partners of this creature are suggested, null: all pairs.
        /// </summary>
        public Creature PartnerOf => _partnerOf == Guid.Empty ? null : _library.Creatures.FirstOrDefault(c => c.guid == _partnerOf);

        /// <summary>
        /// Only pairs of these creatures are suggested, null: all creatures of the species.
        /// </summary>
        public IReadOnlySet<Guid> Only => _only;

        public void ShowPartnersOf(Creature creature) => (_species, _partnerOf, _only) = (creature.Species, creature.guid, null);

        /// <param name="creatures">Creatures of the same species.</param>
        public void ShowOnly(IReadOnlyCollection<Creature> creatures) => (_species, _partnerOf, _only) = (creatures.First().Species, Guid.Empty, creatures.Select(c => c.guid).ToHashSet());

        public void ShowAllPairs() => (_partnerOf, _only) = (Guid.Empty, null);
    }
}
