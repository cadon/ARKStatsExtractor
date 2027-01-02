using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.Library;
using ARKBreedingStats.species;
using ASB.Application;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ASB.Infrastructure
{
    /// <param name="Mask">Red, green and blue of the mask tell to which color region a pixel belongs. Null: the picture cannot be colored.</param>
    public sealed record SpeciesImage(byte[] Picture, byte[] Mask, int Pose, bool HasNextPose);

    /// <summary>
    /// Pictures of the species the original application uses. They are downloaded when they are needed the first time, but only if the user turned the pictures on.
    /// </summary>
    public sealed class SpeciesImageService
    {
        /// <summary>
        /// Same sources as in the file imagePacks.json of the original application. The first one with a picture is used.
        /// </summary>
        internal static readonly Uri[] Sources =
        {
            new("https://raw.githubusercontent.com/arkutils/species-images/main/images/"),
            new("https://raw.githubusercontent.com/minhquan1313/asb-images-the-ports-of-atlas/main/images/")
        };

        private const string ManifestName = "_manifest.json";
        private static readonly TimeSpan ManifestAge = TimeSpan.FromDays(7);
        private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

        private readonly PreferencesStore _preferences;
        private readonly HttpClient _client;
        private readonly string _folder;
        private readonly ConcurrentDictionary<(string species, string game, Sex sex, int pattern, int pose), Lazy<Task<SpeciesImage>>> _images = new();
        private readonly SemaphoreSlim _downloads = new(4);
        private Lazy<Task<Pack[]>> _packs;
        private DateTime _failedAt;

        private sealed record Pack(Uri Source, string Folder, Dictionary<string, string> Hashes);

        public SpeciesImageService(PreferencesStore preferences) : this(preferences, new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            Path.Combine(preferences.Folder, "images")) { }

        internal SpeciesImageService(PreferencesStore preferences, HttpClient client, string folder)
        {
            _preferences = preferences;
            _client = client;
            _folder = folder;
            _packs = new(LoadPacksAsync);
        }

        public bool IsEnabled => _preferences.Current.ShowSpeciesImages;

        /// <returns>Null if pictures are turned off, not reachable or there is none of this species.</returns>
        public async Task<SpeciesImage> FindAsync(Species species, byte[] colors, Sex sex, string game)
        {
            if (!IsEnabled || string.IsNullOrEmpty(species?.name)) return null;
            if (_failedAt != default && DateTime.UtcNow - _failedAt > RetryAfter)
            {
                _failedAt = default;
                _packs = new(LoadPacksAsync);
                _images.Clear();
            }
            var key = (species.blueprintPath, game, sex, PatternOf(species, colors), _preferences.Current.Poses.GetValueOrDefault(species.blueprintPath));
            return await _images.GetOrAdd(key, k => new(() => LoadAsync(species, k.game, k.sex, k.Item4, k.Item5))).Value.ConfigureAwait(false);
        }

        /// <summary>
        /// Some species have several patterns, the id of a color region selects one.
        /// </summary>
        internal static int PatternOf(Species species, byte[] colors)
        {
            if (species.patterns is not { count: > 0 } patterns) return -1;
            var id = (colors?.ElementAtOrDefault(patterns.selectRegion) ?? 0) % patterns.count;
            return id == 0 ? patterns.count : id;
        }

        /// <summary>
        /// File names without extension, the most specific one first.
        /// </summary>
        internal static IReadOnlyList<string> NamesOf(Species species, string game, Sex sex, int pattern, int pose, bool onlyWithPose = false)
        {
            var mod = string.IsNullOrEmpty(species.Mod?.Id) ? game : species.Mod.Id;
            mod = string.IsNullOrEmpty(mod) ? string.Empty : "_" + mod;
            var sexPart = sex switch { Sex.Female => "_sf", Sex.Male => "_sm", _ => string.Empty };
            var patternPart = pattern >= 0 ? "_p" + pattern : string.Empty;
            var variants = (species.variants ?? Array.Empty<string>()).Select(v => "_va" + v).Append(string.Empty).ToArray();

            var name = species.name;
            var names = new List<string> { name };
            // these variants look nearly like the normal species
            if (name.StartsWith("Aberrant ")) names.Add(name.Replace("Aberrant ", string.Empty));
            if (name.Contains("Brute ")) names.Add(name.Replace("Brute ", string.Empty));
            if (name.Contains("Polar ")) names.Add(name.Replace("Polar Bear", "Dire Bear").Replace("Polar ", string.Empty));

            return (from n in names
                    from v in variants
                    from p in pose > 0 && !onlyWithPose ? new[] { "_v" + pose, string.Empty } : new[] { pose > 0 ? "_v" + pose : string.Empty }
                    from m in new[] { mod + sexPart, mod, sexPart, string.Empty }
                    select n + m + patternPart + p + v).Distinct().ToArray();
        }

        private async Task<SpeciesImage> LoadAsync(Species species, string game, Sex sex, int pattern, int pose)
        {
            try
            {
                foreach (var pack in await _packs.Value.ConfigureAwait(false))
                {
                    var file = NamesOf(species, game, sex, pattern, pose).Select(n => n + ".png").FirstOrDefault(pack.Hashes.ContainsKey);
                    if (file == null || await FileAsync(pack, file).ConfigureAwait(false) is not { } picture) continue;
                    var maskFile = Path.GetFileNameWithoutExtension(file) + "_m.png";
                    var mask = pack.Hashes.ContainsKey(maskFile) ? await FileAsync(pack, maskFile).ConfigureAwait(false) : null;
                    var hasNext = NamesOf(species, game, sex, pattern, pose + 1, true).Any(n => pack.Hashes.ContainsKey(n + ".png"));
                    return new SpeciesImage(picture, mask, pose, hasNext);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or JsonException)
            {
                // the interface shows the colors without a picture, it's tried again later
                _failedAt = DateTime.UtcNow;
            }
            return null;
        }

        private async Task<Pack[]> LoadPacksAsync()
        {
            var packs = new List<Pack>();
            foreach (var (source, i) in Sources.Select((s, i) => (s, i)))
            {
                var folder = Path.Combine(_folder, i.ToString());
                var path = Path.Combine(folder, ManifestName);
                try
                {
                    if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < DateTime.UtcNow - ManifestAge)
                        Write(path, await _client.GetByteArrayAsync(new Uri(source, ManifestName)).ConfigureAwait(false));
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && File.Exists(path))
                {
                    // the list of before is good enough
                }
                catch (Exception ex) when (i > 0 && ex is HttpRequestException or TaskCanceledException)
                {
                    continue; // only the first pack is important
                }
                var files = JObject.Parse(File.ReadAllText(path))["files"] as JObject;
                packs.Add(new Pack(source, folder, files?.Properties().Where(f => IsPlainFileName(f.Name) && f.Value is JObject)
                    .ToDictionary(f => f.Name, f => (string)f.Value["hash"]) ?? new()));
            }
            return packs.ToArray();
        }

        /// <returns>Null if the file isn't the expected one.</returns>
        private async Task<byte[]> FileAsync(Pack pack, string name)
        {
            var path = Path.Combine(pack.Folder, name);
            if (File.Exists(path) && await File.ReadAllBytesAsync(path).ConfigureAwait(false) is { } saved && HasHash(saved, pack.Hashes[name])) return saved;

            await _downloads.WaitAsync().ConfigureAwait(false);
            try
            {
                var content = await _client.GetByteArrayAsync(new Uri(pack.Source, Uri.EscapeDataString(name))).ConfigureAwait(false);
                if (!HasHash(content, pack.Hashes[name])) return null;
                Write(path, content);
                return content;
            }
            finally
            {
                _downloads.Release();
            }
        }

        private static void Write(string path, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, path, true);
        }

        /// <param name="expected">"md5:hash:length"</param>
        private static bool HasHash(byte[] content, string expected) => expected == $"md5:{Convert.ToHexString(MD5.HashData(content)).ToLowerInvariant()}:{content.Length}";

        /// <summary>
        /// The names are from the internet, so they must not point to another folder.
        /// </summary>
        private static bool IsPlainFileName(string name) => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(name) == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
