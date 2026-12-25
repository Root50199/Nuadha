using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nuadha;

internal static class AirgetlamDatabaseExport
{
    internal const string PairingName = "nuadha-airgetlam.local.json";
    private const long SizeLimit = 16L * 1024 * 1024 * 1024;

    private sealed record Pairing(
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("token")] string Token,
        [property: JsonPropertyName("fingerprint")] string Fingerprint);

    internal static string PairingPath(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var user = Path.Combine(SettingsStore.DirectoryPath, PairingName);
        return File.Exists(user) ? user : Path.Combine(AppContext.BaseDirectory, PairingName);
    }

    internal static string FileName(string role) => role switch
    {
        "private" => "me.sqlite",
        "general" => "general.sqlite",
        _ => throw new InvalidDataException("Choose the private or general Airgetlam database.")
    };

    internal static async Task TransferAsync(string pairingPath, string role, Func<long, Stream> destination,
        CancellationToken cancellationToken, bool localOnly = false)
    {
        FileName(role);
        if (!File.Exists(pairingPath))
            throw new FileNotFoundException("Select the Airgetlam pairing file in Nuadha first.");
        var pairing = JsonSerializer.Deserialize<Pairing>(await File.ReadAllTextAsync(pairingPath, cancellationToken))
            ?? throw new InvalidDataException("The Airgetlam pairing file is empty.");
        if (!Uri.TryCreate(pairing.Url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps ||
            address.AbsolutePath != "/" || address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0 ||
            !ValidHex(pairing.Token) || !ValidHex(pairing.Fingerprint))
            throw new InvalidDataException("The Airgetlam pairing file is invalid.");
        if (localOnly && !address.IsLoopback) throw new InvalidDataException("Select a local WSL export pairing file.");
        byte[] fingerprint = Convert.FromHexString(pairing.Fingerprint);
        using var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null && certificate.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
                certificate.NotAfter.ToUniversalTime() > DateTime.UtcNow &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), fingerprint)
        };
        using var client = new HttpClient(handler) { BaseAddress = address, Timeout = Timeout.InfiniteTimeSpan };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/databases/" + role);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", pairing.Token);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Airgetlam could not export its {role} database (HTTP {(int)response.StatusCode}).");
        if (response.Content.Headers.ContentLength is not long length || length < 100 || length > SizeLimit)
            throw new InvalidDataException("Airgetlam returned an invalid snapshot size.");
        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        var header = new byte[100];
        await input.ReadExactlyAsync(header, timeout.Token);
        uint roleId = role == "private" ? 1095520329u : 1095520327u;
        if (!header.AsSpan(0, 16).SequenceEqual("SQLite format 3\0"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(68, 4)) != roleId)
            throw new InvalidDataException("The snapshot has the wrong SQLite storage role.");
        var output = destination(length);
        await output.WriteAsync(header, timeout.Token);
        var buffer = new byte[128 * 1024];
        long remaining = length - header.Length;
        while (remaining > 0)
        {
            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), timeout.Token);
            if (read == 0) throw new EndOfStreamException("The Airgetlam database download ended early.");
            await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            remaining -= read;
        }
    }

    internal static async Task SaveAsync(string pairingPath, string role, string destination, CancellationToken cancellationToken)
    {
        destination = Path.GetFullPath(destination);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".airgetlam-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await TransferAsync(pairingPath, role, _ => file, cancellationToken, localOnly: true);
            File.Move(temporary, destination);
        }
        finally { File.Delete(temporary); }
    }

    private static bool ValidHex(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
