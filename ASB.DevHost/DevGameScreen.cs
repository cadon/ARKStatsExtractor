using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ASB.Application;
using ASB.UI.Services;

namespace ASB.DevHost
{
    /// <summary>
    /// There is no game: the file "screen.bmp" in the data folder is its picture, the overlay is written to the console.
    /// </summary>
    internal sealed class DevGameScreen : IGameScreen
    {
        private readonly string _picture;

        public DevGameScreen(string dataFolder) => _picture = Path.Combine(dataFolder, "screen.bmp");

        public bool IsActive(string process) => File.Exists(_picture);
        public Task<ScreenImage> CaptureAsync(string process, bool activate) => Task.FromResult(Load(_picture));
        public ScreenImage Load(string path) => File.Exists(path) ? ScreenImage.FromBmp(File.ReadAllBytes(path)) : null;
        public IReadOnlyList<(string, ScreenImage)> DrawCharacters(string fontFile, int height, string characters) => null;
        public ScreenImage GetClipboardImage() => null;

        public bool ShowOverlay(OverlayContent content, string process)
        {
            if (!File.Exists(_picture) && !content.Placement.UsePosition) return false;
            Console.WriteLine($"overlay: {string.Join("; ", content.Sections.SelectMany(s => s.Lines))} | {string.Join("; ", content.Levels.Select(l => l.Text))} | {content.Info}");
            return true;
        }

        public void HideOverlay() => Console.WriteLine("overlay: off");
        public bool StartListening(IReadOnlyList<string> species, int maxLevel, int levelStep, Action<string, int> heard) => false;
        public void StopListening() { }
    }
}
