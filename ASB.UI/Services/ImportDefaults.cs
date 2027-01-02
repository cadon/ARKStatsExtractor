using System;
using ASB.Application;

namespace ASB.UI.Services
{
    /// <summary>
    /// Completes an imported creature with the information the user set for all imports.
    /// </summary>
    public sealed class ImportDefaults
    {
        private readonly Preferences _preferences;
        private readonly NameSuggestionService _names;

        public ImportDefaults(Preferences preferences, NameSuggestionService names)
        {
            _preferences = preferences;
            _names = names;
        }

        public void Complete(CreatureDraft draft)
        {
            draft.Owner = OrDefault(draft.Owner, _preferences.DefaultOwner);
            draft.Tribe = OrDefault(draft.Tribe, _preferences.DefaultTribe);
            draft.Server = OrDefault(draft.Server, _preferences.DefaultServer);
            // the name in the library can be different from the one in the game
            if (draft.Existing is { name.Length: > 0 } existing && string.IsNullOrWhiteSpace(draft.Name)) draft.Name = existing.name;
            if (!string.IsNullOrWhiteSpace(draft.Name) && (!_preferences.ApplyNamePatternOnImport || draft.Existing != null)) return;
            var hasLevels = draft.Outcome?.Success ?? true;
            draft.Name = OrDefault(hasLevels ? _names.Suggest(draft, 0) : null, OrDefault(draft.Name, $"{draft.Species.DescriptiveName} {draft.Level}"));
        }

        private static string OrDefault(string value, string alternative) => string.IsNullOrWhiteSpace(value) ? alternative : value;
    }
}
