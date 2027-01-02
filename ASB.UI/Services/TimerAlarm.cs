using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Informs the user when a timer, an incubation or the growth of a creature ends.
    /// </summary>
    public sealed class TimerAlarm : IDisposable
    {
        private const int MaxSoundSize = 10 * 1024 * 1024;
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

        private readonly LibraryService _library;
        private readonly TrackingService _tracking;
        private readonly Preferences _preferences;
        private readonly IDesktop _desktop;
        private readonly Toaster _toaster;
        private readonly Browser _browser;
        private readonly Texts _texts;
        private readonly CancellationTokenSource _stop = new();
        private DateTime _checked;

        public TimerAlarm(LibraryService library, TrackingService tracking, Preferences preferences, IDesktop desktop, Toaster toaster, Browser browser, Texts texts)
        {
            _library = library;
            _tracking = tracking;
            _preferences = preferences;
            _desktop = desktop;
            _toaster = toaster;
            _browser = browser;
            _texts = texts;
        }

        public void Start()
        {
            _checked = DateTime.Now;
            _ = RunAsync();
        }

        private async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(Interval, _stop.Token);
                    var now = DateTime.Now;
                    // timers that ended while the application was closed are only displayed in the list
                    var ended = Ended(_checked, now).ToArray();
                    var before = TimeSpan.FromMinutes(_preferences.AlarmMinutesBefore);
                    var soon = before > TimeSpan.Zero ? Ended(_checked + before, now + before, true) : [];
                    ended = ended.Concat(soon).ToArray();
                    _checked = now;
                    if (ended.Length > 0) await InformAsync(ended);
                }
            }
            catch (OperationCanceledException) { /* the application is closing */ }
        }

        /// <param name="isSoon">The time is in the future.</param>
        private IEnumerable<(AlarmKind kind, string text)> Ended(DateTime from, DateTime until, bool isSoon = false)
        {
            foreach (var t in _tracking.Timers.Where(t => t.timerIsRunning && t.time > from && t.time <= until))
                yield return (AlarmKind.Timer, isSoon ? _texts["{0} termina em {1} min", t.name, _preferences.AlarmMinutesBefore] : _texts["Timer encerrado: {0}", t.name]);
            foreach (var i in _tracking.Incubations.Where(i => i.timerIsRunning && i.incubationEnd > from && i.incubationEnd <= until))
                yield return (AlarmKind.Birth, isSoon ? _texts["O filhote de {0} e {1} pode nascer em {2} min", i.Mother?.name, i.Father?.name, _preferences.AlarmMinutesBefore] : _texts["O filhote de {0} e {1} pode nascer", i.Mother?.name, i.Father?.name]);
            foreach (var c in _library.Creatures.Where(c => !c.growingPaused && c.growingUntil > from && c.growingUntil <= until))
                yield return (AlarmKind.Adult, isSoon ? _texts["{0} será adulta em {1} min", c.name, _preferences.AlarmMinutesBefore] : _texts["{0} agora é adulta", c.name]);
        }

        private async Task InformAsync((AlarmKind kind, string text)[] alarms)
        {
            _toaster.ShowAction(alarms.Length == 1 ? alarms[0].text : _texts["{0} e mais {1}", alarms[0].text, alarms.Length - 1], _texts["Dispensar"], () => Task.CompletedTask);
            _desktop.RequestAttention();
            if (_preferences.TimerSound) await PlayAsync(alarms[0].kind);
        }

        /// <summary>
        /// Plays the file the user chose, or the sound of the application if there is none.
        /// </summary>
        /// <returns>False if the file cannot be played.</returns>
        public async Task<bool> PlayAsync(AlarmKind kind)
        {
            if (_preferences.AlarmSounds.TryGetValue(kind, out var path))
            {
                try
                {
                    if (new FileInfo(path) is { Exists: true, Length: <= MaxSoundSize } && await _browser.PlayAsync(await File.ReadAllBytesAsync(path))) return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the sound of the application is used */ }
                await _browser.BeepAsync();
                return false;
            }
            await _browser.BeepAsync();
            return true;
        }

        public void Dispose()
        {
            _stop.Cancel();
            _stop.Dispose();
        }
    }
}
