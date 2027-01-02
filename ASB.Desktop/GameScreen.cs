using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ASB.Application;
using ASB.UI.Services;

namespace ASB.Desktop
{
    /// <summary>
    /// Window of the running game.
    /// </summary>
    internal sealed class GameScreen : IGameScreen, IDisposable
    {
        private static readonly TimeSpan ActivationTime = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan HidingTime = TimeSpan.FromMilliseconds(80);

        private readonly VoiceCommands _voice = new();
        private OverlayWindow _overlay;

        private static Window MainWindow => System.Windows.Application.Current.MainWindow;

        public bool IsActive(string process) => WindowOf(process) is var window && window != IntPtr.Zero && NativeWindow.GetForegroundWindow() == window;

        public async Task<ScreenImage> CaptureAsync(string process, bool activate)
        {
            var window = WindowOf(process);
            if (window == IntPtr.Zero) return null;
            if (activate)
            {
                NativeWindow.Activate(window);
                await Task.Delay(ActivationTime);
                // the texts of the overlay must not be read
                if (_overlay?.IsVisible == true)
                {
                    _overlay.Opacity = 0;
                    await Task.Delay(HidingTime);
                }
            }
            try
            {
                return NativeWindow.Capture(window);
            }
            finally
            {
                if (_overlay != null) _overlay.Opacity = 1;
                if (activate) NativeWindow.Activate(new WindowInteropHelper(MainWindow).Handle);
            }
        }

        public ScreenImage Load(string path)
        {
            try
            {
                return ImageOf(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(path)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
            {
                return null;
            }
        }

        public IReadOnlyList<(string text, ScreenImage picture)> DrawCharacters(string fontFile, int height, string characters)
        {
            // ratios of the font the game uses, determined for the original application
            const double sizeOfHeight = 100d / 118 * 96 / 72;
            const double topOfHeight = -0.24;
            const double dpi = 96;
            try
            {
                var family = Fonts.GetFontFamilies(new Uri(Path.GetFullPath(fontFile))).FirstOrDefault();
                if (family == null) return null;
                var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                return characters.Select(c =>
                {
                    var visual = new DrawingVisual();
                    using (var drawing = visual.RenderOpen())
                    {
                        drawing.DrawRectangle(Brushes.Black, null, new Rect(0, 0, height * 2, height));
                        drawing.DrawText(new FormattedText(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, height * sizeOfHeight, Brushes.White, 1), new Point(height / 4d, height * topOfHeight));
                    }
                    var bitmap = new RenderTargetBitmap(height * 2, height, dpi, dpi, PixelFormats.Pbgra32);
                    bitmap.Render(visual);
                    return (c.ToString(), ImageOf(bitmap));
                }).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileFormatException or UriFormatException or ArgumentException)
            {
                return null;
            }
        }

        public ScreenImage GetClipboardImage()
        {
            try
            {
                return Clipboard.GetImage() is { } image ? ImageOf(image) : null;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // another application uses the clipboard
                return null;
            }
        }

        public bool ShowOverlay(OverlayContent content, string process)
        {
            Int32Rect area;
            if (content.Placement.UsePosition)
            {
                area = new Int32Rect(content.Placement.X, content.Placement.Y, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight);
            }
            else
            {
                var window = WindowOf(process);
                if (window == IntPtr.Zero) return false;
                // a minimized game has no size, keep the overlay for later
                if (NativeWindow.ClientAreaOf(window) is not { HasArea: true } client)
                {
                    _overlay?.Hide();
                    return true;
                }
                area = client;
            }
            _overlay ??= new OverlayWindow();
            _overlay.Display(content, area);
            return true;
        }

        public void HideOverlay()
        {
            _overlay?.Close();
            _overlay = null;
        }

        public bool StartListening(IReadOnlyList<string> species, int maxLevel, int levelStep, Action<string, int> heard) => _voice.Start(species, maxLevel, levelStep, heard);

        public void StopListening() => _voice.Stop();

        public void Dispose() => _voice.Dispose();

        /// <summary>
        /// Some programs for streaming have several processes, only one of them has a window.
        /// </summary>
        private static IntPtr WindowOf(string process)
        {
            if (string.IsNullOrWhiteSpace(process)) return IntPtr.Zero;
            var processes = Process.GetProcessesByName(process);
            try
            {
                return processes.Select(p => p.MainWindowHandle).FirstOrDefault(w => w != IntPtr.Zero);
            }
            finally
            {
                foreach (var p in processes) p.Dispose();
            }
        }

        private static ScreenImage ImageOf(BitmapSource source)
        {
            var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
            var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            return new ScreenImage(bitmap.PixelWidth, bitmap.PixelHeight, pixels);
        }
    }
}
