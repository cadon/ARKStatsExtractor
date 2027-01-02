using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ASB.UI.Services;

namespace ASB.Desktop
{
    /// <summary>
    /// Transparent window above the game. It never takes the focus and the mouse goes through it.
    /// </summary>
    internal sealed class OverlayWindow : Window
    {
        private const double TextSize = 16;
        private const double HeadingSize = 13;
        private const double LevelGap = 30;

        private static readonly Brush Normal = Frozen(Color.FromRgb(0xfa, 0xfa, 0xfa));
        private static readonly Brush Good = Frozen(Color.FromRgb(0x5e, 0xea, 0xd4));
        private static readonly Brush Warning = Frozen(Color.FromRgb(0xfc, 0xd3, 0x4d));
        private static readonly Brush Backdrop = Frozen(Color.FromArgb(0xb8, 0x0a, 0x0a, 0x0a));

        private readonly Canvas _canvas = new();
        private OverlayContent _content;
        private string _signature;
        private Int32Rect _area;

        public OverlayWindow()
        {
            Title = "ARK Smart Breeding";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI");
            Content = _canvas;
            SourceInitialized += (_, _) => NativeWindow.LetMouseThrough(new WindowInteropHelper(this).Handle);
        }

        /// <param name="area">Position of the game in pixels of the screen.</param>
        public void Display(OverlayContent content, Int32Rect area)
        {
            if (!IsVisible)
            {
                Show();
                _area = default;
            }
            if (area != _area)
            {
                NativeWindow.Move(new WindowInteropHelper(this).Handle, area);
                _area = area;
            }
            // the content is only drawn again if it changed
            var signature = JsonSerializer.Serialize(content) + area.Width;
            if (signature == _signature) return;
            _signature = signature;
            _content = content;
            Draw();
        }

        private void Draw()
        {
            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var scale = dpi * _content.Placement.Scale;
            // the positions are pixels of the game
            _canvas.LayoutTransform = new ScaleTransform(1 / dpi, 1 / dpi);
            _canvas.Children.Clear();

            foreach (var level in _content.Levels)
            {
                var box = Box(scale, new TextBlock { Text = level.Text, Foreground = BrushOf(level.Tone), FontSize = TextSize * scale, FontWeight = FontWeights.SemiBold });
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Place(box, level.At.Right + LevelGap, level.At.Top + (level.At.Height - box.DesiredSize.Height) / 2);
            }

            if (_content.Sections.Count > 0)
            {
                var panel = new StackPanel();
                foreach (var section in _content.Sections)
                {
                    panel.Children.Add(new TextBlock { Text = section.Title, Foreground = Good, FontSize = HeadingSize * scale, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 8 * scale, 0, 2 * scale) });
                    panel.Children.Add(Text(string.Join("\n", section.Lines), Normal, scale));
                }
                Place(Box(scale, panel), _content.Placement.TimersX, _content.Placement.TimersY);
            }

            if (!string.IsNullOrEmpty(_content.Info))
            {
                var box = Box(scale, Text(_content.Info, BrushOf(_content.InfoTone), scale));
                box.MaxWidth = _content.Placement.InfoWidth * scale;
                _canvas.Children.Add(box);
                box.Measure(new Size(box.MaxWidth, double.PositiveInfinity));
                Canvas.SetLeft(box, _area.Width - box.DesiredSize.Width - _content.Placement.InfoX);
                Canvas.SetTop(box, _content.Placement.InfoY);
            }
        }

        private void Place(UIElement element, double x, double y)
        {
            _canvas.Children.Add(element);
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
        }

        private static TextBlock Text(string text, Brush brush, double scale) => new() { Text = text, Foreground = brush, FontSize = TextSize * scale, TextWrapping = TextWrapping.Wrap };

        /// <summary>
        /// The dark background keeps the text readable in front of every scene.
        /// </summary>
        private static Border Box(double scale, UIElement content) => new() { Background = Backdrop, CornerRadius = new CornerRadius(6 * scale), Padding = new Thickness(10 * scale, 5 * scale, 10 * scale, 5 * scale), Child = content };

        private static Brush BrushOf(OverlayTone tone) => tone switch { OverlayTone.Good => Good, OverlayTone.Warning => Warning, _ => Normal };

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
