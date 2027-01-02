using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ASB.Application;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ASB.Infrastructure
{
    /// <param name="Page">Page of the release for the user.</param>
    /// <param name="Download">Null if the release has no file this application can check and install.</param>
    /// <param name="Sha256">Checksum of the file in hexadecimal.</param>
    public sealed record AppRelease(Version Version, string Page, string Notes, Uri Download, long Size, string Sha256);

    public enum AppUpdateProblem { NoConnection, InvalidFile, NoWriteAccess }

    public sealed class AppUpdateException : Exception
    {
        public AppUpdateException(AppUpdateProblem problem, Exception inner = null) : base(problem.ToString(), inner) => Problem = problem;

        public AppUpdateProblem Problem { get; }
    }

    /// <summary>
    /// Finds new versions of this application on GitHub and downloads them. Only used if the user asked for it.
    /// </summary>
    public sealed class AppUpdateService
    {
        private const string Repository = "GuilhermeDemoliner/ARKSmartBreeding-ModernUI";
        private const string DownloadFolder = "update";
        internal static readonly Uri Latest = new($"https://api.github.com/repos/{Repository}/releases/latest");
        internal const string DownloadAddress = $"https://github.com/{Repository}/releases/download/";
        private const string ReleaseAddress = $"https://github.com/{Repository}/releases/";
        private const string DigestPrefix = "sha256:";

        private readonly HttpClient _client;
        private readonly string _folder;

        public AppUpdateService(PreferencesStore preferences) : this(preferences, new HttpClient { Timeout = TimeSpan.FromMinutes(10) }) { }

        internal AppUpdateService(PreferencesStore preferences, HttpClient client)
        {
            _folder = Path.Combine(preferences.Folder, DownloadFolder);
            _client = client;
            // GitHub refuses requests without a name
            _client.DefaultRequestHeaders.UserAgent.ParseAdd("ARK-Smart-Breeding-Modern-UI");
        }

        /// <returns>Null if there is no newer version.</returns>
        /// <exception cref="AppUpdateException"/>
        public async Task<AppRelease> FindAsync(Version current, CancellationToken cancellation = default)
        {
            try
            {
                using var response = await _client.GetAsync(Latest, cancellation);
                // nothing is published yet
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                var release = Read(JObject.Parse(await response.Content.ReadAsStringAsync(cancellation)));
                return release.Version > current ? release : null;
            }
            catch (Exception ex) when (IsConnectionProblem(ex, cancellation))
            {
                throw new AppUpdateException(AppUpdateProblem.NoConnection, ex);
            }
            catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException or InvalidCastException)
            {
                throw new AppUpdateException(AppUpdateProblem.InvalidFile, ex);
            }
        }

        private static AppRelease Read(JObject release)
        {
            var version = Version.Parse(((string)release["tag_name"] ?? string.Empty).TrimStart('v', 'V'));
            var file = (release["assets"] as JArray ?? new JArray()).FirstOrDefault(a => IsInstallable((string)a["browser_download_url"], (string)a["digest"]));
            var page = (string)release["html_url"];
            return new AppRelease(version, page?.StartsWith(ReleaseAddress, StringComparison.Ordinal) == true ? page : ReleaseAddress, (string)release["body"],
                file == null ? null : new Uri((string)file["browser_download_url"]), (long?)file?["size"] ?? 0, ((string)file?["digest"])?[DigestPrefix.Length..]);
        }

        /// <summary>
        /// Only files of this project that can be checked after the download.
        /// </summary>
        private static bool IsInstallable(string address, string digest) => address?.StartsWith(DownloadAddress, StringComparison.Ordinal) == true
            && address.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && digest?.StartsWith(DigestPrefix, StringComparison.Ordinal) == true;

        /// <summary>
        /// Downloads and unpacks a new version. The running application is not changed.
        /// </summary>
        /// <param name="program">File name of the application.</param>
        /// <returns>Folder with the new version.</returns>
        /// <exception cref="AppUpdateException"/>
        public async Task<string> DownloadAsync(AppRelease release, string program, IProgress<double> progress = null, CancellationToken cancellation = default)
        {
            ArgumentNullException.ThrowIfNull(release.Download);
            RemoveDownloads();
            var zip = Path.Combine(_folder, "new.zip");
            try
            {
                Directory.CreateDirectory(_folder);
                var checksum = await SaveAsync(release, zip, progress, cancellation);
                if (!string.Equals(checksum, release.Sha256, StringComparison.OrdinalIgnoreCase)) throw new AppUpdateException(AppUpdateProblem.InvalidFile);

                var files = Path.Combine(_folder, "new");
                await Task.Run(() => ZipFile.ExtractToDirectory(zip, files), cancellation);
                File.Delete(zip);
                return Path.GetDirectoryName(Directory.EnumerateFiles(files, program, SearchOption.AllDirectories).FirstOrDefault())
                       ?? throw new AppUpdateException(AppUpdateProblem.InvalidFile);
            }
            catch (Exception ex)
            {
                RemoveDownloads();
                if (IsConnectionProblem(ex, cancellation)) throw new AppUpdateException(AppUpdateProblem.NoConnection, ex);
                if (ex is InvalidDataException) throw new AppUpdateException(AppUpdateProblem.InvalidFile, ex);
                if (ex is IOException or UnauthorizedAccessException) throw new AppUpdateException(AppUpdateProblem.NoWriteAccess, ex);
                throw;
            }
        }

        private async Task<string> SaveAsync(AppRelease release, string path, IProgress<double> progress, CancellationToken cancellation)
        {
            using var response = await _client.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellation);
            await using var target = File.Create(path);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long total = 0;
            while (await source.ReadAsync(buffer, cancellation) is > 0 and var count)
            {
                await target.WriteAsync(buffer.AsMemory(0, count), cancellation);
                hash.AppendData(buffer, 0, count);
                total += count;
                if (release.Size > 0) progress?.Report(Math.Min(1, (double)total / release.Size));
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }

        /// <summary>
        /// Removes the files of the last update.
        /// </summary>
        public void RemoveDownloads()
        {
            try
            {
                if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // still used by the installation that just started this application, they are removed at the next start
            }
        }

        private static bool IsConnectionProblem(Exception ex, CancellationToken cancellation) =>
            ex is HttpRequestException or HttpIOException || ex is TaskCanceledException && !cancellation.IsCancellationRequested;
    }
}
