using System;
using System.IO;
using ASB.Application;
using ASB.Infrastructure;
using Microsoft.VisualBasic.FileIO;

namespace ASB.UI.Services
{
    /// <summary>
    /// Moves or deletes exported files after their creature was added, if the user wants it. Files outside of the export folders are never changed.
    /// </summary>
    public sealed class ExportedFiles
    {
        public const string FolderName = "importadas";

        private readonly Preferences _preferences;
        private readonly ExportFolder _folder;

        public ExportedFiles(Preferences preferences, ExportFolder folder)
        {
            _preferences = preferences;
            _folder = folder;
        }

        /// <returns>False if the file could not be moved or deleted.</returns>
        public bool Handle(string path)
        {
            if (_preferences.AfterImport == ImportedFile.Keep || path == null || !_folder.Contains(path)) return true;
            try
            {
                if (_preferences.AfterImport == ImportedFile.Delete)
                {
                    FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    return true;
                }
                var folder = Path.Combine(Path.GetDirectoryName(path)!, FolderName);
                Directory.CreateDirectory(folder);
                File.Move(path, Path.Combine(folder, Path.GetFileName(path)), true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                return false;
            }
        }
    }
}
