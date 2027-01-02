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
    /// Replaces the dialogs of Windows. The answers are read from the file "answers.txt" in the data folder:
    /// each line is the answer to one dialog, several files are separated by "|". Without a line the dialog is cancelled.
    /// </summary>
    internal sealed class DevDesktop : IDesktop
    {
        private readonly string _answers;
        private ClipboardContent _clipboard = new(string.Empty);

        public DevDesktop(string dataFolder)
        {
            _answers = Path.Combine(dataFolder, "answers.txt");
            DefaultLibraryPath = Path.Combine(dataFolder, "library.asb");
        }

        public string DefaultLibraryPath { get; }

        public Version Version => new(0, 1, 0);

        public string Program => "ARK Smart Breeding Modern UI.exe";

        public bool CanUpdate => true;

        public void Update(string folder) => Console.WriteLine("update: " + folder);

        public Task<IReadOnlyList<string>> PickFilesAsync(string title, bool several, params FileType[] types) =>
            Task.FromResult<IReadOnlyList<string>>(NextAnswer()?.Split('|') ?? Array.Empty<string>());

        public Task<string> PickFolderAsync(string title, string initialFolder = null) => Task.FromResult(NextAnswer());

        public Task<string> PickSaveFileAsync(string title, string fileName, FileType type) => Task.FromResult(NextAnswer());

        public void ShowFolder(string path) => Console.WriteLine("folder: " + path);

        public void OpenWebsite(string url) => Console.WriteLine("website: " + url);

        public void SetClipboard(ClipboardContent content)
        {
            _clipboard = content;
            Console.WriteLine("clipboard: " + content.Text);
        }

        public ClipboardContent GetClipboard() => _clipboard;

        public void SetClipboardImage(byte[] png) => Console.WriteLine($"clipboard: image, {png.Length} bytes");

        // the passwords of the tests are not secret
        public string Protect(string secret) => secret;
        public string Unprotect(string secret) => secret;

        public void RequestAttention() => Console.WriteLine("attention");

        private string NextAnswer()
        {
            if (!File.Exists(_answers)) return null;
            var lines = File.ReadAllLines(_answers).Where(l => l.Length > 0).ToArray();
            if (lines.Length == 0) return null;
            File.WriteAllLines(_answers, lines.Skip(1));
            return lines[0];
        }
    }
}
