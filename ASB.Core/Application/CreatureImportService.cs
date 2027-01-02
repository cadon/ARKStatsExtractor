using System;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.importExported;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.Properties;
using ARKBreedingStats.miscClasses;

namespace ASB.Application
{
    public enum ImportProblem { None, NotReadable, NotACreature, UnknownSpecies }

    /// <param name="Draft">Null if the file cannot be used.</param>
    /// <param name="Details">Message of the reader, in English.</param>
    /// <param name="Values">Content of a file of the game, so it can be corrected by the user.</param>
    public sealed record ImportResult(CreatureDraft Draft, ImportProblem Problem = ImportProblem.None, string Details = null, CreatureValues Values = null);

    /// <summary>
    /// Reads creatures of export files: the ones the game creates (ini) and the ones of the mod Export Gun (sav, json).
    /// </summary>
    public sealed class CreatureImportService
    {
        // an imprinting that is only the result of the skill, not of raising the creature
        private const double SmallestImprintingOfSkill = 0.01;
        private const double ImprintingTolerance = 0.00001;
        private const int HighestBondedTamingRank = 3;

        private readonly ExtractionService _extraction;
        private readonly MutationResolutionService _mutations;

        public CreatureImportService(ExtractionService extraction, MutationResolutionService mutations)
        {
            _extraction = extraction;
            _mutations = mutations;
        }

        public static bool IsSupported(string path) => IsExportOfGame(path) || IsExportGun(path);

        private static bool IsExportOfGame(string path) => Path.GetExtension(path).Equals(".ini", StringComparison.OrdinalIgnoreCase);

        private static bool IsExportGun(string path) => Path.GetExtension(path).ToLowerInvariant() is ".sav" or ".json";

        public ImportResult Import(string path, CreatureCollection library)
        {
            try
            {
                if (IsExportGun(path)) return ImportExportGunFile(path, library);

                var values = ImportExported.ReadExportedCreature(path);
                if (values == null) return new ImportResult(null, ImportProblem.NotACreature);
                if (values.Species == null) return new ImportResult(null, ImportProblem.UnknownSpecies, values.speciesBlueprint);
                values.growingUntil -= AgeOf(path);
                return new ImportResult(Prepare(values, library, path), Values: values);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new ImportResult(null, ImportProblem.NotReadable, ex.Message);
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentException or InvalidDataException or OverflowException)
            {
                return new ImportResult(null, ImportProblem.NotACreature, ex.Message);
            }
        }

        /// <summary>
        /// A file contains the growth at the time of the export, the creature continued to grow since then.
        /// </summary>
        private static TimeSpan AgeOf(string path)
        {
            var age = DateTime.Now - File.GetLastWriteTime(path);
            return age > TimeSpan.Zero ? age : TimeSpan.Zero;
        }

        /// <summary>
        /// Calculates the levels and completes missing information with the creature in the library.
        /// </summary>
        public CreatureDraft Prepare(CreatureValues values, CreatureCollection library, string path = null, bool exactValues = true, bool[] lockedDomLevels = null)
        {
            library.CreatureById(values.guid, values.ARKID, out var existing);
            if (existing != null) KeepKnownInformation(values, existing);
            var mother = values.Mother ?? FindParent(library, values, values.motherGuid, values.motherArkId, values.motherName, Sex.Female);
            var father = values.Father ?? FindParent(library, values, values.fatherGuid, values.fatherArkId, values.fatherName, Sex.Male);

            var outcome = _extraction.Extract(new ExtractionRequest
            {
                Species = values.Species,
                Origin = OriginOf(values),
                Level = values.level,
                StatValues = values.statValues,
                TamingEffectiveness = new MinMaxDouble(values.tamingEffMin, values.tamingEffMax),
                Imprinting = values.imprintingBonus,
                HighPrecision = exactValues,
                MutagenApplied = values.flags.HasFlag(CreatureFlags.MutagenApplied),
                BondedTamingRank = values.BondedTamingRank <= HighestBondedTamingRank ? values.BondedTamingRank : 0,
                ExistingCreature = IsExtracted(existing) ? existing : null,
                DomLevelsLockedToZero = lockedDomLevels ?? ExtractionRequest.DefaultDomLevelsLocked()
            }, library);
            if (outcome.Success)
                _mutations.Resolve(outcome, mother, father, values.mutationCounterMother, values.mutationCounterFather, IsExtracted(existing) ? existing : null, library);

            return new CreatureDraft
            {
                Species = values.Species,
                Origin = outcome.Origin,
                Level = values.level,
                Values = values.statValues,
                Outcome = outcome,
                Existing = IsExtracted(existing) ? existing : null,
                FilePath = path,
                Guid = existing?.guid ?? values.guid,
                ArkId = values.ARKID,
                Name = values.name,
                Sex = values.sex,
                Owner = values.owner,
                Tribe = values.tribe,
                Server = values.server,
                Note = values.note,
                Status = CreatureStatus.Available,
                Flags = values.flags,
                Mother = mother,
                Father = father,
                UnknownMother = IdOf(values.motherGuid, values.motherArkId),
                UnknownFather = IdOf(values.fatherGuid, values.fatherArkId),
                MotherName = values.motherName,
                FatherName = values.fatherName,
                MutationsMaternal = values.mutationCounterMother,
                MutationsPaternal = values.mutationCounterFather,
                Colors = values.colorIDs,
                OtherPossibleColors = values.ColorIdsAlsoPossible,
                // like in the original application the name of the file is not saved, see MutationResolutionService.HasReliableMutations
                ImprinterName = existing?.imprinterName,
                GrowingUntil = values.growingUntil,
                CooldownUntil = values.cooldownUntil,
                DomesticatedAt = values.domesticatedAt,
                Traits = values.Traits,
                Tags = existing?.tags ?? new()
            };
        }

