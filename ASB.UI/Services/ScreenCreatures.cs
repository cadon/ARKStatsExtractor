using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.ocr;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.Infrastructure;

namespace ASB.UI.Services
{
    /// <summary>
    /// Creatures that are read from the inventory on the screen.
    /// </summary>
    public sealed class ScreenCreatures
    {
        /// <summary>
        /// The calculation of a creature needs some milliseconds.
        /// </summary>
        private const int MaxSpeciesToTry = 60;

        private readonly IGameScreen _screen;
        private readonly ScreenReader _reader;
        private readonly ScreenTemplates _templates;
        private readonly ExtractionDiagnosisService _diagnosis;
        private readonly AddFlow _flow;
        private readonly Preferences _preferences;

        public ScreenCreatures(IGameScreen screen, ScreenReader reader, ScreenTemplates templates, ExtractionDiagnosisService diagnosis, AddFlow flow, Preferences preferences)
        {
            _screen = screen;
            _reader = reader;
            _templates = templates;
            _diagnosis = diagnosis;
            _flow = flow;
            _preferences = preferences;
        }

        // the last picture, so its positions and characters can be corrected
        public ScreenImage Image { get; set; }
        public ScreenReading Reading { get; set; }

        public ScreenReading Read(ScreenImage image, OcrTemplate template) => _reader.Read(image, template, (byte)_preferences.Screen.WhiteThreshold, _preferences.Screen.Replacements);

        /// <returns>Null if the inventory of a creature is not open.</returns>
        public async Task<(ScreenImage image, OcrTemplate template)?> CaptureInventoryAsync()
        {
            var image = await _screen.CaptureAsync(_preferences.Screen.Process, false);
            return image != null && _templates.Find(image.Width, image.Height) is { } template
                                 && await Task.Run(() => _reader.ShowsInventory(image, template, (byte)_preferences.Screen.WhiteThreshold)) ? (image, template) : null;
        }

        /// <summary>
        /// Levels of the first possible species with a valid result.
        /// </summary>
        /// <returns>Null if there is none.</returns>
        public CreatureDraft Find(ScreenReading reading, Species preferred = null) => !reading.HasCreature ? null
            : ScreenReader.SpeciesOf(reading, preferred).Take(MaxSpeciesToTry).Select(s => _diagnosis.Prepare(ValuesOf(reading, s), null, false)).FirstOrDefault(d => d.Outcome.Success);

        /// <summary>
        /// Shows the levels or the values if something has to be completed.
        /// </summary>
        public void Use(ScreenReading reading, Species preferred)
        {
            var species = Find(reading, preferred)?.Species ?? ScreenReader.SpeciesOf(reading, preferred).FirstOrDefault();
            _flow.Use(ValuesOf(reading, species), Enumerable.Range(0, Stats.StatsCount).Where(s => reading.Values[s] == null).ToArray());
        }

        private CreatureValues ValuesOf(ScreenReading reading, Species species) => reading.ToValues(species, _preferences.Screen.IgnoreImprinting);
    }
}
