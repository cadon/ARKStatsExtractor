using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.mods;
using ARKBreedingStats.values;
using ASB.Application;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Downloads new values of species and mods from the source the original application uses. Only called when the user asks for it.
    /// </summary>
    public sealed class GameDataUpdateService
    {
        private static readonly Uri Source = new("https://raw.githubusercontent.com/arkutils/Obelisk/master/data/asb/");
        private static readonly string[] SupportedFormats = { "1.12", "1.13", "1.14-flyerspeed", "1.15-asa", "1.16-mod-remap" };

        private readonly HttpClient _client;
        private readonly GameData _gameData;
        private readonly LibraryService _library;
        private readonly string _folder;

        public GameDataUpdateService(GameData gameData, LibraryService library)
            : this(gameData, library, new HttpClient { Timeout = TimeSpan.FromMinutes(2) }, FileService.GetJsonPath(FileService.ValuesFolder)) { }

        internal GameDataUpdateService(GameData gameData, LibraryService library, HttpClient client, string folder)
        {
            _gameData = gameData;
            _library = library;
            _client = client;
            _folder = folder;
        }

        /// <summary>
        /// Downloads the list of available files and replaces the ones of this computer that are outdated.
        /// </summary>
        /// <returns>Number of updated files.</returns>
        /// <exception cref="GameDataUpdateException">The files are not changed in this case.</exception>
        public async Task<int> UpdateAsync(CancellationToken cancellation = default)
        {
            var manifest = await DownloadAsync(FileService.ManifestFileName, cancellation);
            var outdated = ((JObject)manifest["files"] ?? new JObject()).Properties()
                .Where(f => IsPlainFileName(f.Name) && File.Exists(Path.Combine(_folder, f.Name)) && VersionOf(f.Name) != (string)f.Value["version"])
                .Select(f => f.Name).ToArray();
            var files = new Dictionary<string, JObject> { [FileService.ManifestFileName] = manifest };
            foreach (var file in outdated) files[file] = await DownloadAsync(file, cancellation);
            Replace(files);
            return outdated.Length;
        }

        /// <summary>
        /// Downloads the values of mods that are not on this computer yet.
        /// </summary>
        /// <exception cref="GameDataUpdateException">No file is changed in this case.</exception>
        public async Task DownloadModsAsync(IEnumerable<ModInfo> mods, CancellationToken cancellation = default)
        {
            var files = new Dictionary<string, JObject>();
            foreach (var name in mods.Select(m => m.Mod.FileName).Where(f => IsPlainFileName(f) && !File.Exists(Path.Combine(_folder, f))).ToArray())
                files[name] = await DownloadAsync(name, cancellation);
            if (files.Count > 0) Replace(files);
        }

        private async Task<JObject> DownloadAsync(string file, CancellationToken cancellation)
        {
            try
            {
                var content = JObject.Parse(await _client.GetStringAsync(new Uri(Source, Uri.EscapeDataString(file)), cancellation));
                if (!SupportedFormats.Contains((string)content["format"])) throw new GameDataUpdateException(GameDataUpdateProblem.NewFormat);
                return content;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                throw new GameDataUpdateException(GameDataUpdateProblem.NoConnection, ex);
            }
            catch (JsonException ex)
            {
                throw new GameDataUpdateException(GameDataUpdateProblem.InvalidFile, ex);
            }
        }

        /// <summary>
        /// Writes the files and loads them. If they cannot be loaded, the files before are used again.
        /// </summary>
        private void Replace(Dictionary<string, JObject> files)
        {
            var before = files.Keys.Select(f => Path.Combine(_folder, f)).ToDictionary(p => p, p => File.Exists(p) ? File.ReadAllBytes(p) : null);
            try
            {
                foreach (var (file, content) in files)
                {
                    var path = Path.Combine(_folder, file);
                    File.WriteAllText(path + ".new", content.ToString(Formatting.None));
                    File.Move(path + ".new", path, true);
                }
                Reload();
            }
            catch (Exception ex)
            {
                foreach (var (path, content) in before)
                    if (content != null) File.WriteAllBytes(path, content);
                    else File.Delete(path);
                Reload();
                throw new GameDataUpdateException(ex is IOException or UnauthorizedAccessException ? GameDataUpdateProblem.NoWriteAccess : GameDataUpdateProblem.InvalidFile, ex);
            }
        }

        private void Reload()
        {
            _gameData.Reset();
            _library.ReloadGameData();
        }

        private string VersionOf(string file)
        {
            // the version is at the beginning, the files have several megabytes
            using var reader = new JsonTextReader(new StreamReader(Path.Combine(_folder, file)));
            while (reader.Read())
                if (reader.Depth == 1 && reader.TokenType == JsonToken.PropertyName && (string)reader.Value == "version")
                    return reader.ReadAsString();
            return null;
        }

        /// <summary>
        /// The names are from the internet, so they must not point to another folder.
        /// </summary>
        private static bool IsPlainFileName(string name) => !string.IsNullOrEmpty(name) && Path.GetFileName(name) == name && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                                            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    public enum GameDataUpdateProblem { NoConnection, InvalidFile, NewFormat, NoWriteAccess }

    public sealed class GameDataUpdateException : Exception
    {
        public GameDataUpdateException(GameDataUpdateProblem problem, Exception inner = null) : base(problem.ToString(), inner) => Problem = problem;

        public GameDataUpdateProblem Problem { get; }
    }
}
