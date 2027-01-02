using System;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Recognition;
using System.Windows.Threading;

namespace ASB.Desktop
{
    /// <summary>
    /// Understands "species level number", e.g. "Rex level 120". The recognition is done by Windows on this computer.
    /// </summary>
    internal sealed class VoiceCommands : IDisposable
    {
        private const string LevelWord = "level";

        private SpeechRecognitionEngine _engine;
        private Action<string, int> _heard;

        /// <returns>False if there is no microphone or no recognition is installed.</returns>
        public bool Start(IReadOnlyList<string> species, int maxLevel, int levelStep, Action<string, int> heard)
        {
            Stop();
            var dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                _engine = new SpeechRecognitionEngine();
                var step = Math.Max(1, levelStep);
                var phrase = new GrammarBuilder(new Choices(species.ToArray())) { Culture = _engine.RecognizerInfo.Culture };
                phrase.Append(LevelWord, 0, 1);
                phrase.Append(new Choices(Enumerable.Range(1, Math.Max(1, (maxLevel + step - 1) / step)).Select(i => (i * step).ToString()).ToArray()));
                _engine.LoadGrammar(new Grammar(phrase));
                _engine.SetInputToDefaultAudioDevice();
                _heard = heard;
                _engine.SpeechRecognized += (_, e) => dispatcher.InvokeAsync(() => Tell(e.Result.Text));
                _engine.RecognizeAsync(RecognizeMode.Multiple);
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
            {
                Stop();
                return false;
            }
        }

        public void Stop()
        {
            _heard = null;
            _engine?.Dispose();
            _engine = null;
        }

        private void Tell(string text)
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (words.Count < 2 || !int.TryParse(words[^1], out var level)) return;
            words.RemoveAt(words.Count - 1);
            if (words[^1] == LevelWord) words.RemoveAt(words.Count - 1);
            _heard?.Invoke(string.Join(' ', words), level);
        }

        public void Dispose() => Stop();
    }
}
