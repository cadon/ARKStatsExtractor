using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace ASB.Desktop
{
    public partial class MainWindow
    {
        private static readonly Color DarkBackground = Color.FromRgb(0x0a, 0x0a, 0x0a);

        private readonly LibraryService _library;
        private readonly PreferencesStore _preferences;

        public MainWindow(IServiceProvider services, string browserFolder)
        {
            _library = services.GetRequiredService<LibraryService>();
            _preferences = services.GetRequiredService<PreferencesStore>();
            InitializeComponent();
            RestoreSize();

            Web.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = browserFolder;
            Web.BlazorWebViewInitialized += (_, e) =>
            {
                ShowTheme();
                var browser = e.WebView.CoreWebView2;
                browser.Settings.IsStatusBarEnabled = false;
                browser.Settings.IsPasswordAutosaveEnabled = false;
                browser.Settings.IsGeneralAutofillEnabled = false;
                browser.DocumentTitleChanged += (_, _) => Title = browser.DocumentTitle;
            };
            Web.Services = services;

            _preferences.Changed += OnPreferencesChanged;
            SystemEvents.UserPreferenceChanged += OnWindowsChanged;
            SourceInitialized += (_, _) => ShowTheme();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_library.SaveNow())
            {
                var texts = new Texts();
                texts.Use(_preferences.Current.Language);
                e.Cancel = MessageBox.Show(this, texts["As últimas mudanças da biblioteca não foram salvas. Fechar mesmo assim e perder essas mudanças?"], "ARK Smart Breeding",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
            }
            if (!e.Cancel) KeepSize();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _preferences.Changed -= OnPreferencesChanged;
            SystemEvents.UserPreferenceChanged -= OnWindowsChanged;
            base.OnClosed(e);
        }

        private void RestoreSize()
        {
            if (_preferences.Current.Window is not { } size) return;
            Width = Math.Clamp(size.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
            Height = Math.Clamp(size.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
            if (size.IsMaximized) WindowState = WindowState.Maximized;
        }

        private void KeepSize()
        {
            var size = new WindowSize(RestoreBounds.Width, RestoreBounds.Height, WindowState == WindowState.Maximized);
            if (size.Width > 0 && size != _preferences.Current.Window) _preferences.Update(p => p.Window = size);
        }

        private void OnPreferencesChanged() => Dispatcher.InvokeAsync(ShowTheme);
        private void OnWindowsChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.InvokeAsync(ShowTheme);

        /// <summary>
        /// Title bar and background in the theme of the interface, so nothing flashes at the start.
        /// </summary>
        private void ShowTheme()
        {
            var dark = _preferences.Current.Theme switch
            {
                Theme.Dark => true,
                Theme.Light => false,
                _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0
            };
            var background = dark ? DarkBackground : Colors.White;
            Background = new SolidColorBrush(background);
            if (Web.WebView != null) Web.WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(background.R, background.G, background.B);
            NativeWindow.SetDarkTitleBar(new WindowInteropHelper(this).Handle, dark);
        }
    }
}
