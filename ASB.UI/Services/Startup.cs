using System;
using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats.utils;
using ASB.Application;
using ASB.Infrastructure;

namespace ASB.UI.Services
{
    /// <summary>
    /// Opens the library and the export folder when the application starts.
    /// </summary>
    public sealed class Startup : IDisposable
    {
        private readonly LibraryService _library;
        private readonly PreferencesStore _preferences;
        private readonly ExportFolder _exportFolder;
        private readonly IDesktop _desktop;
        private readonly Toaster _toaster;
        private readonly ExportGunReceiver _exportGun;
        private readonly AppUpdate _update;

        public Startup(LibraryService library, PreferencesStore preferences, ExportFolder exportFolder, IDesktop desktop, Toaster toaster, ImportActions import, TimerAlarm alarm, ExportGunReceiver exportGun, AppUpdate update)
        {
            _update = update;
            _library = library;
            _preferences = preferences;
            _exportFolder = exportFolder;
            _desktop = desktop;
            _toaster = toaster;
            Import = import;
            Alarm = alarm;
            _exportGun = exportGun;
        }

        public ImportActions Import { get; }
        public TimerAlarm Alarm { get; }
        public bool IsReady { get; private set; }

        /// <summary>
        /// Why the last library was not opened.
        /// </summary>
        public LibraryFileException OpenProblem { get; private set; }

        public async Task RunAsync()
        {
            await Task.Yield();
            Notifier.Notified += ShowMessage;
            if (_library.Current == null)
            {
                OpenProblem = _library.OpenLast(_desktop.DefaultLibraryPath);
                UseExportFolder();
            }
            Import.WatchFolder();
            Alarm.Start();
            _exportGun.ConnectAtStart();
            IsReady = true;
            _ = _update.CheckAtStartAsync();
        }

        public void DismissProblem() => OpenProblem = null;

        /// <summary>
        /// The folder the user chose or the one of the installed game.
        /// </summary>
        private void UseExportFolder()
        {
            var folder = _preferences.Current.ExportFolder;
            if (string.IsNullOrEmpty(folder)) folder = ExportFolder.Detect().FirstOrDefault();
            _exportFolder.Use(folder, _preferences.Current.ExportFolderWatched, _preferences.Current.MoreExportFolders);
        }

        private void ShowMessage(string message, NotificationLevel level)
        {
            if (level != NotificationLevel.Information) _toaster.ShowError(message);
        }

        public void Dispose() => Notifier.Notified -= ShowMessage;
    }
}
