using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace ASB.Core.Tests.Application
{
    /// <summary>
    /// Smallest server the client can download files from, only reachable on this computer.
    /// </summary>
    internal sealed class FtpServer : IDisposable
    {
        public const string User = "mock-user";
        public const string Password = "MOCK_PASSWORD";

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FtpServer()
        {
            _listener.Start();
            _ = AcceptAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>
        /// Path, time of the last change and content.
        /// </summary>
        public Dictionary<string, (DateTime modified, byte[] content)> Files { get; } = new();

        /// <summary>
        /// Null: the connection cannot be encrypted.
        /// </summary>
        public X509Certificate2 Certificate { get; private set; }

        public List<string> Commands { get; } = new();

        public void UseSelfSignedCertificate()
        {
            using var key = RSA.Create(2048);
            using var certificate = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
            Certificate = X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null);
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    _ = ServeAsync(client);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* stopped */ }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using var _ = client;
            Stream stream = client.GetStream();
            TcpListener data = null;
            var user = string.Empty;
            var encryptData = false;
            try
            {
                await SendAsync("220 ready");
                while (await ReadLineAsync() is { } line)
                {
                    var command = line.Split(' ')[0].ToUpperInvariant();
                    var argument = line.Length > command.Length ? line[(command.Length + 1)..] : string.Empty;
                    lock (Commands) Commands.Add(command);
                    switch (command)
                    {
                        case "AUTH" when Certificate != null:
                            await SendAsync("234 ok");
                            var encrypted = new SslStream(stream);
                            await encrypted.AuthenticateAsServerAsync(Certificate);
                            stream = encrypted;
                            break;
                        case "PBSZ": await SendAsync("200 ok"); break;
                        case "PROT": encryptData = argument == "P"; await SendAsync("200 ok"); break;
                        case "USER": user = argument; await SendAsync("331 password"); break;
                        case "PASS": await SendAsync(user == User && argument == Password ? "230 ok" : "530 wrong login"); break;
                        case "SYST": await SendAsync("215 UNIX Type: L8"); break;
                        case "FEAT": await SendAsync("211-Features:\r\n SIZE\r\n EPSV\r\n MLSD\r\n211 End"); break;
                        case "PWD": await SendAsync("257 \"/\""); break;
                        case "TYPE" or "CWD" or "OPTS" or "NOOP": await SendAsync("200 ok"); break;
                        case "SIZE": await SendAsync(Files.TryGetValue(argument, out var f) ? "213 " + f.content.Length : "550 not found"); break;
                        case "EPSV":
                            data = new TcpListener(IPAddress.Loopback, 0);
                            data.Start();
                            await SendAsync($"229 Entering Extended Passive Mode (|||{((IPEndPoint)data.LocalEndpoint).Port}|)");
                            break;
                        case "MLSD":
                            await TransferAsync(Encoding.UTF8.GetBytes(string.Concat(Files.Select(x => $"type=file;size={x.Value.content.Length};modify={x.Value.modified:yyyyMMddHHmmss}; {x.Key.Split('/').Last()}\r\n"))));
                            break;
                        case "RETR" when Files.TryGetValue(argument, out var file): await TransferAsync(file.content); break;
                        case "RETR": await SendAsync("550 not found"); break;
                        case "QUIT": await SendAsync("221 bye"); return;
                        default: await SendAsync("502 not supported"); break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or System.Security.Authentication.AuthenticationException) { /* the client left */ }
            finally { data?.Stop(); }

            Task SendAsync(string text) => stream.WriteAsync(Encoding.UTF8.GetBytes(text + "\r\n")).AsTask();

            async Task<string> ReadLineAsync()
            {
                var line = new List<byte>();
                var next = new byte[1];
                while (await stream.ReadAsync(next) > 0)
                {
                    if (next[0] == '\n') return Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');
                    line.Add(next[0]);
                }
                return null;
            }

            async Task TransferAsync(byte[] content)
            {
                await SendAsync("150 opening");
                using (var connection = await data.AcceptTcpClientAsync())
                {
                    Stream target = connection.GetStream();
                    if (encryptData)
                    {
                        var encrypted = new SslStream(target);
                        await encrypted.AuthenticateAsServerAsync(Certificate);
                        target = encrypted;
                    }
                    await target.WriteAsync(content);
                    if (target is SslStream ssl) await ssl.ShutdownAsync();
                }
                data.Stop();
                await SendAsync("226 done");
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            Certificate?.Dispose();
        }
    }
}
