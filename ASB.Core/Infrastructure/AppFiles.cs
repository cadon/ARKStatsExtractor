using System;
using System.Collections.Generic;
using System.IO;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Replaces the files of the application while it is not running.
    /// </summary>
    public static class AppFiles
    {
        /// <summary>
        /// Files that only exist in the target folder are kept, e.g. downloaded values of mods.
        /// </summary>
        /// <param name="backup">Folder for the replaced files.</param>
        /// <exception cref="IOException">The files are like before in this case.</exception>
        /// <exception cref="UnauthorizedAccessException">The files are like before in this case.</exception>
        public static void Replace(string source, string target, string backup)
        {
            var moved = new List<(string path, string kept)>();
            var created = new List<string>();
            try
            {
                foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                {
                    var name = Path.GetRelativePath(source, file);
                    var path = Path.Combine(target, name);
                    if (File.Exists(path))
                    {
                        var kept = Path.Combine(backup, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                        File.Move(path, kept, true);
                        moved.Add((path, kept));
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    created.Add(path);
                    File.Copy(file, path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                foreach (var path in created) File.Delete(path);
                foreach (var (path, kept) in moved) File.Move(kept, path, true);
                throw;
            }
        }

        public static bool CanWrite(string folder)
        {
            var file = Path.Combine(folder, Path.GetRandomFileName());
            try
            {
                using (File.Create(file, 1, FileOptions.DeleteOnClose)) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
