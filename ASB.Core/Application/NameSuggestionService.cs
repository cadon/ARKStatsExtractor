using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.NamePatterns;
using ARKBreedingStats.species;

namespace ASB.Application
{
    /// <summary>
    /// Creates names with the name patterns of the original application.
    /// </summary>
    public sealed class NameSuggestionService
    {
        private readonly LibraryService _library;
        private readonly Preferences _preferences;
        private readonly Lazy<Dictionary<string, string>> _replacements = new(LoadReplacements);

        public NameSuggestionService(LibraryService library, Preferences preferences)
        {
            _library = library;
            _preferences = preferences;
        }

        /// <summary>
        /// The file is created by the user and doesn't exist usually.
        /// </summary>
        private static Dictionary<string, string> LoadReplacements()
        {
            var path = FileService.GetJsonPath(FileService.CustomReplacingsNamePattern);
            return File.Exists(path) && FileService.LoadJsonFile(path, out Dictionary<string, string> replacements, out _) ? replacements : null;
        }

        /// <summary>
        /// The replacements of the user have priority over the ones of the file.
        /// </summary>
        private Dictionary<string, string> Replacements()
        {
            if (string.IsNullOrWhiteSpace(_preferences.NameReplacements)) return _replacements.Value;
            var all = new Dictionary<string, string>(_replacements.Value ?? new Dictionary<string, string>());
            foreach (var parts in _preferences.NameReplacements.Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0))
                all[parts[0].Trim()] = parts[1].Trim();
            return all;
        }

        public string Pattern(int index) => _preferences.NamePatterns.ElementAtOrDefault(index);

        /// <returns>Null if there is no pattern or it doesn't give a name.</returns>
        public string Suggest(CreatureDraft draft, int patternIndex) => Suggest(draft.ToCreature(_library.Current.getWildLevelStep()), draft.Existing, Pattern(patternIndex));

        public string Suggest(Creature creature, Creature existing, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return null;
            creature.RecalculateCreatureValues(_library.Current.getWildLevelStep());
            var ofSpecies = _library.Creatures.Where(c => c.Species == creature.Species).ToArray();
            var name = NamePattern.GenerateCreatureName(creature, existing, ofSpecies, _library.Current.TopLevels.GetValueOrDefault(creature.Species), Replacements(),
                pattern: pattern, showTooLongWarning: false, displayError: false, libraryCreatureCount: _library.Creatures.Count);
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }
    }
}