        /// <summary>
        /// Uses another of the possible results of a stat. This can also change the separation of wild and mutated levels.
        /// </summary>
        public void Choose(CreatureDraft draft, int stat, int resultIndex, CreatureCollection library)
        {
            _extraction.Choose(draft.Outcome, stat, resultIndex, library);
            _mutations.Resolve(draft.Outcome, draft.Mother, draft.Father, draft.MutationsMaternal, draft.MutationsPaternal, draft.Existing, library);
        }

        /// <summary>
        /// Export Gun saves the levels, so no calculation is needed.
        /// </summary>
        private static ImportResult ImportExportGunFile(string path, CreatureCollection library)
        {
            var creature = ImportExportGun.LoadCreature(path, out var message, out _, out var values);
            if (creature?.growingUntil != null) creature.growingUntil -= AgeOf(path);
            return creature == null
                ? new ImportResult(null, message?.Contains("Unknown species") == true ? ImportProblem.UnknownSpecies : ImportProblem.NotACreature, message)
                : new ImportResult(FromCreature(creature, values, library, path));
        }

        /// <summary>
        /// Reads the content of an Export Gun file that was received from the game.
        /// </summary>
        public ImportResult ImportExportGunText(string json, CreatureCollection library)
        {
            try
            {
                var creature = ImportExportGun.LoadCreatureFromExportGunJson(json, out var message, out _);
                if (creature != null) return new ImportResult(FromCreature(creature, null, library));
                return new ImportResult(null, message?.Contains("Unknown species") == true ? ImportProblem.UnknownSpecies : ImportProblem.NotACreature, message);
            }
            catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or NullReferenceException or OverflowException)
            {
                // the content comes from the internet, parts of it can be missing
                return new ImportResult(null, ImportProblem.NotACreature, ex.Message);
            }
        }

