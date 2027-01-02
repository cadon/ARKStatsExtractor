using System;
using System.Collections.Generic;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ASB.Infrastructure;

namespace ASB.Application
{
    /// <summary>
    /// A change that makes the values of a creature possible.
    /// </summary>
    public enum ExtractionFix { None, OfficialMultipliers, SinglePlayer, OriginWild, OriginTamed, OriginBred, UnknownEffectiveness }

    /// <summary>
    /// If no levels are found, typical mistakes are tried, so the user gets a cause instead of a list of possibilities.
    /// </summary>
    public sealed class ExtractionDiagnosisService
    {
        private readonly CreatureImportService _import;
        private readonly LibraryService _library;

        public ExtractionDiagnosisService(CreatureImportService import, LibraryService library)
        {
            _import = import;
            _library = library;
        }

        /// <summary>
        /// Oxygen and food are rarely leveled, so the first try assumes the player never did. If this is not possible, it is repeated without the assumption.
        /// </summary>
        public CreatureDraft Prepare(CreatureValues values, string path, bool exactValues, bool[] lockedDomLevels = null)
        {
            var draft = _import.Prepare(values, _library.Current, path, exactValues, lockedDomLevels);
            if (draft.Outcome.Success || lockedDomLevels != null) return draft;
            var withoutAssumption = _import.Prepare(values, _library.Current, path, exactValues, new bool[Stats.StatsCount]);
            return withoutAssumption.Outcome.Success ? withoutAssumption : draft;
        }

        /// <summary>
        /// Finds the first change with a valid result.
        /// </summary>
        public ExtractionFix FindFix(CreatureValues values, bool exactValues) =>
            PossibleFixes(values).FirstOrDefault(fix => Apply(fix, values, null, exactValues).Outcome.Success);

        /// <summary>
        /// Calculates the levels with this change. The settings of the server are not changed.
        /// </summary>
        public CreatureDraft Apply(ExtractionFix fix, CreatureValues values, string path, bool exactValues)
        {
            switch (fix)
            {
                case ExtractionFix.OfficialMultipliers:
                    return _library.WithOtherServer(GameData.OfficialMultipliers, () => Prepare(values, path, exactValues));
                case ExtractionFix.SinglePlayer:
                    var server = _library.Current.serverMultipliers.Copy(true);
                    server.SinglePlayerSettings = !server.SinglePlayerSettings;
                    return _library.WithOtherServer(server, () => Prepare(values, path, exactValues));
                case ExtractionFix.OriginWild: return WithOrigin(false, false);
                case ExtractionFix.OriginTamed: return WithOrigin(true, false);
                case ExtractionFix.OriginBred: return WithOrigin(true, true);
                case ExtractionFix.UnknownEffectiveness:
                    var (min, max) = (values.tamingEffMin, values.tamingEffMax);
                    (values.tamingEffMin, values.tamingEffMax) = (0, 1);
                    try { return Prepare(values, path, exactValues); }
                    finally { (values.tamingEffMin, values.tamingEffMax) = (min, max); }
                default: return Prepare(values, path, exactValues);
            }

            CreatureDraft WithOrigin(bool tamed, bool bred)
            {
                var before = (values.isTamed, values.isBred);
                (values.isTamed, values.isBred) = (tamed, bred);
                try { return Prepare(values, path, exactValues); }
                finally { (values.isTamed, values.isBred) = before; }
            }
        }

        private IEnumerable<ExtractionFix> PossibleFixes(CreatureValues values)
        {
            // the origin of an export file is known
            var isFile = values.ARKID != 0;
            if (!isFile && !values.isBred && values.isTamed && (values.tamingEffMin > 0 || values.tamingEffMax < 1)) yield return ExtractionFix.UnknownEffectiveness;
            if (!isFile && !values.isBred) yield return values.isTamed ? ExtractionFix.OriginWild : ExtractionFix.OriginTamed;
            if (!isFile && values.isBred) yield return ExtractionFix.OriginTamed;
            if (!isFile && values.isTamed && !values.isBred) yield return ExtractionFix.OriginBred;
            yield return ExtractionFix.OfficialMultipliers;
            yield return ExtractionFix.SinglePlayer;
        }
    }
}
