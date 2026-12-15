using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nuadha;

internal sealed class AppDiagnostics(string? directory = null)
{
    private const int MaximumFileBytes = 512 * 1024;
    private const int ResponseBytesPerSource = 256 * 1024;
    private readonly object fileLock = new();
    private readonly string root = directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha", "diagnostics");

    private string LogPath(string id)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
        return Path.Combine(root, key + ".jsonl");
    }

    internal void Record(AppEntry entry, string diagnosticEvent, string detail, int? pid = null)
    {
        string line = JsonSerializer.Serialize(new
        {
            Time = DateTimeOffset.UtcNow, Pid = pid, Source = "Nuadha", Event = diagnosticEvent,
            Detail = detail.Length > 6000 ? detail[..6000] : detail
        });
        lock (fileLock)
        {
            try
            {
                Directory.CreateDirectory(root);
                var path = LogPath(entry.Id);
                if (File.Exists(path) && new FileInfo(path).Length >= MaximumFileBytes)
                    File.Move(path, path + ".previous", overwrite: true);
                File.AppendAllText(path, line + "\n");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not write companion diagnostics: {0}", error.Message);
            }
        }
    }

    internal void Observe(AppEntry entry, Process process)
    {
        int pid = process.Id;
        Record(entry, "process-started", entry.Name, pid);
        _ = Task.Run(async () =>
        {
            using (process)
            using (var stopReading = new CancellationTokenSource())
            {
                async Task ReadErrors()
                {
                    try
                    {
                        while (await process.StandardError.ReadLineAsync(stopReading.Token) is { } line)
                            if (!string.IsNullOrWhiteSpace(line)) Record(entry, "stderr", line, pid);
                    }
                    catch (OperationCanceledException) when (stopReading.IsCancellationRequested) { }
                }
                try
                {
                    var output = ReadErrors();
                    await process.WaitForExitAsync();
                    stopReading.CancelAfter(TimeSpan.FromSeconds(1));
                    await output;
                    Record(entry, "process-exited", $"Exit code {process.ExitCode}", pid);
                }
                catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Record(entry, "process-trace-failed", error.ToString(), pid);
                }
            }
        });
    }

    internal async Task<string> ReadAsync(AppEntry entry, CancellationToken cancel)
    {
        string managed = await ReadRecentAsync(LogPath(entry.Id), cancel);
        if (!string.Equals(Path.GetFileNameWithoutExtension(entry.Executable), "TuanTimer", StringComparison.OrdinalIgnoreCase))
            return managed;
        string tuan = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TuanTimer", "diagnostics.jsonl");
        return managed + await ReadRecentAsync(tuan, cancel);
    }

    private static async Task<string> ReadRecentAsync(string path, CancellationToken cancel)
    {
        var latest = await ReadTailAsync(path, ResponseBytesPerSource, cancel);
        string text = CompleteLines(latest.Bytes, latest.Truncated);
        int remaining = ResponseBytesPerSource - latest.Bytes.Length;
        if (remaining <= 0) return text;
        var older = await ReadTailAsync(path + ".previous", remaining, cancel);
        return CompleteLines(older.Bytes, older.Truncated) + text;
    }

    private static async Task<(byte[] Bytes, bool Truncated)> ReadTailAsync(
        string path, int limit, CancellationToken cancel)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
            long length = stream.Length;
            int count = (int)Math.Min(length, limit);
            stream.Position = length - count;
            byte[] bytes = new byte[count];
            await stream.ReadExactlyAsync(bytes, cancel);
            return (bytes, length > count);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return ([], false);
        }
    }

    private static string CompleteLines(byte[] bytes, bool truncated)
    {
        int firstBreak = truncated ? Array.IndexOf(bytes, (byte)'\n') : -1;
        if (truncated && firstBreak < 0) return "";
        int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
        int start = firstBreak + 1;
        return Encoding.UTF8.GetString(bytes, start, Math.Max(0, end - start));
    }
}
