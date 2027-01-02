using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Loads settings of servers from the internet: a file the administrator of a server published or the current event of the official servers.
    /// </summary>
    public sealed class ServerSettingsDownload
    {
        /// <summary>
        /// The game gets the multipliers of the official servers of Survival Ascended from these files.
        /// </summary>
        public static readonly IReadOnlyList<(string name, Uri address)> OfficialEvents = new[]
        {
            ("Official", new Uri("https://cdn2.arkdedicated.com/asa/dynamicconfig.ini")),
            ("Small Tribes", new Uri("https://cdn2.arkdedicated.com/asa/smalltribes_dynamicconfig.ini")),
            ("Arkpocalypse", new Uri("https://cdn2.arkdedicated.com/asa/arkpocalypse_dynamicconfig.ini"))
        };

        internal const int MaxLength = 1024 * 1024;

        private readonly HttpClient _client;

        public ServerSettingsDownload() : this(new HttpClient { Timeout = TimeSpan.FromSeconds(20) }) { }

        internal ServerSettingsDownload(HttpClient client) => _client = client;

        /// <returns>Null if the text is not the address of a website.</returns>
        public static Uri AddressOf(string text) =>
            Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) ? address : null;

        /// <returns>Content of the file, null if it could not be loaded or is too large for a file with settings.</returns>
        public async Task<string> LoadAsync(Uri address, CancellationToken cancellation = default)
        {
            try
            {
                using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellation);
                if (!response.IsSuccessStatusCode) return null;
                await using var content = await response.Content.ReadAsStreamAsync(cancellation);
                var buffer = new byte[MaxLength + 1];
                var length = await content.ReadAtLeastAsync(buffer, buffer.Length, false, cancellation);
                return length > MaxLength ? null : Encoding.UTF8.GetString(buffer, 0, length);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException || ex is TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                return null;
            }
        }
    }
}
