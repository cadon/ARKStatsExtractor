using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ARKBreedingStats.settings
{
    /// <summary>
    /// Tracks the state of local savegame files which are configured for automatic import
    /// and returns the locations which need to be imported because their file was created or changed.
    /// </summary>
    internal class SavegameAutoImportTracker
    {
        private readonly Dictionary<string, (DateTime LastWriteTimeUtc, long Length)> _signatures =
            new Dictionary<string, (DateTime, long)>(StringComparer.OrdinalIgnoreCase);
        private readonly TimeSpan _settleTime;

        /// <param name="settleTime">A file which was modified more recently than this is skipped, e.g. because the server might still be writing it.</param>
        public SavegameAutoImportTracker(TimeSpan settleTime)
        {
            _settleTime = settleTime;
        }

        /// <summary>
        /// Returns the auto-import locations whose local savegame file has changed since the last check (or was not checked yet).
        /// </summary>
        public IReadOnlyList<ATImportFileLocation> GetLocationsToImport(IEnumerable<ATImportFileLocation> locations, DateTime utcNow)
        {
            var enabledLocations = (locations ?? Enumerable.Empty<ATImportFileLocation>())
                .Where(l => l != null && l.AutoImport && !string.IsNullOrWhiteSpace(l.FileLocation))
                .ToArray();

            // forget signatures of disabled locations, so re-enabling them imports the current state again
            foreach (var key in _signatures.Keys.ToArray())
            {
                if (!enabledLocations.Any(l => string.Equals(l.FileLocation, key, StringComparison.OrdinalIgnoreCase)))
                    _signatures.Remove(key);
            }

            var locationsToImport = new List<ATImportFileLocation>();
            foreach (var location in enabledLocations)
            {
                FileInfo fileInfo;
                try
                {
                    var path = GetLocalSavegamePath(location.FileLocation);
                    if (path == null) continue; // e.g. FTP locations are not supported for the automatic import
                    fileInfo = new FileInfo(path);
                    if (!fileInfo.Exists) continue;
                }
                catch
                {
                    continue;
                }

                var signature = (fileInfo.LastWriteTimeUtc, fileInfo.Length);
                if (_signatures.TryGetValue(location.FileLocation, out var previousSignature)
                    && previousSignature == signature)
                    continue;

                // wait a moment if the file was just modified, the server might still be writing it
                if (utcNow - fileInfo.LastWriteTimeUtc < _settleTime)
                    continue;

                _signatures[location.FileLocation] = signature;
                locationsToImport.Add(location);
            }

            return locationsToImport;
        }

        /// <summary>
        /// Returns the local file path of the given savegame location or null if it is not a local file (e.g. FTP).
        /// </summary>
        public static string GetLocalSavegamePath(string fileLocation)
        {
            if (string.IsNullOrWhiteSpace(fileLocation)) return null;
            if (Uri.TryCreate(fileLocation, UriKind.Absolute, out var uri) && uri.Scheme.Length > 1)
                return uri.IsFile ? uri.LocalPath : null; // other schemes like ftp are not supported for the automatic import
            return fileLocation; // Windows path with a drive letter, e.g. C:\...
        }
    }
}
