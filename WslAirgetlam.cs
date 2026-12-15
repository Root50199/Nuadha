using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace Nuadha;

internal sealed record AirgetlamProfile(string Catalog = "", string Opcodes = "",
    string PrivateSeed = "", string GeneralSeed = "", bool ResumeCapture = true)
{
    internal string[] Sources(GameDataSettings data)
    {
        string catalog = string.IsNullOrWhiteSpace(Catalog)
            ? string.IsNullOrWhiteSpace(data.DumpRoot) ? data.DumpLocation : data.DumpRoot
            : Catalog;
        if (string.IsNullOrWhiteSpace(catalog))
            throw new InvalidOperationException("Select a game dump or compiled catalog in Airgetlam settings.");
        return [Local(catalog, true), Local(Opcodes), Local(PrivateSeed), Local(GeneralSeed)];
    }

    private static string Local(string path, bool allowDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return "-";
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path.Contains('\n') || path.Contains('\r'))
            throw new InvalidOperationException("Choose a local Windows drive path.");
        path = Path.GetFullPath(path);
        if (!File.Exists(path) && !(allowDirectory && Directory.Exists(path)))
            throw new IOException($"Source not found: {path}");
        return path;
    }
}

// This is a guest service. Never send it through Windows executable management.
internal static class WslAirgetlam
{
    internal const string Id = "f6d122980885441c96afe1f8c906ab98";
    internal const string Viewer = "http://127.0.0.1:18317/";
    internal static readonly AppEntry Entry = new(Id, "Airgetlam (WSL 2)", "Debian · 127.0.0.1:18317", "");
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { BaseAddress = new Uri(Viewer), Timeout = TimeSpan.FromSeconds(5) };

