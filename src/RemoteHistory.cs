using System.Diagnostics;
using System.IO;
using System.Buffers.Binary;

namespace Nuadha;

internal static class RemoteHistory
{
    internal static async Task RunAsync(Uri viewer, string user, string role, string action, string? file)
    {
        AirgetlamDatabaseExport.FileName(role);
        if (action is not ("Merge" or "Purge" or "Export")) throw new ArgumentException("Unknown operation.");
        if (viewer.IsLoopback || viewer.HostNameType is UriHostNameType.Unknown or UriHostNameType.Basic ||
            viewer.Host.StartsWith('-')) throw new IOException("Select the guest's direct LAN address first.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(user, @"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,63}\z"))
            throw new IOException("Enter the guest SSH account name.");
        var ssh = Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe");
        if (!File.Exists(ssh)) throw new IOException("Install Windows OpenSSH Client in Optional Features.");
        var info = new ProcessStartInfo(ssh) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes",
            "-o", "ForwardAgent=no", "-o", "ConnectTimeout=10", "-l", user, viewer.IdnHost,
            "airgetlam", "history", "remote", viewer.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), role, action })
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("Could not start OpenSSH.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var token = timeout.Token;
        var errors = process.StandardError.ReadToEndAsync(token);
        string? temp = null;
        try
        {
            var output = process.StandardOutput.BaseStream;
            if (action == "Merge")
            {
                using var source = File.OpenRead(file!);
                var drain = output.CopyToAsync(Stream.Null, token);
                await source.CopyToAsync(process.StandardInput.BaseStream, token);
                process.StandardInput.Close();
                await drain;
            }
            else
            {
                process.StandardInput.Close();
                if (action == "Export")
                {
                    var path = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    await using var dest = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    temp = path;
                    await output.CopyToAsync(dest, token);
                }
                else await output.CopyToAsync(Stream.Null, token);
            }
            await process.WaitForExitAsync(token);
            var error = (await errors).Trim();
            if (process.ExitCode != 0) throw new IOException($"Guest maintenance failed. Check SSH access and that Airgetlam 0.1.33 or later is on the guest PATH. {error}");
            if (temp != null)
            {
                var header = new byte[100];
                using (var stream = File.OpenRead(temp)) stream.ReadExactly(header);
                if (!header.AsSpan(0,16).SequenceEqual("SQLite format 3\0"u8) ||
                    BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(68,4)) != (role == "private" ? 1095520329u : 1095520327u))
                    throw new IOException("Unexpected database type from guest.");
                File.Move(temp, file!, true);
            }
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            if (temp != null) File.Delete(temp);
        }
    }
}
