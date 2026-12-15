using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

bool export = args.Length == 4 && args[1] == "database-export" && args[2] is "private" or "general";
if (!export && (args.Length is < 2 or > 3 || args[1] is not ("list" or "start" or "stop" or "restart" or "logs" or "source" or "tuan-corrections" or "tuan-settings") ||
    (args[1] == "source" ? args.Length == 3 && args[2] is not ("wsl" or "production" or "default") :
     args[1] is "list" or "tuan-corrections" or "tuan-settings" ? args.Length != 2 : args.Length != 3 || !Guid.TryParse(args[2], out _))))
{
    Console.Error.WriteLine("Usage: Nuadha.Client <credential-file> list|start|stop|restart|logs|tuan-corrections|tuan-settings [application-id]");
    Console.Error.WriteLine("       Nuadha.Client <credential-file> source [wsl|production|default]");
    Console.Error.WriteLine("       Nuadha.Client <credential-file> database-export <private|general> <new-file>");
    return 2;
}

try
{
    var credentials = JsonSerializer.Deserialize<Credentials>(await File.ReadAllTextAsync(args[0]))
        ?? throw new InvalidDataException("Credential file is empty.");
    if (!Uri.TryCreate(credentials.Address, UriKind.Absolute, out var address) ||
        address.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(address.UserInfo) ||
        address.AbsolutePath != "/" || !string.IsNullOrEmpty(address.Query) || !string.IsNullOrEmpty(address.Fragment) ||
        credentials.Token is null || credentials.Token.Length != 64 || !credentials.Token.All(Uri.IsHexDigit) ||
        credentials.Fingerprint is null || credentials.Fingerprint.Length != 64 || !credentials.Fingerprint.All(Uri.IsHexDigit))
        throw new InvalidDataException("Credential file contains an invalid HTTPS address, token, or certificate fingerprint.");
    byte[] expected = Convert.FromHexString(credentials.Fingerprint);
    using var handler = new HttpClientHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            certificate is not null && certificate.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
            certificate.NotAfter.ToUniversalTime() > DateTime.UtcNow &&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), expected)
    };
    using var client = new HttpClient(handler) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(export ? 300 : args[1] == "source" ? 75 : 30) };
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credentials.Token);
    if (export)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var download = await client.GetAsync("/v1/airgetlam/databases/" + args[2],
            HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        download.EnsureSuccessStatusCode();
        string destination = Path.GetFullPath(args[3]);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".airgetlam-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await download.Content.CopyToAsync(output, timeout.Token);
                if (download.Content.Headers.ContentLength is not long size || output.Length != size)
                    throw new InvalidDataException("The SQLite snapshot download was incomplete.");
            }
            File.Move(temporary, destination);
        }
        finally { File.Delete(temporary); }
        Console.WriteLine($"Saved Airgetlam {args[2]} database.");
        return 0;
    }
    using var response = args[1] switch
    {
        "source" when args.Length == 2 => await client.GetAsync("/v1/airgetlam/source"),
        "source" => await client.PostAsync("/v1/airgetlam/source/" + args[2], null),
        "list" => await client.GetAsync("/v1/apps"),
        "logs" => await client.GetAsync($"/v1/apps/{args[2]}/logs"),
        "tuan-corrections" => await client.GetAsync("/v1/logs/tuan-context-corrections"),
        "tuan-settings" => await client.GetAsync("/v1/settings/tuan"),
        _ => await client.PostAsync($"/v1/apps/{args[2]}/{args[1]}", null)
    };
    string body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        Console.Error.WriteLine($"Nuadha returned HTTP {(int)response.StatusCode}: {body}");
        return 1;
    }
    if (args[1] is "tuan-corrections" or "logs")
    {
        if (response.Headers.Contains("X-Nuadha-Log-Truncated"))
            Console.Error.WriteLine("Showing the most recent 2 MiB of Tuan corrections.");
        Console.Write(body);
        return 0;
    }
    using var json = JsonDocument.Parse(body);
    Console.WriteLine(JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or HttpRequestException or TaskCanceledException)
{
    Console.Error.WriteLine("Nuadha request failed: " + ex.Message);
    return 1;
}

internal sealed record Credentials(
    [property: JsonPropertyName("address")] string? Address,
    [property: JsonPropertyName("certificate_sha256")] string? Fingerprint,
    [property: JsonPropertyName("token")] string? Token);