    internal static async Task<AppStatus> StatusAsync()
    {
        try
        {
            using var api = JsonDocument.Parse(await Http.GetStringAsync("api/v2/").ConfigureAwait(false));
            if (api.RootElement.TryGetProperty("capture", out var capture) && capture.GetString() == "/api/v2/capture")
                return new(Id, Entry.Name, "running", [], null);
            return new(Id, Entry.Name, "unknown", [], "Unexpected service on port 18317.");
        }
        catch (HttpRequestException e) when (e.InnerException is System.Net.Sockets.SocketException
               { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused })
        { return new(Id, Entry.Name, "stopped", [], null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        { return new(Id, Entry.Name, "unknown", [], e.Message); }
    }

    // The script is fixed. Windows paths are positional arguments, never shell source.
    private const string Guest = """
        set -euo pipefail
        die() { echo "$*" >&2; exit 1; }
        [[ $(uname -r) == *microsoft-standard-WSL2* ]] || die 'Debian must run in WSL 2.'
        export HOME=/root
        umask 077
        cd /opt/airgetlam
        app=$PWD/airgetlam
        [[ -x $app ]] || die 'Install the Linux binary in /opt/airgetlam first.'
        root=/var/lib/nuadha-airgetlam
        mkdir -p "$root"
        pid=
        for p in /proc/[0-9]*/exe; do
            [[ $(readlink "$p" || true) == "$app" ]] || continue
            dir=${p%/exe}
            mapfile -d '' -t argv < "$dir/cmdline" || continue
            [[ ${argv[1]-} == serve ]] || continue
            [[ " ${argv[*]} " == *" -port 18317 "* && " ${argv[*]} " == *" -bind 127.0.0.1 "* && -z $pid ]] ||
              die 'Another Airgetlam viewer is running in Debian.'
            pid=${dir##*/}
        done
        if [[ $1 == stop ]]; then
            [[ -n $pid ]] || exit 0
            [[ $(readlink "/proc/$pid/exe") == "$app" ]] || die 'Viewer process changed.'
            kill -INT "$pid"
            for i in {1..150}; do
                [[ -d /proc/$pid ]] || exit 0
                sleep .1
            done
            die 'Viewer did not exit gracefully.'
        fi
        if [[ $1 == prepare ]]; then
            stage=$(mktemp -d "$root/stage.XXXXXXXX")
            trap 'rm -f "$stage/catalog.json" "$stage/ops.txt" "$stage/me.sqlite" "$stage/general.sqlite"; rmdir "$stage"' EXIT
            [[ -f /usr/share/zoneinfo/America/Los_Angeles ]] || die 'Game-server time zone unavailable in Debian.'
            src=$(wslpath -u "$2")
            if [[ -d $src ]]; then
                "$app" compile-data -data "$src" > "$stage/catalog.json"
            else
                cp -- "$src" "$stage/catalog.json"
            fi
            [[ -s $stage/catalog.json ]] || die 'Empty game catalog.'
            if [[ $3 != - ]]; then
                cp -- "$(wslpath -u "$3")" "$stage/ops.txt"
                [[ -s $stage/ops.txt && $(stat -c %s "$stage/ops.txt") -le 1048576 ]] || die 'Invalid opcode file size.'
            fi
            seed() {
                [[ $1 != - && ! -e $root/$2 ]] || return 0
                local source
                source=$(wslpath -u "$1")
                [[ ! -e $source-wal && ! -e $source-journal ]] || die 'Use a closed SQLite snapshot.'
                cp -- "$source" "$stage/$2"
                [[ $(head -c 15 "$stage/$2") == 'SQLite format 3' &&
                   $(od --endian=big -An -tu4 -j68 -N4 "$stage/$2" | tr -d ' ') == "$3" ]] || die "Wrong database type for $2."
            }
            seed "$4" me.sqlite 1095520329
            seed "$5" general.sqlite 1095520327
            for db in me.sqlite general.sqlite; do
                if [[ -e $stage/$db ]]; then ln "$stage/$db" "$root/$db"; fi
            done
            mv -f "$stage/catalog.json" "$root/catalog.json"
            if [[ -e $stage/ops.txt ]]; then mv -f "$stage/ops.txt" "$root/ops.txt"; fi
            exit 0
        fi
        [[ $1 == launch && -z $pid ]] || die 'The WSL viewer is already running.'
        data="$root/catalog.json"
        if [[ $3 != - ]]; then
            data=$(wslpath -u "$3")
            [[ -d $data ]] || die 'The game dump directory is no longer available.'
        fi
        args=(serve -bind 127.0.0.1 -port 18317 -api-port 0 -database "$root/me.sqlite" -general-database "$root/general.sqlite" -data "$data")
        args+=(-auction-timezone America/Los_Angeles)
        if [[ $2 == ops ]]; then args+=(-ops "$root/ops.txt"); fi
        exec "$app" "${args[@]}" >"$root/viewer.log" 2>&1
        """;

    internal static ProcessStartInfo Command(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsl.exe"))
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true };
        foreach (string part in new[] { "-d", "Debian", "-u", "root", "--exec", "/bin/bash", "-c",
                     Guest.Replace("\r", ""), "nuadha" }.Concat(args))
            info.ArgumentList.Add(part);
        return info;
    }

    private static async Task RunAsync(params string[] args)
    {
        using var p = Process.Start(Command(args)) ?? throw new IOException("WSL did not start.");
        var errors = p.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { throw new IOException("Timed out waiting for Debian."); }
        if (p.ExitCode != 0) throw new IOException("WSL: " + (await errors).Trim());
    }

    internal static async Task<AppStatus> ControlAsync(string action, AirgetlamProfile profile, AppDiagnostics diagnostics)
    {
        var before = await StatusAsync();
        if (before.State == "unknown") throw new InvalidOperationException(before.Error);
        if (action == "start" && before.State == "running") return before;
        string dump = "-";
        if (action != "stop")
        {
            string[] sources = profile.Sources(GameDataSettings.Load());
            if (Directory.Exists(sources[0])) dump = sources[0];
            await RunAsync(["prepare", .. sources]);
        }
        if (action is "stop" or "restart")
        {
            await RunAsync("stop");
            if (action == "stop") return await StatusAsync();
        }
        var p = Process.Start(Command("launch", string.IsNullOrWhiteSpace(profile.Opcodes) ? "builtin" : "ops", dump))
            ?? throw new IOException("Could not launch the WSL viewer.");
        diagnostics.Observe(Entry, p);
        for (int i = 0; i < 120; i++)
        {
            await Task.Delay(250);
            var current = await StatusAsync();
            if (current.State != "running") continue;
            if (!profile.ResumeCapture) return current;
            try
            {
                using var state = JsonDocument.Parse(await Http.GetStringAsync("api/v2/state"));
                if (!state.RootElement.GetProperty("active").GetBoolean())
                {
                    using var response = await Http.PostAsync("api/v2/capture", null);
                    if (!response.IsSuccessStatusCode)
                        return current with { Error = "Viewer running. Check pktmon0 and capture settings. " + await response.Content.ReadAsStringAsync() };
                }
                return current;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            { return current with { Error = e.Message }; }
        }
        throw new IOException("Viewer did not become ready. Check /var/lib/nuadha-airgetlam/viewer.log in Debian.");
    }
}

