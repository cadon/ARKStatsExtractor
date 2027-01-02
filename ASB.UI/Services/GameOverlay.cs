using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.ocr;
using ARKBreedingStats.species;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Displays timers, levels and information above the game while the user plays.
    /// </summary>
    public sealed class GameOverlay : IDisposable
    {
        private const int MaxLines = 12;
        private static readonly TimeSpan ExpiredVisible = TimeSpan.FromSeconds(20);

        private readonly IGameScreen _screen;
        private readonly LibraryService _library;
        private readonly TrackingService _tracking;
        private readonly TamingService _taming;
        private readonly NameSuggestionService _names;
        private readonly ScreenCreatures _creatures;
        private readonly PreferencesStore _preferences;
        private readonly Toaster _toaster;
        private readonly AppState _state;
        private readonly Texts _texts;
        private readonly Display _display;

        private CancellationTokenSource _stop;
        private string _info;
        private OverlayTone _infoTone;
        private DateTime _infoUntil;
        private IReadOnlyList<OverlayLevel> _levels = Array.Empty<OverlayLevel>();
        private bool _inInventory;

        public GameOverlay(IGameScreen screen, LibraryService library, TrackingService tracking, TamingService taming, NameSuggestionService names, ScreenCreatures creatures, PreferencesStore preferences, Toaster toaster, AppState state, Texts texts, Display display)
        {
            _screen = screen;
            _library = library;
            _tracking = tracking;
            _taming = taming;
            _names = names;
            _creatures = creatures;
            _preferences = preferences;
            _toaster = toaster;
            _state = state;
            _texts = texts;
            _display = display;
        }

        public bool IsOn => _stop != null;
        public bool IsListening { get; private set; }

        /// <returns>False if the game is not running.</returns>
        public bool Start()
        {
            if (IsOn) return true;
            if (!Show()) return false;
            _stop = new CancellationTokenSource();
            _ = RunAsync(_stop.Token);
            if (_preferences.Current.Overlay.Voice) Listen(true);
            return true;
        }

        public void Stop()
        {
            if (!IsOn) return;
            Listen(false);
            _stop.Cancel();
            _stop.Dispose();
            _stop = null;
            _levels = Array.Empty<OverlayLevel>();
            _inInventory = false;
            _info = null;
            _screen.HideOverlay();
        }

        /// <returns>False if it's not possible.</returns>
        public bool Listen(bool listen)
        {
            if (!listen)
            {
                if (IsListening) _screen.StopListening();
                IsListening = false;
                return true;
            }
            if (IsListening) return true;
            var species = ARKBreedingStats.values.Values.V.Species.Where(s => s.IsDomesticable).Select(s => s.name).Distinct().ToArray();
            return IsListening = _screen.StartListening(species, _library.Current.maxWildLevel, _library.Current.getWildLevelStep() ?? 1, TellTaming);
        }

        /// <summary>
        /// Displays a text for some seconds.
        /// </summary>
        public void Inform(string text, OverlayTone tone = OverlayTone.Normal)
        {
            if (!IsOn) return;
            (_info, _infoTone, _infoUntil) = (text, tone, DateTime.Now.AddSeconds(_preferences.Current.Overlay.InfoSeconds));
            Show();
        }

        /// <summary>
        /// Informs about an imported creature.
        /// </summary>
        public void InformImported(CreatureDraft draft, bool added)
        {
            if (!IsOn) return;
            var text = _texts["{0} ({1}, nível {2})", draft.Name, draft.Species.DescriptiveName, draft.Level] + "\n" + (added ? _texts["Salva na biblioteca"] : _texts["Escolha os níveis no aplicativo"]);
            if (added && _preferences.Current.Overlay.Parents && (draft.Mother != null || draft.Father != null))
                text += "\n" + _texts["Mãe: {0}", draft.Mother?.name ?? "–"] + "\n" + _texts["Pai: {0}", draft.Father?.name ?? "–"];
            if (added && _names.Suggest(draft.ToCreature(_library.Current.getWildLevelStep()), draft.Existing, _preferences.Current.Overlay.ImportPattern) is { } custom) text += "\n\n" + custom;
            Inform(text, added ? OverlayTone.Good : OverlayTone.Warning);
        }

        private void TellTaming(string name, int level)
        {
            if (!ARKBreedingStats.values.Values.V.TryGetSpeciesByName(name, out var species)) return;
            var foods = _taming.Compare(species, level, false);
            var best = foods.Where(f => f.Enough).Take(3).Select(f => _texts["{0} × {1}: {2}, eficácia de {3}", f.Amount, f.Food, _display.Duration(f.Duration), _display.Percent(f.Effectiveness)]).ToArray();
            Inform(_texts["{0}, nível {1}", species.DescriptiveName, level] + "\n" + (best.Length == 0 ? _texts["Sem dados para domar"] : string.Join("\n", best)));
        }

        private async Task RunAsync(CancellationToken stop)
        {
            var second = 0;
            try
            {
                while (true)
                {
                    await Task.Delay(1000, stop);
                    if (_info != null && DateTime.Now > _infoUntil) _info = null;
                    // reading the screen needs some time, so it's only done every other second
                    if (_preferences.Current.Overlay.ReadInventory && ++second % 2 == 0) await ReadInventoryAsync();
                    if (stop.IsCancellationRequested) return;
                    if (Show()) continue;
                    Stop();
                    _toaster.Show(_texts["Sobreposição desligada"], _texts["O jogo foi fechado."]);
                    _state.Refresh();
                    return;
                }
            }
            catch (OperationCanceledException) { /* turned off */ }
        }

        private async Task ReadInventoryAsync()
        {
            var visible = _screen.IsActive(_preferences.Current.Screen.Process) ? await _creatures.CaptureInventoryAsync() : null;
            if (visible == null)
            {
                _levels = Array.Empty<OverlayLevel>();
                _inInventory = false;
                return;
            }
            // as long as the inventory is open it's the same creature
            if (_inInventory) return;
            _inInventory = true;
            var (image, template) = visible.Value;
            var draft = _creatures.Find(await Task.Run(() => _creatures.Read(image, template)));
            if (draft == null) return;
            _levels = LevelsOf(draft, template);
            Inform(_texts["{0}, nível {1}", draft.Species.DescriptiveName, draft.Level]);
        }

        private IReadOnlyList<OverlayLevel> LevelsOf(CreatureDraft draft, OcrTemplate template)
        {
            var records = _library.Current.TopLevels.GetValueOrDefault(draft.Species)?.WildLevelsHighest;
            var row = 0;
            var levels = new List<OverlayLevel>();
            foreach (var stat in ScreenReader.RowsOf(draft.Species))
            {
                var at = template.UsedLabelRectangles[row++];
                if (stat == Stats.Torpidity) continue;
                var level = draft.Levels[stat];
                var text = (level.Wild < 0 ? "?" : level.Wild.ToString()) + (level.Mutated > 0 ? " m" + level.Mutated : null) + (level.Dom > 0 ? " +" + level.Dom : null);
                levels.Add(new OverlayLevel(at, text, level.Wild > 0 && records != null && level.Wild >= records[stat] ? OverlayTone.Good : OverlayTone.Normal));
            }
            var total = draft.Levels[Stats.Torpidity].Wild + 1;
            levels.Add(new OverlayLevel(template.UsedLabelRectangles[(int)OcrTemplate.OcrLabels.Level], draft.Level > total ? $"w{total} +d{draft.Level - total}" : "w" + total, OverlayTone.Normal));
            return levels;
        }

        private bool Show()
        {
            var preferences = _preferences.Current;
            return _library.Current != null && _screen.ShowOverlay(new OverlayContent(Sections().Where(s => s.Lines.Count > 0).ToArray(), _levels, _info, _infoTone, preferences.Overlay), preferences.Screen.Process);
        }

        private IEnumerable<OverlaySection> Sections()
        {
            var overlay = _preferences.Current.Overlay;
            if (overlay.Timers)
                yield return new OverlaySection(_texts["Timers"], Lines(_tracking.Timers.Where(t => t.timerIsRunning).Select(t => (TrackingService.Remaining(t), t.name)), _texts["Terminou"]));
            if (overlay.Incubations)
                yield return new OverlaySection(_texts["Incubação"], Lines(_tracking.Incubations.Where(i => i.timerIsRunning).Select(i => (TrackingService.Remaining(i), (i.Mother?.Species ?? i.Father?.Species)?.DescriptiveName)), _texts["Pronto"]));
            if (overlay.Growing)
                yield return new OverlaySection(_texts["Crescimento"], Lines(_tracking.Growing.Where(c => !c.growingPaused && c.growingUntil != null).Select(c => (c.growingUntil.Value - DateTime.Now, $"{c.name} ({c.Species.DescriptiveName})")), _texts["Adulta"]));
            if (!string.IsNullOrEmpty(overlay.NoteTitle) && _library.Current.noteList?.FirstOrDefault(n => n.Title == overlay.NoteTitle)?.Text is { Length: > 0 } note)
                yield return new OverlaySection(overlay.NoteTitle, note.Split('\n').Take(MaxLines * 2).ToArray());
        }

        private string[] Lines(IEnumerable<(TimeSpan remaining, string name)> timers, string ended) => timers
            .Where(t => _preferences.Current.Overlay.KeepExpired || t.remaining > -ExpiredVisible)
            .Take(MaxLines).Select(t => $"{(t.remaining <= TimeSpan.Zero ? ended : _display.Duration(t.remaining))}: {t.name}").ToArray();

        public void Dispose() => Stop();
    }
}
