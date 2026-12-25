using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Nuadha;

internal sealed class ControlApi : IAsyncDisposable
{
    private readonly WebApplication application;
    private readonly X509Certificate2 certificate;

    private ControlApi(WebApplication application, X509Certificate2 certificate)
    {
        this.application = application;
        this.certificate = certificate;
    }

    internal string Fingerprint => Convert.ToHexString(SHA256.HashData(certificate.RawData));

    internal static async Task<ControlApi> StartAsync(AppManager manager, Settings settings, X509Certificate2 certificate)
    {
        try
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(ControlApi).Assembly.FullName,
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            builder.WebHost.ConfigureKestrel(server =>
            {
                server.Limits.MaxRequestBodySize = 0;
                server.ListenAnyIP(settings.Port, endpoint => endpoint.UseHttps(certificate));
            });
            var app = builder.Build();
            byte[] expected = Encoding.ASCII.GetBytes("Bearer " + settings.Token);
            app.Use(async (context, next) =>
            {
                byte[] supplied = Encoding.ASCII.GetBytes(context.Request.Headers.Authorization.ToString());
                if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
                context.Response.Headers.CacheControl = "no-store";
                await next(context);
            });
            app.MapGet("/v1/apps", () => Results.Json(manager.Statuses()));
            app.MapGet("/v1/airgetlam/source", () => Results.Json(manager.Selection));
            app.MapPost("/v1/airgetlam/source/{source}", async (string source) =>
            {
                try { return Results.Json(await manager.SelectSourceAsync(source)); }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or
                    System.Net.Http.HttpRequestException or TaskCanceledException or JsonException)
                {
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
                }
            });
            app.MapGet("/v1/airgetlam/databases/{role}", async (string role, HttpContext context) =>
            {
                if (role is not ("private" or "general"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                try
                {
                    await AirgetlamDatabaseExport.TransferAsync(
                        AirgetlamDatabaseExport.PairingPath(settings.AirgetlamExportPairing), role, length =>
                        {
                            context.Response.ContentType = "application/vnd.sqlite3";
                            context.Response.ContentLength = length;
                            context.Response.Headers.ContentDisposition =
                                $"attachment; filename=\"{AirgetlamDatabaseExport.FileName(role)}\"";
                            return context.Response.Body;
                        }, context.RequestAborted);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                    System.Net.Http.HttpRequestException or OperationCanceledException)
                {
                    if (context.Response.HasStarted) context.Abort();
                    else
                    {
                        context.Response.Clear();
                        context.Response.Headers.CacheControl = "no-store";
                        context.Response.StatusCode = StatusCodes.Status409Conflict;
                        await context.Response.WriteAsync("Airgetlam export failed. Check the pairing file and export listener.");
                    }
                }
            });
            app.MapGet("/v1/apps/{id}/logs", async (string id, HttpContext context) =>
            {
                var entry = manager.Entries().FirstOrDefault(app => app.Id == id);
                if (entry is null) return Results.NotFound();
                try
                {
                    return Results.Text(await manager.Diagnostics.ReadAsync(entry, context.RequestAborted),
                        "application/x-ndjson", Encoding.UTF8);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return Results.Problem("Could not read companion diagnostics.", statusCode: StatusCodes.Status409Conflict);
                }
            });
            app.MapGet("/v1/logs/tuan-context-corrections", async (HttpContext context) =>
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TuanTimer", "context-corrections.jsonl");
                try
                {
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
                    const int maxBytes = 2 * 1024 * 1024;
                    long length = stream.Length;
                    int size = (int)Math.Min(length, maxBytes);
                    stream.Position = length - size;
                    byte[] bytes = new byte[size];
                    await stream.ReadExactlyAsync(bytes, context.RequestAborted);

                    int start = length > size ? Array.IndexOf(bytes, (byte)'\n') + 1 : 0;
                    int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
                    if (length > size)
                        context.Response.Headers["X-Nuadha-Log-Truncated"] = "true";
                    return Results.Text(Encoding.UTF8.GetString(bytes, start, Math.Max(0, end - start)),
                        "application/x-ndjson", Encoding.UTF8);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    return Results.NotFound();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Results.Problem("Could not read Tuan's correction log.", statusCode: StatusCodes.Status409Conflict);
                }
            });
            app.MapGet("/v1/settings/tuan", async (HttpContext context) =>
            {
                var tuan = manager.Entries().FirstOrDefault(entry =>
                    string.Equals(Path.GetFileName(entry.Executable), "TuanTimer.exe", StringComparison.OrdinalIgnoreCase));
                string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TuanTimer", "settings.json");
                string? portable = tuan is null ? null : Path.Combine(Path.GetDirectoryName(tuan.Executable)!, "settings.json");
                string path = portable != null && File.Exists(portable) ? portable : local;
                try
                {
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
                    if (stream.Length > 2 * 1024 * 1024)
                        return Results.Problem("Tuan settings exceed 2 MiB.", statusCode: StatusCodes.Status409Conflict);
                    using var settingsJson = await JsonDocument.ParseAsync(stream, cancellationToken: context.RequestAborted);
                    if (settingsJson.RootElement.ValueKind != JsonValueKind.Object)
                        return Results.Problem("Tuan settings must be a JSON object.", statusCode: StatusCodes.Status409Conflict);
                    return Results.Json(settingsJson.RootElement.Clone());
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    return Results.NotFound();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    return Results.Problem("Could not read Tuan's settings.", statusCode: StatusCodes.Status409Conflict);
                }
            });
            app.MapPost("/v1/apps/{id}/{action}", async (string id, string action) =>
            {
                try { return Results.Json(await manager.ControlAsync(id, action)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
                {
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
                }
            });
            await app.StartAsync();
            return new ControlApi(app, certificate);
        }
        catch
        {
            certificate.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await application.StopAsync();
        await application.DisposeAsync();
        certificate.Dispose();
    }
}