        /// <summary>
        /// Creates a draft of a creature with known levels, e.g. of an Export Gun file, a copied creature or the stat tester.
        /// </summary>
        public static CreatureDraft FromCreature(Creature creature, double[] values, CreatureCollection library, string path = null)
        {
            library.CreatureById(creature.guid, creature.ArkId, out var existing);
            Creature ParentOf(Creature parent, Guid guid, string name, Sex sex) =>
                parent ?? library.creatures.FirstOrDefault(c => guid != Guid.Empty && c.guid == guid) ?? ParentLinker.FindArchetype(library, creature.speciesBlueprint, name, sex);

            return new CreatureDraft
            {
                Species = creature.Species,
                Origin = creature.isBred ? CreatureOrigin.Bred : creature.isDomesticated ? CreatureOrigin.Tamed : CreatureOrigin.Wild,
                Level = creature.Level,
                Values = values ?? creature.valuesCurrent,
                KnownLevels = Enumerable.Range(0, Stats.StatsCount).Select(s => new StatLevels
                {
                    Wild = creature.levelsWild[s],
                    Mutated = creature.levelsMutated?[s] ?? 0,
                    Dom = creature.levelsDom[s],
                    BreedingValue = creature.valuesBreeding[s],
                    State = creature.Species.UsesStat(s) ? StatState.Unique : StatState.Unused
                }).ToArray(),
                KnownTamingEffectiveness = creature.tamingEff,
                KnownImprinting = creature.imprintingBonus,
                Existing = IsExtracted(existing) ? existing : null,
                FilePath = path,
                Guid = existing?.guid ?? creature.guid,
                ArkId = creature.ArkId,
                Name = creature.name,
                Sex = creature.sex,
                Owner = creature.owner,
                Tribe = NotEmpty(creature.tribe, existing?.tribe),
                Server = NotEmpty(creature.server, existing?.server),
                Note = NotEmpty(creature.note, existing?.note),
                Status = creature.Status,
                Flags = creature.flags,
                Mother = ParentOf(creature.Mother, creature.motherGuid, creature.motherName, Sex.Female),
                Father = ParentOf(creature.Father, creature.fatherGuid, creature.fatherName, Sex.Male),
                UnknownMother = creature.motherGuid,
                UnknownFather = creature.fatherGuid,
                MotherName = creature.motherName,
                FatherName = creature.fatherName,
                MutationsMaternal = creature.mutationsMaternal,
                MutationsPaternal = creature.mutationsPaternal,
                Colors = creature.colors,
                OtherPossibleColors = creature.ColorIdsAlsoPossible,
                ImprinterName = creature.imprinterName,
                GrowingUntil = creature.growingUntil,
                CooldownUntil = creature.cooldownUntil,
                DomesticatedAt = creature.domesticatedAt,
                Traits = creature.Traits,
                Tags = existing?.tags ?? creature.tags ?? new()
            };
        }

        private static CreatureOrigin OriginOf(CreatureValues values)
        {
            // creatures tamed with the skill Bonded Taming have an imprinting like bred ones
            var rank = values.BondedTamingRank <= HighestBondedTamingRank ? values.BondedTamingRank : 0;
            var onlySkill = values.imprintingBonus > SmallestImprintingOfSkill
                            && values.imprintingBonus - Ark.ImprintingPerBondedTamingRank(rank) < ImprintingTolerance;
            return values.isBred && !onlySkill ? CreatureOrigin.Bred
                : values.isTamed || values.isBred ? CreatureOrigin.Tamed
                : CreatureOrigin.Wild;
        }

        /// <summary>
        /// ARK doesn't always export the parents and mutations. Information of the library is not replaced with nothing.
        /// </summary>
        private static void KeepKnownInformation(CreatureValues values, Creature existing)
        {
            values.server = NotEmpty(values.server, existing.server);
            values.tribe = NotEmpty(values.tribe, existing.tribe);
            values.note = NotEmpty(values.note, existing.note);
            if (values.Mother == null && values.motherArkId == 0 && existing.Mother != null) values.Mother = existing.Mother;
            if (values.Father == null && values.fatherArkId == 0 && existing.Father != null) values.Father = existing.Father;
            if (values.mutationCounterMother == 0) values.mutationCounterMother = existing.mutationsMaternal;
            if (values.mutationCounterFather == 0) values.mutationCounterFather = existing.mutationsPaternal;
            if (IsExtracted(existing)) values.ColorIdsAlsoPossible = existing.ColorIdsAlsoPossible;
        }

        private static Creature FindParent(CreatureCollection library, CreatureValues values, Guid guid, long arkId, string name, Sex sex)
        {
            if (library.CreatureById(IdOf(guid, arkId), arkId, out var parent)) return parent;
            return ParentLinker.FindArchetype(library, values.speciesBlueprint, name, sex);
        }

        private static Guid IdOf(Guid guid, long arkId) => guid != Guid.Empty ? guid : arkId != 0 ? Utils.ConvertArkIdToGuid(arkId) : Guid.Empty;

        /// <summary>
        /// A placeholder has the id of a creature, but no levels.
        /// </summary>
        private static bool IsExtracted(Creature creature) => creature?.levelsWild != null && !creature.flags.HasFlag(CreatureFlags.Placeholder);

        private static string NotEmpty(string value, string alternative) => string.IsNullOrEmpty(value) ? alternative : value;
    }
}
