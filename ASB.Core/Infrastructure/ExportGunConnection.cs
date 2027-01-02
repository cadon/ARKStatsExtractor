using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ARKBreedingStats;
using ARKBreedingStats.importExportGun;
using ARKBreedingStats.Library;
using Newtonsoft.Json;

namespace ASB.Infrastructure
{
    public enum ExportGunState
    {
        Off, Connecting, Connected,
        /// <summary>The connection was lost, it is tried again.</summary>
        Reconnecting,
        /// <summary>The same token is used by another program.</summary>
        Replaced,
        Failed
    }

    public abstract record ExportGunMessage;

    /// <param name="Json">Content of a creature file of the mod.</param>
    public sealed record ReceivedCreatureMessage(string Json) : ExportGunMessage;

    /// <param name="Json">Content of a server file of the mod.</param>
    public sealed record ReceivedServerMessage(string Json, string Hash) : ExportGunMessage;

    public sealed record ReceivedStatusMessage(long ArkId, CreatureFlags Flag) : ExportGunMessage;

    /// <summary>
    /// Receives creatures of the mod Export Gun while playing. The mod and this application use the same token on the server of the original project.
    /// See https://github.com/coldino/ASB-export-server/blob/main/docs/API.md
    /// </summary>
    public sealed class ExportGunConnection : IDisposable
    {
        public const string ModPage = "https://www.curseforge.com/ark-survival-ascended/mods/ark-smart-breeding-export-gun";
        internal const string Api = "https://export.arkbreeder.com/api/v1/";

        private const int MaxTries = 4;
        private const int MaxMessageLength = 1_000_000;
        // only characters that can't be confused
        private const string TokenCharacters = "123456789abcdefghkmnpqrstuvwxyz";
        private const int TokenLength = 14;

        private readonly HttpClient _client;
        private readonly Func<int, TimeSpan> _delay;
        private CancellationTokenSource _stop;

        // the connection stays open, so there is no timeout for the client
        public ExportGunConnection() : this(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, failed => TimeSpan.FromSeconds(5 * (1 << failed))) { }

        internal ExportGunConnection(HttpClient client, Func<int, TimeSpan> delay)
        {
            _client = client;
            _delay = delay;
        }

        public event Action Changed;

        public ExportGunState State { get; private set; }

        /// <summary>
        /// Message of the server if the connection failed, in English.
        /// </summary>
        public string Problem { get; private set; }

        public bool IsActive => State is ExportGunState.Connecting or ExportGunState.Connected or ExportGunState.Reconnecting;

        /// <summary>
        /// Handles a message. For a creature the result is the name that is set in the game, null to keep it.
        /// </summary>
        public Func<ExportGunMessage, string> Received { get; set; }

        /// <summary>
        /// Listens until <see cref="Stop"/> is called or the connection fails. Messages are handled in the synchronization context of the caller.
        /// </summary>
        public async Task ListenAsync(string token)
        {
            Stop();
            if (!IsToken(token)) throw new ArgumentException("The token is not valid.", nameof(token));
            var stop = _stop = new CancellationTokenSource();
            var failed = 0;
            Set(ExportGunState.Connecting);
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    using var response = await _client.GetAsync($"{Api}listen/{token}", HttpCompletionOption.ResponseHeadersRead, stop.Token);
                    if (!response.IsSuccessStatusCode)
                    {
                        Fail(await ProblemOf(response, stop.Token), stop);
                        return;
                    }
                    failed = 0;
                    Set(ExportGunState.Connected);
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(stop.Token));
                    if (!await ReadAsync(reader, token, stop.Token))
                    {
                        Fail(null, stop, ExportGunState.Replaced);
                        return;
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
                {
                    if (failed >= MaxTries)
                    {
                        Fail(ex.Message, stop);
                        return;
                    }
                }

                // it was stopped while the last message was handled
                if (stop.IsCancellationRequested) return;
                Set(ExportGunState.Reconnecting);
                try { await Task.Delay(_delay(++failed), stop.Token); }
                catch (OperationCanceledException) { return; }
            }
        }

        public void Stop()
        {
            _stop?.Cancel();
            _stop = null;
            if (State != ExportGunState.Off) Set(ExportGunState.Off);
        }

