using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Nuadha;

internal record CaptureDetails(string Clients, bool Restart)
{
    public static async Task<CaptureDetails> Read(HttpClient http, string address)
    {
        var counts = Optional("clients", root =>
        {
            var clients = root.GetProperty("clients").EnumerateArray();
            var active = clients.Count(c => c.GetProperty("active").GetBoolean());
            var degraded = clients.Count(c => c.GetProperty("degraded").GetBoolean());
            return $"{active} active   {degraded} degraded";
        }, "Client counts unavailable");
        var restart = Optional("restart", root => root.GetProperty("available").GetBoolean()
            && !root.GetProperty("pending").GetBoolean(), false);
        return new(await counts, await restart);

        async Task<T> Optional<T>(string path, Func<JsonElement,T> parse, T fallback)
        {
            try
            {
                using var response = await http.GetAsync(address + "/api/v2/" + path);
                if (!response.IsSuccessStatusCode) return fallback;
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return parse(json.RootElement);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException
                or InvalidOperationException or KeyNotFoundException or IOException)
            {
                return fallback;
            }
        }
    }
}
