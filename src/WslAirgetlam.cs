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
        return [Local(catalog, true), Local(Opcodes), "-", "-"];
    }

    internal static string Local(string path, bool allowDirectory = false)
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

    internal static async Task<string> ReadViewerAsync(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, path);
                request.Headers.ConnectionClose = true;
                using var response = await Http.SendAsync(request);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                if (attempt >= 2 || ex is HttpRequestException { StatusCode: not null })
                    throw new IOException($"Cannot read local Debian viewer at {Viewer}{path}. {ex.GetBaseException().Message} Check the WSL 2 source and retry.", ex);
                await Task.Delay(250 * (attempt + 1));
            }
        }
    }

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
        { return new(Id, Entry.Name, "unknown", [], e.GetBaseException().Message); }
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
        if [[ -e .nuadha-release ]]; then
            user=nuadha-airgetlam
            [[ $(id -u "$user") != 0 && $(stat -c %U "$root") == "$user" ]] || die 'Invalid parser account.'
            export HOME="$root"
        else
            mkdir -p "$root"
        fi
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
        if [[ -e .nuadha-release && $1 != stop ]]; then
            if (( EUID == 0 )); then
                exec 9<.install-lock
                flock -n -s 9 || die 'Parser update in progress.'
                [[ -z $pid ]] || die 'Stop the Debian viewer first.'
                caps=-all
                if [[ $1 == launch ]]; then caps=-all,+net_raw; fi
                exec /usr/bin/setpriv --reuid="$user" --regid="$user" --clear-groups --no-new-privs --bounding-set="$caps" --inh-caps="$caps" --ambient-caps="$caps" /bin/bash -c "$BASH_EXECUTION_STRING" "$0" "$@"

            fi
        fi
        if [[ $1 == history ]]; then
            [[ -z $pid ]] || die 'Stop the Debian viewer first.'
            case $2 in
                private) db=me.sqlite ;;
                general) db=general.sqlite ;;
                *) die 'Invalid role.' ;;
            esac
            stage=$(mktemp -d "$root/import.XXXXXXXX")
            trap 'rm -f "$stage/source" "$stage/airgetlam"; rmdir "$stage"' EXIT
            # A packaged viewer installed before integrated history can still be
            # used for capture. Run the installer-bundled Airgetlam for maintenance.
            if [[ -e .nuadha-release && $5 != - ]] && [[ $(sha256sum "$app" | cut -d ' ' -f 1) == "$7" ]]; then
                install -m 700 "$(wslpath -u "$5")" "$stage/airgetlam"
                echo "$6  $stage/airgetlam" | sha256sum --status -c - || die 'Bundled Airgetlam verification failed.'
                app=$stage/airgetlam
            fi
            input=
            if [[ $3 == merge ]]; then
                src=$(wslpath -u "$4")
                [[ -f $src && ! -e $src-wal && ! -e $src-journal ]] || die 'Use a closed SQLite snapshot.'
                input=$stage/source
                cp -- "$src" "$input"
            fi
            if [[ $3 == merge ]]; then
                "$app" history merge "$2" "$root/$db" "$input"
            elif [[ $3 == purge ]]; then
                "$app" history purge "$2" "$root/$db"
            else
                die 'Unknown database operation.'
            fi
            exit 0
        fi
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
        # Scope Go runtime defaults to the viewer, never the shared WSL VM.
        export GOMAXPROCS=2 GOMEMLIMIT=1536MiB
        if [[ $1 == prepare || $1 == prepare-direct ]]; then
            stage=$(mktemp -d "$root/stage.XXXXXXXX")
            trap 'rm -f "$stage/catalog.json" "$stage/ops.txt" "$stage/me.sqlite" "$stage/general.sqlite"; rmdir "$stage"' EXIT
            [[ -f /usr/share/zoneinfo/America/Los_Angeles ]] || die 'Game-server time zone unavailable in Debian.'
            src=$(wslpath -u "$2")
            # Cold launches read the dump directly. Keep preflight before a restart.
            if [[ $1 == prepare-direct ]]; then
                [[ -d $src ]] || die 'The game dump directory is no longer available.'
            elif [[ -d $src ]]; then
                "$app" compile-data -data "$src" > "$stage/catalog.json"
            else
                cp -- "$src" "$stage/catalog.json"
            fi
            [[ $1 == prepare-direct || -s $stage/catalog.json ]] || die 'Empty game catalog.'
            if [[ $3 != - ]]; then
                cp -- "$(wslpath -u "$3")" "$stage/ops.txt"
                [[ -s $stage/ops.txt && $(stat -c %s "$stage/ops.txt") -le 1048576 ]] || die 'Invalid opcode file size.'
            fi
            if [[ $1 == prepare ]]; then mv -f "$stage/catalog.json" "$root/catalog.json"; fi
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
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AIRGETLAM_SENTRY_DSN")))
            info.Environment["WSLENV"] = string.Join(":", new[] { Environment.GetEnvironmentVariable("WSLENV"), "AIRGETLAM_SENTRY_DSN/u" }
                .Where(v => !string.IsNullOrWhiteSpace(v)));
        return info;
    }

    private static async Task RunAsync(params string[] args)
    {
        var command=Command(args);
        using var p = Process.Start(command) ?? throw new IOException("WSL did not start.");
        var errors = p.StandardError.ReadToEndAsync();
        // Never relaunch the viewer while a maintenance job is still writing.
        using var timeout = new CancellationTokenSource(args[0] == "history" ? Timeout.InfiniteTimeSpan : TimeSpan.FromMinutes(3));
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { throw new IOException("Timed out waiting for Debian."); }
        if (p.ExitCode != 0) throw new IOException("WSL: " + (await errors).Trim());
    }

    internal static async Task MaintainAsync(string role, string? file, AirgetlamProfile profile, AppDiagnostics diagnostics, Action<string>? report = null)
    {
        if (role is not ("private" or "general")) throw new ArgumentException(nameof(role));
        var source = file == null ? "-" : AirgetlamProfile.Local(file);
        report?.Invoke("Checking WSL viewer status...");
        var state = await StatusAsync();
        if (state.State == "unknown") throw new IOException("Cannot verify WSL viewer status.");
        bool restart = state.State == "running";
        if (restart)
        {
            profile.Sources(GameDataSettings.Load());
            report?.Invoke("Stopping the WSL viewer...");
            await ControlAsync("stop", profile, diagnostics);
        }
        Exception? failure = null;
        try
        {
            report?.Invoke(file == null ? $"Purging {role} history..." : $"Merging and checking {role} history...");
            const string previousLinux = "e05f90aacb1d001dafc5f292b8285a0a68da1e2db0d8240a793a72461aafd87f";
            var bundled = Path.Combine(AppContext.BaseDirectory, "distribution", "airgetlam");
            await RunAsync("history", role, file == null ? "purge" : "merge", source,
                File.Exists(bundled) ? bundled : "-", ParserRelease.LinuxDigest, previousLinux);
        }
        catch (Exception ex) { failure = ex; }
        if (restart)
        {
            try
            {
                report?.Invoke("Restarting the WSL viewer...");
                var result = await ControlAsync("start", profile, diagnostics);
                if (result.Error != null) throw new IOException(result.Error);
            }
            catch (Exception ex)
            {
                throw new IOException((failure?.Message ?? "Database updated.") + " Restart problem: " + ex.Message);
            }
        }
        if (failure != null) throw failure;
    }

    internal static async Task<AppStatus> ControlAsync(string action, AirgetlamProfile profile, AppDiagnostics diagnostics)
    {
        var before = await StatusAsync();
        if (before.State == "unknown")
        {
            await Task.Delay(400);
            before = await StatusAsync();
            if (before.State == "unknown") throw new InvalidOperationException($"Cannot {action} Debian viewer. Check WSL 2 on port 18317. {before.Error}");
        }
        if (action == "start" && before.State == "running") return before;
        string dump = "-";
        if (action != "stop")
        {
            string[] sources = profile.Sources(GameDataSettings.Load());
            if (Directory.Exists(sources[0])) dump = sources[0];
            await RunAsync([before.State == "stopped" && dump != "-" ? "prepare-direct" : "prepare", .. sources]);
        }
        if (action is "stop" or "restart")
        {
            await RunAsync("stop");
            // Guest stop waits for the verified PID to exit. The WSL port
            // forwarder can still accept and reset connections during teardown.
            if (action == "stop") return new(Id, Entry.Name, "stopped", [], null);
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
                async Task<bool> Capturing()
                {
                    using var connection = JsonDocument.Parse(await ReadViewerAsync("api/v2/connection"));
                    return connection.RootElement.GetProperty("running").GetBoolean();
                }
                if (!await Capturing())
                {
                    using var response = await Http.PostAsync("api/v2/capture", null);
                    if (response.StatusCode == HttpStatusCode.Conflict && await Capturing()) return current;
                    if (!response.IsSuccessStatusCode)
                        return current with { Error = "Viewer running. Check the selected Windows adapter and capture settings. " + await response.Content.ReadAsStringAsync() };
                }
                return current;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            { return current with { Error = e.Message }; }
        }
        throw new IOException("Viewer did not become ready. Check /var/lib/nuadha-airgetlam/viewer.log in Debian.");
    }
}