        /// <returns>False if the token is used by another program, true if the connection ended.</returns>
        private async Task<bool> ReadAsync(StreamReader reader, string token, CancellationToken stop)
        {
            while (await reader.ReadLineAsync(stop) is { } line)
            {
                // lines that were already received are read without checking it
                stop.ThrowIfCancellationRequested();
                if (!line.StartsWith("event: ", StringComparison.Ordinal)) continue;
                var parts = line["event: ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                switch (parts)
                {
                    case ["replaced"]: return false;
                    case ["closing"]: return true;
                    case ["export"]:
                        var (creature, id) = await ReadDataAsync(reader, stop);
                        if (creature != null && Received?.Invoke(new ReceivedCreatureMessage(creature)) is { Length: > 0 } name && !string.IsNullOrEmpty(id)) await SendNameAsync(token, id, name, stop);
                        break;
                    case ["server", var hash]:
                        var (server, _) = await ReadDataAsync(reader, stop);
                        if (server != null) Received?.Invoke(new ReceivedServerMessage(server, hash));
                        break;
                    case ["neuter" or "dead", var first, var second] when int.TryParse(first, out var id1) && int.TryParse(second, out var id2):
                        Received?.Invoke(new ReceivedStatusMessage(Utils.ConvertArkIdsToLongArkId(id1, id2), parts[0] == "dead" ? CreatureFlags.Dead : CreatureFlags.Neutered));
                        break;
                }
            }
            return true;
        }

        /// <summary>
        /// The lines of an event until the empty line at its end.
        /// </summary>
        private static async Task<(string data, string id)> ReadDataAsync(StreamReader reader, CancellationToken stop)
        {
            string data = null, id = null;
            while (await reader.ReadLineAsync(stop) is { Length: > 0 } line)
            {
                if (line.StartsWith("data:", StringComparison.Ordinal)) data = line["data:".Length..].Trim();
                else if (line.StartsWith("id:", StringComparison.Ordinal)) id = line["id:".Length..].Trim();
            }
            return (data?.Length <= MaxMessageLength ? data : null, id);
        }

        /// <summary>
        /// The mod gives this name to the creature in the game. If it doesn't work, the creature was still received.
        /// </summary>
        private async Task SendNameAsync(string token, string id, string name, CancellationToken stop)
        {
            try
            {
                using var content = new StringContent(JsonConvert.SerializeObject(new { generatedName = name }), Encoding.UTF8, "application/json");
                using var response = await _client.PostAsync($"{Api}respond/{token}/{Uri.EscapeDataString(id)}", content, stop);
            }
            catch (HttpRequestException) { /* see above */ }
        }

        /// <summary>
        /// Sends an invented creature to the server, like the mod does, to check the connection.
        /// </summary>
        /// <returns>False if it was not sent.</returns>
        public async Task<bool> SendTestAsync(string token, Creature creature)
        {
            if (!IsToken(token)) return false;
            try
            {
                using var content = new StringContent(JsonConvert.SerializeObject(ImportExportGun.ConvertCreatureToExportGunFile(creature, out _)), Encoding.UTF8, "application/json");
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                using var response = await _client.PutAsync($"{Api}export/{token}", content, limit.Token);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                return false;
            }
        }

        /// <summary>
        /// Same format as in the original application: groups of four characters, the last one is a check digit.
        /// </summary>
        public static string CreateToken()
        {
            var token = new StringBuilder();
            var sum = 0;
            for (var i = 0; i < TokenLength - 1; i++)
            {
                if ((i + 1) % 5 == 0)
                {
                    token.Append('-');
                    continue;
                }
                var character = TokenCharacters[RandomNumberGenerator.GetInt32(TokenCharacters.Length)];
                token.Append(character);
                sum += character;
            }
            return token.Append((sum % 15 + 1).ToString("x")).ToString();
        }

        public static bool IsToken(string token) => token?.Length == TokenLength && token.All(c => c is '-' or >= '0' and <= '9' or >= 'a' and <= 'z');

        private static async Task<string> ProblemOf(HttpResponseMessage response, CancellationToken stop)
        {
            var text = await response.Content.ReadAsStringAsync(stop);
            try
            {
                text = Newtonsoft.Json.Linq.JObject.Parse(text).SelectToken("error.message")?.ToString();
            }
            catch (JsonException)
            {
                text = null;
            }
            return $"{(int)response.StatusCode} {text ?? response.ReasonPhrase}";
        }

        private void Fail(string problem, CancellationTokenSource stop, ExportGunState state = ExportGunState.Failed)
        {
            if (stop.IsCancellationRequested) return;
            Problem = problem;
            Set(state);
        }

        private void Set(ExportGunState state)
        {
            State = state;
            if (state != ExportGunState.Failed) Problem = null;
            Changed?.Invoke();
        }

        public void Dispose()
        {
            _stop?.Cancel();
            _client.Dispose();
        }
    }
}
