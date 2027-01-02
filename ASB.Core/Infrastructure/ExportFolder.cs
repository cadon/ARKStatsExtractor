using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ARKBreedingStats;
using ARKBreedingStats.importExported;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ARKBreedingStats.utils;
using ASB.Application;

namespace ASB.Infrastructure
{
    /// <param name="Species">Null if the species is unknown, e.g. of a mod.</param>
    public sealed record ExportedFile(string Path, DateTime Date, string Name, Species Species, Sex Sex, int Level, Guid Guid, byte[] Colors);

    /// <summary>
    /// Folder where the game saves exported creatures. Changes of the folder are reported.
    /// </summary>
    public sealed class ExportFolder : IDisposable
    {
        private const int ChangeDelayMs = 400;

        private readonly ConcurrentDictionary<string, ExportedFile> _cache = new();
        private readonly Timer _changed;
        private IReadOnlyList<string> _folders = Array.Empty<string>();
        private readonly List<FileSystemWatcher> _watchers = new();

        public ExportFolder(GameData gameData)
        {
            _changed = new Timer(_ => Changed?.Invoke());
            gameData.Loaded += _cache.Clear;
        }

        /// <summary>
        /// Raised on another thread.
        /// </summary>
        public event Action Changed;

        /// <summary>
        /// The main folder.
        /// </summary>
        public string Path => _folders.FirstOrDefault();

        /// <summary>
        /// All folders, e.g. of several installations of the game.
        /// </summary>
        public IReadOnlyList<string> Paths => _folders;

        /// <summary>
        /// At least one of the folders is available.
        /// </summary>
        public bool Exists => _folders.Any(Directory.Exists);

        public bool Contains(string file) => _folders.Contains(System.IO.Path.GetDirectoryName(file), StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Folders of the installed games, the last used first.
        /// </summary>
        public static IReadOnlyList<string> Detect()
        {
            try
            {
                return ArkInstallationPath.GetListOfExportFolders(out var folders, out _)
                    ? folders.Select(f => f.path).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                    : Array.Empty<string>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Array.Empty<string>();
            }
        }

        public void Use(string path, bool watch, IEnumerable<string> more = null)
        {
            StopWatching();
            _folders = (more ?? Array.Empty<string>()).Prepend(path).Where(p => !string.IsNullOrEmpty(p)).Select(System.IO.Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            _cache.Clear();
            if (watch) _watchers.AddRange(_folders.Where(Directory.Exists).Select(Watch));
        }

        private FileSystemWatcher Watch(string folder)
        {
            var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            // the game writes a file in several steps
            FileSystemEventHandler report = (_, e) => { if (CreatureImportService.IsSupported(e.Name)) _changed.Change(ChangeDelayMs, Timeout.Infinite); };
            watcher.Created += report;
            watcher.Changed += report;
            watcher.Deleted += report;
            watcher.Renamed += (_, _) => _changed.Change(ChangeDelayMs, Timeout.Infinite);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        private void StopWatching()
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
        }

        /// <summary>
        /// The last exported creatures, the newest first.
        /// </summary>
        /// <param name="total">Number of all files.</param>
        public IReadOnlyList<ExportedFile> Files(int max, out int total)
        {
            total = 0;
            if (!Exists) return Array.Empty<ExportedFile>();
            try
            {
                var files = _folders.Where(Directory.Exists).SelectMany(f => new DirectoryInfo(f).EnumerateFiles()).Where(f => CreatureImportService.IsSupported(f.Name)).OrderByDescending(f => f.LastWriteTime).ToArray();
                total = files.Length;
                return files.Take(max).Select(Read).Where(f => f != null).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Array.Empty<ExportedFile>();
            }
        }

        private ExportedFile Read(FileInfo file)
        {
            if (_cache.TryGetValue(file.FullName, out var cached) && cached.Date == file.LastWriteTime) return cached;
            try
            {
                ExportedFile result;
                if (file.Extension.Equals(".ini", StringComparison.OrdinalIgnoreCase))
                {
                    var values = ImportExported.ReadExportedCreature(file.FullName);
                    if (values == null) return null;
                    result = new ExportedFile(file.FullName, file.LastWriteTime, values.name, values.Species, values.sex, values.level, values.guid, values.colorIDs);
                }
                else
                {
                    var creature = ImportExportGun.LoadCreature(file.FullName, out _, out _, out _, true);
                    if (creature == null) return null;
                    result = new ExportedFile(file.FullName, file.LastWriteTime, creature.name, creature.Species, creature.sex, creature.Level, creature.guid, creature.colors);
                }
                return _cache[file.FullName] = result;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException or ArgumentException or InvalidDataException)
            {
                return null;
            }
        }

        public void Dispose()
        {
            StopWatching();
            _changed.Dispose();
        }
    }
}
