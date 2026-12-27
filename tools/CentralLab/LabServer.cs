using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Runtime.Versioning;

using System.Buffers.Binary;

internal sealed record LabTls(IPAddress Address, X509Certificate2 Certificate,
    string TokenDigestA, string TokenDigestB, string ViewerPasswordHash, DateTime EnrollmentIssuedUtc)
{
    internal const int EnrollmentTtlMinutes = 10;

    internal void Validate()
    {
        byte[] ip = Address.GetAddressBytes();
        if (ip.Length != 4 || !(Address.Equals(IPAddress.Loopback) || ip[0] == 10 ||
            ip[0] == 172 && ip[1] is >= 16 and <= 31 || ip[0] == 192 && ip[1] == 168))
            throw new ArgumentException("Expected a private IPv4 lab address.");
        string[] digests = [TokenDigestA, TokenDigestB];
        if (!Certificate.HasPrivateKey || digests.Distinct().Count() != 2 ||
            digests.Any(s => s is not { Length: 64 } || !s.All(char.IsAsciiHexDigit)) ||
            digests.Any(s => s.Any(c => c is >= 'a' and <= 'f')) ||
            EnrollmentIssuedUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid lab identity configuration.");
        ValidateViewerPasswordHash(ViewerPasswordHash);
    }

    internal static void ValidateViewerPasswordHash(string? hash)
    {
        if (hash is not { Length: 84 })
            throw new ArgumentException("Invalid viewer password hash.");
        byte[] bytes = new byte[61];
        if (!Convert.TryFromBase64String(hash, bytes, out int written) || written != 61 ||
            Convert.ToBase64String(bytes) != hash)
            throw new ArgumentException("Invalid viewer password hash.");
        if (bytes[0] != 1 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1, 4)) != 2 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(5, 4)) != 100000 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(9, 4)) != 16)
            throw new ArgumentException("Invalid viewer password hash.");
    }

    internal bool EnrollmentOpen(DateTime utcNow)
    {
        if (utcNow < EnrollmentIssuedUtc)
            return false;
        TimeSpan elapsed = utcNow - EnrollmentIssuedUtc;
        return elapsed < TimeSpan.FromMinutes(EnrollmentTtlMinutes);
    }
}

internal sealed record LabServer(string Address, int Port, string TokenDigestA, string TokenDigestB,
    string ViewerPasswordHash, DateTime EnrollmentIssuedUtc)
{
    [SupportedOSPlatform("windows")]
    private static byte[] Load(string path) =>
        ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);

    internal static async Task<int> Run(string path)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var config = JsonSerializer.Deserialize<LabServer>(Load(path), Program.WebJson)!;
        if (config.Port is < 1025 or > 65535)
            return 1;
        using var certificate = new X509Certificate2(Load(Path.Combine(directory, "server.pfx.bin")),
            (string?)null, X509KeyStorageFlags.UserKeySet);
        var tls = new LabTls(IPAddress.Parse(config.Address), certificate,
            config.TokenDigestA, config.TokenDigestB, config.ViewerPasswordHash, config.EnrollmentIssuedUtc);
        string db = Path.Combine(directory, "monitor.db");
        await using var host = await LocalHost.StartAsync(db, !File.Exists(db), config.Port, tls: tls);
        Console.WriteLine($"{DateTime.UtcNow:o} server {host.Origin.Port}");
        while (!File.Exists(Path.Combine(directory, "stop")))
            await Task.Delay(500);
        return 0;
    }

    internal static bool IsValidOrigin(Uri origin) =>
        origin.Scheme == "https" && origin.HostNameType == UriHostNameType.IPv4 &&
        origin.Port >= 1025 && origin.AbsolutePath == "/" && origin.Query.Length == 0 &&
        origin.UserInfo.Length == 0 && origin.Fragment.Length == 0;

    internal static HttpClient Client(Uri origin, X509Certificate2 root)
    {
        if (!IsValidOrigin(origin))
            throw new ArgumentException("Expected an HTTPS IPv4 lab origin.");
        var handler = new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false };
        handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { root },
            ApplicationPolicy = { new Oid("1.3.6.1.5.5.7.3.1") },
            RevocationFlag = X509RevocationFlag.ExcludeRoot,
            DisableCertificateDownloads = true
        };
        return new HttpClient(handler) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(4) };
    }
}
