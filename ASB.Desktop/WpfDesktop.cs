using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Services;
using Microsoft.Win32;

namespace ASB.Desktop
{
    /// <summary>
    /// Dialogs, clipboard and taskbar of Windows.
    /// </summary>
    internal sealed class WpfDesktop : IDesktop
    {
        public WpfDesktop(string defaultLibraryPath) => DefaultLibraryPath = defaultLibraryPath;

        public string DefaultLibraryPath { get; }

        public Version Version => typeof(WpfDesktop).Assembly.GetName().Version;

        public string Program => UpdateInstaller.Program;

        public bool CanUpdate => AppFiles.CanWrite(AppContext.BaseDirectory);

        public void Update(string folder) => Window.Dispatcher.InvokeAsync(() =>
        {
            UpdateInstaller.Start(folder);
            Window.Close();
        });

        private static Window Window => System.Windows.Application.Current.MainWindow;

        public Task<IReadOnlyList<string>> PickFilesAsync(string title, bool several, params FileType[] types) => ShowAsync<IReadOnlyList<string>>(() =>
        {
            var dialog = new OpenFileDialog { Title = title, Multiselect = several, Filter = FilterOf(types) };
            return dialog.ShowDialog(Window) == true ? dialog.FileNames : Array.Empty<string>();
        });

        public Task<string> PickFolderAsync(string title, string initialFolder = null) => ShowAsync(() =>
        {
            var dialog = new OpenFolderDialog { Title = title };
            if (Directory.Exists(initialFolder)) dialog.InitialDirectory = initialFolder;
            return dialog.ShowDialog(Window) == true ? dialog.FolderName : null;
        });

        public Task<string> PickSaveFileAsync(string title, string fileName, FileType type) => ShowAsync(() =>
        {
            var dialog = new SaveFileDialog { Title = title, FileName = fileName, Filter = FilterOf(type), DefaultExt = type.Extensions[0] };
            return dialog.ShowDialog(Window) == true ? dialog.FileName : null;
        });

        public void ShowFolder(string path)
        {
            if (File.Exists(path)) Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Start(path);
        }

        public void OpenWebsite(string url)
        {
            // never start a program with this function
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps) Start(uri.AbsoluteUri);
        }

        public void SetClipboard(ClipboardContent content)
        {
            var data = new DataObject();
            data.SetText(content.Text);
            if (content.Creatures != null) data.SetData(ClipboardContent.CreatureFormat, content.Creatures);
            try
            {
                Clipboard.SetDataObject(data, true);
            }
            catch (COMException)
            {
                // another application uses the clipboard, WPF already tried it several times
            }
        }

        public void SetClipboardImage(byte[] png)
        {
            try
            {
                Clipboard.SetImage(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            }
            catch (COMException)
            {
                // another application uses the clipboard
            }
        }

        public ClipboardContent GetClipboard()
        {
            try
            {
                return new ClipboardContent(Clipboard.GetText(), Clipboard.GetData(ClipboardContent.CreatureFormat) as string);
            }
            catch (COMException)
            {
                return new ClipboardContent(string.Empty);
            }
        }

        public string Protect(string secret) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser));

        public string Unprotect(string secret)
        {
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return null;
            }
        }

        public void RequestAttention() => Window?.Dispatcher.InvokeAsync(() =>
        {
            if (!Window.IsActive) NativeWindow.FlashTaskbar(new WindowInteropHelper(Window).Handle);
        });

        /// <summary>
        /// Opens a dialog after the event of the web page is finished. The page could not react otherwise.
        /// </summary>
        private static Task<T> ShowAsync<T>(Func<T> dialog) => Window.Dispatcher.InvokeAsync(dialog, System.Windows.Threading.DispatcherPriority.Background).Task;

        private static string FilterOf(params FileType[] types) => string.Join("|", types.Select(t =>
        {
            var patterns = string.Join(";", t.Extensions.Select(e => "*." + e));
            return $"{t.Name} ({patterns})|{patterns}";
        }));

        private static void Start(string file, string arguments = null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(file, arguments ?? string.Empty) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                // no application for this file, there is nothing to repair
            }
        }
    }
}
