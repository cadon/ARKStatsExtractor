using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using ARKBreedingStats.Library;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace ASB.Infrastructure
{
    public enum LibraryFileProblem { NotFound, NotReadable, Empty, NotALibrary, NewerFormat, OldXmlFormat, ChangedByOther, NotWritable, VerificationFailed }

    public sealed class LibraryFileException : Exception
    {
        public LibraryFileException(LibraryFileProblem problem, string path, Exception inner = null) : base($"{problem}: {path}", inner)
        {
            Problem = problem;
            Path = path;
        }

        public LibraryFileProblem Problem { get; }
        public string Path { get; }
    }

    /// <summary>
    /// Reads and writes a library in the format of the original application, so the same file can be used with both.
    /// Information this version doesn't know is kept, an existing file is only replaced after the new content was verified.
    /// </summary>
    public sealed class LibraryFile
    {
        public const string Extension = ".asb";
        public const string BackupFolderName = "backups";
        private const int ReadAttempts = 4;
        private const int DelayBetweenAttemptsMs = 250;
        private static readonly DefaultContractResolver Contracts = new();

        private JObject _original;
        private byte[] _hash;

        public LibraryFile(string path) => Path = System.IO.Path.GetFullPath(path);

        public string Path { get; }

        /// <summary>
        /// Name of the last backup, null if none was created.
        /// </summary>
        public string LastBackup { get; private set; }

        public DateTime? LastBackupAt { get; private set; }

        public CreatureCollection Load()
        {
            if (System.IO.Path.GetExtension(Path).Equals(".xml", StringComparison.OrdinalIgnoreCase)) throw Problem(LibraryFileProblem.OldXmlFormat);
            if (!File.Exists(Path)) throw Problem(LibraryFileProblem.NotFound);

            var content = ReadContent(Path);
            var (json, library) = Parse(content);
            _original = json;
            _hash = SHA256.HashData(content);
            return library;
        }

        /// <summary>
        /// Serializes the library. Call this on the thread that changes the library, then <see cref="Write"/> can run on another one.
        /// </summary>
        public JObject Serialize(CreatureCollection library)
        {
            library.FormatVersion = CreatureCollection.CurrentLibraryFormatVersion;
            var json = JObject.FromObject(library, Serializer());
            if (_original != null) KeepUnknownValues(_original, json);
            return json;
        }

        /// <param name="overwriteChanges">Replace the file even if it was changed by another application since it was loaded.</param>
        public void Write(JObject json, int backupCount, TimeSpan backupInterval, bool overwriteChanges = false)
        {
            var exists = File.Exists(Path);
            if (exists && !overwriteChanges && WasChangedByOther()) throw Problem(LibraryFileProblem.ChangedByOther);

            var temporaryPath = $"{Path}.{Environment.ProcessId}.tmp";
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                using (var writer = new JsonTextWriter(new StreamWriter(temporaryPath)) { DateTimeZoneHandling = DateTimeZoneHandling.Utc })
                    json.WriteTo(writer);

                var content = File.ReadAllBytes(temporaryPath);
                Verify(content, json);

                if (exists)
                {
                    if (backupCount > 0 && (LastBackupAt == null || DateTime.Now - LastBackupAt >= backupInterval)) CreateBackup(backupCount);
                    File.Replace(temporaryPath, Path, null, true);
                }
                else File.Move(temporaryPath, Path);

                _original = json;
                _hash = SHA256.HashData(content);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw Problem(LibraryFileProblem.NotWritable, ex);
            }
            finally
            {
                try { File.Delete(temporaryPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a leftover temporary file does no harm */ }
            }
        }

        /// <summary>
        /// True if the content of the file is not the one loaded or written by this object.
        /// </summary>
        public bool WasChangedByOther() => _hash != null && File.Exists(Path) && !SHA256.HashData(ReadContent(Path)).AsSpan().SequenceEqual(_hash);

        public IReadOnlyList<FileInfo> Backups() => Backups(Path);

        public static IReadOnlyList<FileInfo> Backups(string libraryPath)
        {
            var folder = new DirectoryInfo(BackupFolder(libraryPath));
            if (!folder.Exists) return Array.Empty<FileInfo>();
            var prefix = System.IO.Path.GetFileNameWithoutExtension(libraryPath) + "_backup_";
            return folder.GetFiles("*" + Extension).Where(f => f.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.Name).ToArray();
        }

        private void CreateBackup(int keep)
        {
            var folder = Directory.CreateDirectory(BackupFolder(Path));
            var name = $"{System.IO.Path.GetFileNameWithoutExtension(Path)}_backup_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}{Extension}";
            File.Copy(Path, System.IO.Path.Combine(folder.FullName, name), false);
            LastBackup = System.IO.Path.Combine(folder.FullName, name);
            LastBackupAt = DateTime.Now;
            foreach (var old in Backups().Skip(keep))
                old.Delete();
        }

        private static string BackupFolder(string libraryPath) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(libraryPath)!, BackupFolderName);

        private (JObject, CreatureCollection) Parse(byte[] content)
        {
            if (content.Length == 0) throw Problem(LibraryFileProblem.Empty);
            try
            {
                using var reader = new JsonTextReader(new StreamReader(new MemoryStream(content))) { DateParseHandling = DateParseHandling.None };
                var json = JObject.Load(reader);
                var format = (string)json["FormatVersion"];
                if (json["creatures"] is not JArray || !Version.TryParse(format, out var version)) throw Problem(LibraryFileProblem.NotALibrary);
                if (version > Version.Parse(CreatureCollection.CurrentLibraryFormatVersion)) throw Problem(LibraryFileProblem.NewerFormat);
                return (json, json.ToObject<CreatureCollection>(Serializer()));
            }
            catch (JsonException ex)
            {
                throw Problem(LibraryFileProblem.NotALibrary, ex);
            }
        }

        /// <summary>
        /// The written file has to be readable and has to contain the same creatures.
        /// </summary>
        private void Verify(byte[] content, JObject expected)
        {
            try
            {
                var (json, library) = Parse(content);
                var ids = expected["creatures"]!.Select(c => (string)c["guid"]).ToArray();
                if (!json["creatures"]!.Select(c => (string)c["guid"]).SequenceEqual(ids) || library.creatures.Count != ids.Length)
                    throw Problem(LibraryFileProblem.VerificationFailed);
            }
            catch (LibraryFileException ex) when (ex.Problem != LibraryFileProblem.VerificationFailed)
            {
                throw Problem(LibraryFileProblem.VerificationFailed, ex);
            }
        }

        /// <summary>
        /// The file can be incomplete for a moment if it is synchronized or another application writes it.
        /// </summary>
        private byte[] ReadContent(string path)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var memory = new MemoryStream();
                    stream.CopyTo(memory);
                    if (memory.Length > 0 || attempt == ReadAttempts) return memory.ToArray();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == ReadAttempts) throw Problem(LibraryFileProblem.NotReadable, ex);
                }
                Thread.Sleep(DelayBetweenAttemptsMs * attempt);
            }
        }

        /// <summary>
        /// Same settings as in the original application. Times are saved in UTC, so a synchronized file is correct in different time zones.
        /// </summary>
        private static JsonSerializer Serializer() => new() { DateTimeZoneHandling = DateTimeZoneHandling.Utc, ContractResolver = Contracts };

        #region Unknown values

        private static void KeepUnknownValues(JObject original, JObject current)
        {
            CopyUnknown(original, current, typeof(CreatureCollection));
            CopyUnknown(original["serverMultipliers"] as JObject, current["serverMultipliers"] as JObject, typeof(ARKBreedingStats.values.ServerMultipliers));
            CopyUnknownOfItems(original, current, "creatures", typeof(Creature), "guid");
            CopyUnknownOfItems(original, current, "creaturesValues", typeof(CreatureValues), "guid");
            CopyUnknownOfItems(original, current, "players", typeof(Player), "PlayerName");
            CopyUnknownOfItems(original, current, "tribes", typeof(Tribe), "TribeName");
            CopyUnknownOfItems(original, current, "noteList", typeof(Note), "Title");
        }

        private static void CopyUnknownOfItems(JObject original, JObject current, string listName, Type type, string key)
        {
            if (original[listName] is not JArray originalItems || current[listName] is not JArray currentItems) return;
            var byKey = originalItems.OfType<JObject>().Where(i => i[key] != null).GroupBy(i => i[key].ToString()).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
            foreach (var item in currentItems.OfType<JObject>())
                if (item[key] != null && byKey.TryGetValue(item[key].ToString(), out var originalItem))
                    CopyUnknown(originalItem, item, type);
        }

        private static void CopyUnknown(JObject original, JObject current, Type type)
        {
            if (original == null || current == null || Contracts.ResolveContract(type) is not JsonObjectContract contract) return;
            foreach (var property in original.Properties())
                if (contract.Properties.GetClosestMatchProperty(property.Name) == null && current[property.Name] == null)
                    current[property.Name] = property.Value.DeepClone();
        }

        #endregion

        private LibraryFileException Problem(LibraryFileProblem problem, Exception inner = null) => new(problem, Path, inner);
    }
}
