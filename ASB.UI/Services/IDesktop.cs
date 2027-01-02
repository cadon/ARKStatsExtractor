using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ASB.Application;

namespace ASB.UI.Services
{
    public sealed record FileType(string Name, params string[] Extensions);

    /// <summary>
    /// Functions of the operating system the interface needs. Implemented by the desktop application and the development host.
    /// </summary>
    public interface IDesktop
    {
        /// <returns>Empty if the user cancels.</returns>
        Task<IReadOnlyList<string>> PickFilesAsync(string title, bool several, params FileType[] types);

        /// <returns>Null if the user cancels.</returns>
        Task<string> PickFolderAsync(string title, string initialFolder = null);

        /// <returns>Null if the user cancels.</returns>
        Task<string> PickSaveFileAsync(string title, string fileName, FileType type);

        /// <summary>
        /// Shows a folder or the folder of a file.
        /// </summary>
        void ShowFolder(string path);

        void OpenWebsite(string url);

        void SetClipboard(ClipboardContent content);

        ClipboardContent GetClipboard();

        /// <param name="png">Content of a PNG file.</param>
        void SetClipboardImage(byte[] png);

        /// <summary>
        /// Informs the user even if the application is in the background.
        /// </summary>
        void RequestAttention();

        /// <summary>
        /// Encrypts a password, so only the current user of this computer can read it.
        /// </summary>
        string Protect(string secret);

        /// <returns>Null if it cannot be decrypted, e.g. because the settings are from another computer.</returns>
        string Unprotect(string secret);

        /// <summary>
        /// Path of the default library.
        /// </summary>
        string DefaultLibraryPath { get; }

        /// <summary>
        /// Version of the application.
        /// </summary>
        Version Version { get; }

        /// <summary>
        /// File name of the application.
        /// </summary>
        string Program { get; }

        /// <summary>
        /// False if the files of the application cannot be replaced, e.g. because of missing permissions.
        /// </summary>
        bool CanUpdate { get; }

        /// <summary>
        /// Closes the application, replaces its files and starts it again.
        /// </summary>
        /// <param name="folder">Files of the new version.</param>
        void Update(string folder);
    }
}
