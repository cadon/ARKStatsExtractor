using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.Traits;

namespace ASB.Application
{
    /// <summary>
    /// A creature the user is about to save: the determined levels and the information that can be edited.
    /// </summary>
    public sealed class CreatureDraft
    {
        public required Species Species { get; init; }
        public required CreatureOrigin Origin { get; init; }
        public required int Level { get; init; }
        public required double[] Values { get; init; }

        /// <summary>
        /// Null if the file contains the levels, i.e. they don't need to be calculated.
        /// </summary>
        public ExtractionOutcome Outcome { get; init; }

        /// <summary>
        /// Levels of the file, null if they were calculated.
        /// </summary>
        public StatLevels[] KnownLevels { get; init; }
        public double KnownTamingEffectiveness { get; init; }
        public double KnownImprinting { get; init; }

        public StatLevels[] Levels => KnownLevels ?? Outcome.Levels;
        public double TamingEffectiveness => Origin == CreatureOrigin.Wild ? -3 : Outcome?.TamingEffectiveness ?? KnownTamingEffectiveness;
        public double Imprinting => Outcome?.Imprinting ?? KnownImprinting;

        /// <summary>
        /// The creature in the library if it was saved before.
        /// </summary>
        public Creature Existing { get; init; }
        public string FilePath { get; init; }

        // identity, set by the import
        public Guid Guid { get; init; }
        public long ArkId { get; init; }

        // information the user can edit
        public string Name { get; set; } = string.Empty;
        public Sex Sex { get; set; }
        public string Owner { get; set; }
        public string Tribe { get; set; }
        public string Server { get; set; }
        public string Note { get; set; }
        public CreatureStatus Status { get; set; }
        public CreatureFlags Flags { get; set; }
        public Creature Mother { get; set; }
        public Creature Father { get; set; }
        public int MutationsMaternal { get; set; }
        public int MutationsPaternal { get; set; }
        public byte[] Colors { get; set; }
        public byte[] OtherPossibleColors { get; init; }
        public string ImprinterName { get; init; }
        public DateTime? GrowingUntil { get; set; }
        public DateTime? CooldownUntil { get; set; }
        public DateTime? DomesticatedAt { get; init; }
        public IReadOnlyList<CreatureTrait> Traits { get; set; }
        public List<string> Tags { get; set; } = new();

        /// <summary>
        /// Parents that are not in the library yet.
        /// </summary>
        public Guid UnknownMother { get; init; }
        public Guid UnknownFather { get; init; }
        public string MotherName { get; init; }
        public string FatherName { get; init; }

        public Creature ToCreature(int? levelStep)
        {
            var creature = new Creature(Species, Name?.Trim(), Owner, Tribe, Sex, Levels.Select(l => l.Wild).ToArray(), Levels.Select(l => l.Dom).ToArray(),
                Levels.Select(l => l.Mutated).ToArray(), TamingEffectiveness, Origin == CreatureOrigin.Bred, Imprinting, levelStep)
            {
                Mother = Mother,
                Father = Father,
                motherName = Mother == null ? MotherName : null,
                fatherName = Father == null ? FatherName : null,
                flags = Flags,
                note = Note,
                server = Server,
                imprinterName = ImprinterName,
                cooldownUntil = CooldownUntil,
                growingUntil = GrowingUntil,
                domesticatedAt = DomesticatedAt?.Year > 2014 ? DomesticatedAt : null,
                addedToLibrary = DateTime.Now,
                mutationsMaternal = MutationsMaternal,
                mutationsPaternal = MutationsPaternal,
                Status = Status,
                colors = Colors ?? new byte[Ark.ColorRegionCount],
                ColorIdsAlsoPossible = OtherPossibleColors,
                guid = Guid != Guid.Empty ? Guid : Guid.NewGuid(),
                ArkId = ArkId,
                Traits = Traits?.ToArray(),
                tags = Tags
            };
            if (Mother == null) creature.motherGuid = UnknownMother;
            if (Father == null) creature.fatherGuid = UnknownFather;
            creature.ArkIdImported = Utils.IsArkIdImported(ArkId, creature.guid);
            creature.InitializeArkIdInGame();
            creature.InitializeFlags();
            return creature;
        }
    }
}
