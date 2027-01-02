using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.importExported;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.values;
using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    public sealed record FieldError(string Id, string Message);

    /// <summary>
    /// Texts the user entered, they are only converted when the form is submitted.
    /// </summary>
    public sealed class DataForm
    {
        public string Species { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public CreatureOrigin Origin { get; set; } = CreatureOrigin.Tamed;
        public string Effectiveness { get; set; } = string.Empty;
        public string Imprinting { get; set; } = string.Empty;
        public string[] Values { get; } = Enumerable.Repeat(string.Empty, Stats.StatsCount).ToArray();
        public bool Mutagen { get; set; }
        public int BondedTamingRank { get; set; }

        /// <summary>
        /// Stats the player never leveled. This reduces the number of possible results.
        /// </summary>
        public bool[] NeverLeveled { get; set; } = ExtractionRequest.DefaultDomLevelsLocked();
        public bool NeverLeveledChanged { get; set; }

        public bool IsEmpty => Species.Length == 0 && Level.Length == 0 && Effectiveness.Length == 0 && Imprinting.Length == 0 && Values.All(string.IsNullOrEmpty);
    }

    /// <summary>
    /// The creature the user is adding, from the file or the entered values to saving it.
    /// </summary>
    public sealed class AddFlow
    {
        private readonly LibraryService _library;
        private readonly CreatureImportService _import;
        private readonly CombinationService _combinations;
        private readonly ExtractionDiagnosisService _diagnosis;
        private readonly ImportDefaults _defaults;
        private readonly Texts _texts;
        private readonly Display _display;

        /// <summary>
        /// Content of the file or the entered values.
        /// </summary>
        private CreatureValues _values;
        private const double EffectivenessTolerance = .001;

        private bool _exactValues;
        private int _serverVersion;
        private DataForm _originalForm;

        public AddFlow(LibraryService library, CreatureImportService import, CombinationService combinations, ExtractionDiagnosisService diagnosis, ImportDefaults defaults, Texts texts, Display display)
        {
            _library = library;
            _import = import;
            _combinations = combinations;
            _diagnosis = diagnosis;
            _defaults = defaults;
            _texts = texts;
            _display = display;
        }

        public DataForm Form { get; private set; } = new();
        public CreatureDraft Draft { get; private set; }
        public string FilePath { get; private set; }

        /// <summary>
        /// Change that would make a failed result valid.
        /// </summary>
        public ExtractionFix SuggestedFix { get; private set; }

        /// <summary>
        /// Change the user accepted.
        /// </summary>
        public ExtractionFix AppliedFix { get; private set; }

        /// <summary>
        /// The user was asked which of several results is correct and answered.
        /// </summary>
        public bool ChoiceConfirmed { get; private set; }

        public bool InProgress => Draft != null || FilePath != null || !Form.IsEmpty;
        public bool HasResult => Draft != null;
        public bool IsReadable => Draft != null && (Draft.Outcome?.Success ?? true);
        public bool NeedsChoice => IsReadable && Draft.Outcome is { HasUniqueResults: false } && !ChoiceConfirmed;

        /// <summary>
        /// Files of Export Gun contain the levels, so there are no values to correct.
        /// </summary>
        public bool CanCorrectValues => Draft?.Outcome != null || Draft == null;

        public string Path => !HasResult ? "/adicionar/dados" : "/adicionar/resultado";

        public string Title => !string.IsNullOrWhiteSpace(Draft?.Name) ? Draft.Name : Draft?.Species.DescriptiveName ?? (Form.Species.Length > 0 ? Form.Species : null);

        public void Discard()
        {
            Form = new DataForm();
            Draft = null;
            FilePath = null;
            _values = null;
            _originalForm = null;
            SuggestedFix = AppliedFix = ExtractionFix.None;
            ChoiceConfirmed = false;
        }

        /// <returns>The problem if the file cannot be used.</returns>
        public ImportResult Open(string path)
        {
            Discard();
            var result = _import.Import(path, _library.Current);
            if (result.Draft == null) return result;

            FilePath = path;
            if (result.Values == null)
            {
                Accept(result.Draft, ExtractionFix.None);
                return result;
            }

            _values = result.Values;
            _exactValues = true;
            Form = FormOf(_values);
            _originalForm = FormOf(_values);
            Calculate(null);
            return result;
        }

        /// <summary>
        /// Shows a creature with known levels like an imported one, e.g. a pasted creature.
        /// </summary>
        public void Use(Creature creature) => Use(CreatureImportService.FromCreature(creature, null, _library.Current));

        public void Use(CreatureDraft draft)
        {
            Discard();
            Accept(draft, ExtractionFix.None);
        }

        /// <summary>
        /// Calculates the levels of a creature of the library again, e.g. after the settings of the server were corrected.
        /// </summary>
        public void Recalculate(Creature creature) => Use(new CreatureValues
        {
            Species = creature.Species, guid = creature.guid, ARKID = creature.ArkIdImported ? creature.ArkId : 0, name = creature.name, sex = creature.sex, level = creature.Level,
            statValues = creature.valuesCurrent.ToArray(), isTamed = creature.isDomesticated, isBred = creature.isBred, imprintingBonus = creature.imprintingBonus,
            tamingEffMin = Math.Max(0, creature.tamingEff - EffectivenessTolerance), tamingEffMax = creature.tamingEff < 0 ? 1 : Math.Min(1, creature.tamingEff + EffectivenessTolerance),
            owner = creature.owner, tribe = creature.tribe, server = creature.server, note = creature.note, flags = creature.flags,
            Mother = creature.Mother, Father = creature.Father, motherGuid = creature.motherGuid, fatherGuid = creature.fatherGuid,
            mutationCounter = creature.Mutations, mutationCounterMother = creature.mutationsMaternal, mutationCounterFather = creature.mutationsPaternal,
            colorIDs = creature.colors, growingUntil = creature.growingUntil, cooldownUntil = creature.cooldownUntil, domesticatedAt = creature.domesticatedAt
        }, Array.Empty<int>());

        /// <summary>
        /// Uses values that were read from the screen. If some are missing, the user has to complete them.
        /// </summary>
        public void Use(CreatureValues values, IReadOnlyCollection<int> missingStats)
        {
            Discard();
            _values = values;
            if (values.Species != null)
            {
                Form = FormOf(values);
                foreach (var s in missingStats) Form.Values[s] = string.Empty;
                if (missingStats.All(s => !values.Species.UsesStat(s))) Calculate(null);
                return;
            }
            Form = new DataForm { Level = values.level.ToString(_texts.Culture), Origin = values.isBred ? CreatureOrigin.Bred : CreatureOrigin.Tamed, Imprinting = values.imprintingBonus > 0 ? _display.Number(values.imprintingBonus * 100) : string.Empty };
            for (var s = 0; s < Stats.StatsCount; s++)
                if (!missingStats.Contains(s)) Form.Values[s] = _display.Number(values.statValues[s] * (Stats.IsPercentage(s) ? 100 : 1));
        }

        /// <summary>
        /// Reads the form and calculates the levels.
        /// </summary>
        /// <returns>Errors of the fields, empty if there is a result.</returns>
        public IReadOnlyList<FieldError> Submit()
        {
            var errors = new List<FieldError>();
            var species = FindSpecies(Form.Species);
            if (species == null)
                errors.Add(new FieldError("species", string.IsNullOrWhiteSpace(Form.Species) ? _texts["Informe a espécie"] : _texts["Escolha uma espécie da lista"]));
            if (!_display.TryParse(Form.Level, out var level) || level < 1 || level % 1 != 0 || level > 10000)
                errors.Add(new FieldError("level", _texts["Informe o nível com um número inteiro"]));

            var effectiveness = ReadPercentage(Form.Origin == CreatureOrigin.Tamed, "te", Form.Effectiveness, _texts["A eficácia deve ser um número de 0 a 100"], 100);
            var imprinting = ReadPercentage(Form.Origin == CreatureOrigin.Bred, "imprint", Form.Imprinting,
                _texts["O imprinting deve ser um número de 0 a {0}", _library.Current.allowMoreThanHundredImprinting ? 1000 : 100], _library.Current.allowMoreThanHundredImprinting ? 1000 : 100);

            var values = new double[Stats.StatsCount];
            foreach (var s in Display.StatOrder.Where(s => species == null ? Display.MainStats.Contains(s) || s == Stats.Torpidity : species.UsesStat(s)))
            {
                if (_display.TryParse(Form.Values[s], out var value) && value >= 0)
                    // the text of an unchanged field is less precise than the file
                    values[s] = Unchanged(f => f.Values[s]) ? _values.statValues[s] : Stats.IsPercentage(s) ? value / 100 : value;
                else
                    errors.Add(new FieldError("s-" + s, _texts["Informe um número em {0}", _display.Stat(s, species)]));
            }
            if (errors.Count > 0) return errors;

            var valuesUnchanged = _originalForm != null && Form.Species == _originalForm.Species && Form.Values.SequenceEqual(_originalForm.Values);
            _exactValues = _exactValues && valuesUnchanged;
            _values = Copy(_values, species);
            _values.level = (int)level;
            _values.statValues = values;
            _values.isTamed = Form.Origin != CreatureOrigin.Wild;
            _values.isBred = Form.Origin == CreatureOrigin.Bred;
            _values.BondedTamingRank = (byte)Form.BondedTamingRank;
            _values.flags = Form.Mutagen ? _values.flags | CreatureFlags.MutagenApplied : _values.flags & ~CreatureFlags.MutagenApplied;
            if (!Unchanged(f => f.Imprinting)) _values.imprintingBonus = (imprinting ?? 0) / 100;
            (_values.tamingEffMin, _values.tamingEffMax) = effectiveness is { } te ? RangeOf(te / 100, Form.Effectiveness) : (0, 1);
            Calculate(Form.NeverLeveledChanged ? Form.NeverLeveled : null);
            return errors;

            double? ReadPercentage(bool applies, string id, string text, string message, double max)
            {
                if (!applies || string.IsNullOrWhiteSpace(text)) return null;
                if (_display.TryParse(text, out var value) && value >= 0 && value <= max) return value;
                errors.Add(new FieldError(id, message));
                return null;
            }

            bool Unchanged(Func<DataForm, string> field) => _originalForm != null && field(Form) == field(_originalForm);
        }

        /// <summary>
        /// Calculates a failed result again if the settings of the server were changed since then.
        /// </summary>
        public void RetryAfterServerChange()
        {
            if (Draft == null || IsReadable || _values == null || _serverVersion == _library.ServerVersion) return;
            Calculate(Form.NeverLeveledChanged ? Form.NeverLeveled : null);
        }

        public void ApplyFix()
        {
            var fix = SuggestedFix;
            Accept(_diagnosis.Apply(fix, _values, FilePath, _exactValues), fix);
        }

        /// <summary>
        /// Uses another result of a stat.
        /// </summary>
        public void Choose(int stat, int index)
        {
            _import.Choose(Draft, stat, index, _library.Current);
        }

        public void ConfirmChoice() => ChoiceConfirmed = true;

        /// <returns>The creature in the library.</returns>
        public Creature Save()
        {
            var creature = _library.Add(Draft);
            Discard();
            return creature;
        }

        /// <summary>
        /// Shows a creature again after its saving was undone.
        /// </summary>
        public void Return(CreatureDraft draft)
        {
            Discard();
            Draft = draft;
            FilePath = draft.FilePath;
            ChoiceConfirmed = true;
        }

        public Species FindSpecies(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name)) return null;
            bool Is(string other) => string.Equals(other, name, StringComparison.CurrentCultureIgnoreCase);
            // species of Ascended replace the ones of Evolved with the same name
            var species = Values.V.Species.OrderByDescending(s => s.Mod?.Id == Ark.Asa).ToArray();
            return species.FirstOrDefault(s => Is(Display.Species(s)))
                   ?? species.FirstOrDefault(s => Is(s.DescriptiveNameAndMod))
                   ?? species.FirstOrDefault(s => Is(s.DescriptiveName))
                   ?? species.FirstOrDefault(s => Is(s.name));
        }

        private void Calculate(bool[] neverLeveled)
        {
            _serverVersion = _library.ServerVersion;
            var draft = _diagnosis.Prepare(_values, FilePath, _exactValues, neverLeveled);
            Accept(draft, ExtractionFix.None);
            SuggestedFix = draft.Outcome.Success ? ExtractionFix.None : _diagnosis.FindFix(_values, _exactValues);
        }

        private void Accept(CreatureDraft draft, ExtractionFix fix)
        {
            var before = Draft;
            _combinations.ChooseIfOnlyOne(draft, _library.Current);
            Draft = draft;
            AppliedFix = fix;
            SuggestedFix = ExtractionFix.None;
            ChoiceConfirmed = false;
            if (before != null)
            {
                // keep what the user already entered in the last step
                (draft.Name, draft.Sex, draft.Owner, draft.Tribe, draft.Server, draft.Note) = (before.Name, before.Sex, before.Owner, before.Tribe, before.Server, before.Note);
                (draft.Status, draft.Mother, draft.Father, draft.Tags) = (before.Status, before.Species == draft.Species ? before.Mother : null, before.Species == draft.Species ? before.Father : null, before.Tags);
                return;
            }
            _defaults.Complete(draft);
        }

        private DataForm FormOf(CreatureValues values)
        {
            var form = new DataForm
            {
                Species = Display.Species(values.Species),
                Level = values.level.ToString(_texts.Culture),
                Origin = values.isBred ? CreatureOrigin.Bred : values.isTamed ? CreatureOrigin.Tamed : CreatureOrigin.Wild,
                Imprinting = values.imprintingBonus > 0 ? _display.Number(values.imprintingBonus * 100) : string.Empty,
                Mutagen = values.flags.HasFlag(CreatureFlags.MutagenApplied)
            };
            for (var s = 0; s < Stats.StatsCount; s++)
                if (values.Species.UsesStat(s)) form.Values[s] = _display.Number(values.statValues[s] * (Stats.IsPercentage(s) ? 100 : 1));
            return form;
        }

        /// <summary>
        /// The game displays rounded values, e.g. 98.7 means 98.65 to 98.75.
        /// </summary>
        private static (double min, double max) RangeOf(double effectiveness, string text)
        {
            var hasDecimals = text.IndexOfAny(new[] { '.', ',' }) >= 0;
            var tolerance = hasDecimals ? 0.0005 : 0.005;
            return (Math.Max(0, effectiveness - tolerance), Math.Min(1, effectiveness + tolerance));
        }

        private static CreatureValues Copy(CreatureValues source, Species species)
        {
            var copy = new CreatureValues { Species = species };
            if (source == null) return copy;
            copy.guid = source.guid;
            copy.ARKID = source.ARKID;
            copy.name = source.name;
            copy.sex = source.sex;
            copy.owner = source.owner;
            copy.imprinterName = source.imprinterName;
            copy.tribe = source.tribe;
            copy.server = source.server;
            copy.note = source.note;
            copy.imprintingBonus = source.imprintingBonus;
            (copy.motherArkId, copy.motherGuid, copy.motherName) = (source.motherArkId, source.motherGuid, source.motherName);
            (copy.fatherArkId, copy.fatherGuid, copy.fatherName) = (source.fatherArkId, source.fatherGuid, source.fatherName);
            (copy.growingUntil, copy.cooldownUntil, copy.domesticatedAt) = (source.growingUntil, source.cooldownUntil, source.domesticatedAt);
            (copy.mutationCounter, copy.mutationCounterMother, copy.mutationCounterFather) = (source.mutationCounter, source.mutationCounterMother, source.mutationCounterFather);
            (copy.flags, copy.colorIDs, copy.ColorIdsAlsoPossible, copy.Traits) = (source.flags, source.colorIDs, source.ColorIdsAlsoPossible, source.Traits);
            return copy;
        }
    }
}
