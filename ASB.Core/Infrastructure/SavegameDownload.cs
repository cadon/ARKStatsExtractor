using System;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ASB.Application;
using FluentFTP;
using FluentFTP.Exceptions;

namespace ASB.Infrastructure
{
    public enum SavegameDownloadProblem { InvalidAddress, NoConnection, WrongLogin, UnknownCertificate, FileNotFound, NoWriteAccess }

    public sealed class SavegameDownloadException : Exception
    {
        public SavegameDownloadException(SavegameDownloadProblem problem, Exception inner = null, string certificate = null) : base(inner?.Message ?? problem.ToString(), inner)
        {
            Problem = problem;
            Certificate = certificate;
        }

        public SavegameDownloadProblem Problem { get; }

        /// <summary>
        /// Fingerprint of the certificate the user has to confirm.
        /// </summary>
        public string Certificate { get; }
    }

    /// <summary>
    /// Downloads the savegame of a server with FTP.
    /// </summary>
    public sealed class SavegameDownload
    {
        private const int ImplicitEncryptionPort = 990;
        private const int Timeout = 20000;

        /// <returns>Null if the text is not the address of a file on a FTP server.</returns>
        public static Uri AddressOf(string text) =>
            Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var address) && address.Scheme is "ftp" or "ftps" && !string.IsNullOrEmpty(address.Host) && string.IsNullOrEmpty(address.UserInfo)
            && !address.AbsolutePath.EndsWith('/') ? address : null;

        /// <param name="progress">0 to 1</param>
        /// <returns>Path of a temporary file, the caller has to delete it.</returns>
        /// <exception cref="SavegameDownloadException"/>
        public Task<string> DownloadAsync(SavegameServer server, string password, IProgress<double> progress = null, CancellationToken cancellation = default) =>
            // the client blocks its thread when it's closed, that must not be the one of the user interface
            Task.Run(() => LoadAsync(server, password, progress, cancellation), cancellation);

        private static async Task<string> LoadAsync(SavegameServer server, string password, IProgress<double> progress, CancellationToken cancellation)
        {
            var address = AddressOf(server.Address) ?? throw new SavegameDownloadException(SavegameDownloadProblem.InvalidAddress);
            string unknownCertificate = null;
            string target = null;
            using var client = new AsyncFtpClient(address.Host, server.User ?? string.Empty, password ?? string.Empty, address.IsDefaultPort ? 0 : address.Port, new FtpConfig
            {
                // without the encryption the user asked for there must be no connection
                EncryptionMode = address.Scheme == "ftp" ? FtpEncryptionMode.None : address.Port == ImplicitEncryptionPort ? FtpEncryptionMode.Implicit : FtpEncryptionMode.Explicit,
                ConnectTimeout = Timeout, ReadTimeout = Timeout, DataConnectionConnectTimeout = Timeout, DataConnectionReadTimeout = Timeout
            });
            client.ValidateCertificate += (_, e) =>
            {
                var fingerprint = Convert.ToHexString(SHA256.HashData(e.Certificate.GetRawCertData()));
                e.Accept = e.PolicyErrors == SslPolicyErrors.None || fingerprint == server.TrustedCertificate;
                if (!e.Accept) unknownCertificate = fingerprint;
            };
            try
            {
                await client.Connect(cancellation);
                var path = await FindAsync(client, Uri.UnescapeDataString(address.AbsolutePath), cancellation) ?? throw new SavegameDownloadException(SavegameDownloadProblem.FileNotFound);
                // the name is given by the server, so only its known endings are used
                target = Path.Combine(Path.GetTempPath(), "asb-" + Guid.NewGuid().ToString("N") + (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? ".gz" : ".ark"));
                var status = await client.DownloadFile(target, path, FtpLocalExists.Overwrite, FtpVerify.None,
                    progress == null ? null : new Progress<FtpProgress>(p => progress.Report(Math.Clamp(p.Progress / 100, 0, 1))), cancellation);
                if (status != FtpStatus.Success) throw new SavegameDownloadException(SavegameDownloadProblem.NoConnection);
                return target;
            }
            catch (Exception ex)
            {
                if (target != null) File.Delete(target);
                throw ex switch
                {
                    SavegameDownloadException or OperationCanceledException when cancellation.IsCancellationRequested || ex is SavegameDownloadException => ex,
                    _ when unknownCertificate != null => new SavegameDownloadException(SavegameDownloadProblem.UnknownCertificate, ex, unknownCertificate),
                    FtpAuthenticationException => new SavegameDownloadException(SavegameDownloadProblem.WrongLogin, ex),
                    FtpMissingObjectException or FtpCommandException { CompletionCode: "550" } => new SavegameDownloadException(SavegameDownloadProblem.FileNotFound, ex),
                    UnauthorizedAccessException => new SavegameDownloadException(SavegameDownloadProblem.NoWriteAccess, ex),
                    FtpException or IOException or SocketException or TimeoutException or AuthenticationException or OperationCanceledException => new SavegameDownloadException(SavegameDownloadProblem.NoConnection, ex),
                    _ => ex
                };
            }
        }

        /// <summary>
        /// The newest file if the name has a "*", because the names of backups contain the time.
        /// </summary>
        private static async Task<string> FindAsync(AsyncFtpClient client, string path, CancellationToken cancellation)
        {
            var separator = path.LastIndexOf('/');
            var (folder, name) = (path[..(separator + 1)], path[(separator + 1)..]);
            if (!name.Contains('*')) return path;
            var files = await client.GetListing(folder, cancellation);
            return files.Where(f => f.Type == FtpObjectType.File && FileSystemName.MatchesSimpleExpression(name, f.Name)).MaxBy(f => f.Modified)?.FullName;
        }
    }
}
