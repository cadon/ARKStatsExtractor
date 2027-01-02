using System;
using System.IO;
using System.Threading;
using System.Windows;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;
using ASB.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace ASB.Desktop
{
    public partial class App
    {
        private const string LibraryExtension = ".asb";

        private Mutex _instance;
        private ServiceProvider _services;

        /// <summary>
        /// Arguments: a library file to open, "--data folder" to keep the settings and the default library in this folder.
        /// </summary>
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (UpdateInstaller.IsInstallation(e.Args))
            {
                Install(e.Args);
                return;
            }
            var dataFolder = Array.IndexOf(e.Args, "--data") is >= 0 and var index && index + 1 < e.Args.Length ? Path.GetFullPath(e.Args[index + 1]) : null;
            var preferencesPath = dataFolder == null ? PreferencesStore.DefaultPath : Path.Combine(dataFolder, "preferences.json");

            var services = new ServiceCollection();
            services.AddWpfBlazorWebView();
            services.AddAsbUi(preferencesPath);
            services.AddSingleton<IDesktop>(new WpfDesktop(dataFolder == null ? LibraryService.DefaultPath : Path.Combine(dataFolder, "Biblioteca" + LibraryExtension)));
            services.AddSingleton<IGameScreen, GameScreen>();
            _services = services.BuildServiceProvider();

            DispatcherUnhandledException += (_, error) =>
            {
                error.Handled = true;
                CloseAfterError(error.Exception);
            };

            var texts = new Texts();
            texts.Use(_services.GetRequiredService<Preferences>().Language);
            if (!IsOnlyInstance(preferencesPath))
            {
                MessageBox.Show(texts["O ARK Smart Breeding já está aberto."], "ARK Smart Breeding", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            if (!IsWebViewAvailable())
            {
                MessageBox.Show(texts["Falta o Microsoft Edge WebView2 Runtime, um componente do Windows. Instale-o pela página da Microsoft que será aberta e abra o aplicativo de novo."],
                    "ARK Smart Breeding", MessageBoxButton.OK, MessageBoxImage.Warning);
                _services.GetRequiredService<IDesktop>().OpenWebsite("https://developer.microsoft.com/microsoft-edge/webview2/");
                Shutdown();
                return;
            }

            if (Array.Find(e.Args, a => a.EndsWith(LibraryExtension, StringComparison.OrdinalIgnoreCase) && File.Exists(a)) is { } library)
                _services.GetRequiredService<PreferencesStore>().Update(p => p.AddRecentLibrary(Path.GetFullPath(library)));

            MainWindow = new MainWindow(_services, Path.Combine(Path.GetDirectoryName(preferencesPath)!, "WebView2"));
            MainWindow.Show();
        }

        private void Install(string[] arguments)
        {
            try
            {
                UpdateInstaller.Run(arguments);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var texts = new Texts();
                texts.Use(string.Empty);
                MessageBox.Show(texts["A atualização não foi instalada. A versão anterior continua no lugar."] + "\n\n" + ex.Message, "ARK Smart Breeding", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Shutdown();
        }

        /// <summary>
        /// The state of the interface is unknown after an unexpected error, but the library is still intact.
        /// </summary>
        private void CloseAfterError(Exception exception)
        {
            var isSaved = _services.GetRequiredService<LibraryService>().SaveNow();
            var texts = new Texts();
            texts.Use(_services.GetRequiredService<Preferences>().Language);
            MessageBox.Show((isSaved ? texts["Um erro inesperado fechou o aplicativo. Sua biblioteca foi salva."] : texts["Um erro inesperado fechou o aplicativo. As últimas mudanças da biblioteca não foram salvas."]) + "\n\n" + exception.Message,
                "ARK Smart Breeding", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }

        /// <summary>
        /// Two instances would overwrite the settings of each other.
        /// </summary>
        private bool IsOnlyInstance(string preferencesPath)
        {
            _instance = new Mutex(true, "ASB.ModernUI." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(preferencesPath.ToUpperInvariant()))), out var isNew);
            return isNew;
        }

        private static bool IsWebViewAvailable()
        {
            try
            {
                return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (WebView2RuntimeNotFoundException)
            {
                return false;
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // the scoped services of the interface can only be disposed asynchronously
            _services?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
            _instance?.Dispose();
            base.OnExit(e);
        }
    }
}
