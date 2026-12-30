using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace Nuadha;

internal static class ViewerUpdates
{
    private static readonly HttpClient Local = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 65536 };

    private static bool DungeonLocation(JsonElement state)
    {
        uint region = state.GetProperty("region").GetUInt32();
        uint template = state.GetProperty("region_template").GetUInt32();
        string Text(string key) => state.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";
        var path = Text("region_path").Replace('\\','/');
        var file = Path.GetFileNameWithoutExtension(path);
        var map = Text("region_map");
        if (GameRegions.DungeonKeys.Contains(map) || GameRegions.DungeonKeys.Contains(file)) return true;
        foreach (var prefix in new[] { "region_variation_empty_", "region_variation_" })
            if (file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                GameRegions.DungeonKeys.Contains(file[prefix.Length..])) return true;

        // Tory Ravine itself is open world. Crom uses a separate instance of the same map.
        if (region != 0 && region != 4016 && (template == 4016 ||
            map.Equals("TR_main_field_01", StringComparison.OrdinalIgnoreCase))) return true;
        if (template != 0 && GameRegions.Regions.TryGetValue(template, out var instance)) return instance;
        if (region != 0 && GameRegions.Regions.TryGetValue(region, out var direct)) return direct;
        // Preserve the legacy hints only for maps outside the reviewed catalog.
        return region is 10005 or 10007 || Regex.IsMatch($"{path} {map} {Text("region_name")}",
            "dungeon|phantasm|new_rabbie01|gd1_senmag01|mnn_temple|tower_of_challenges", RegexOptions.IgnoreCase);
    }

    internal static bool SafeForUpdate(JsonElement state, bool idleRemoteAllowed = false)
    {
        if (!state.GetProperty("active").GetBoolean() || state.GetProperty("degraded").GetBoolean()
            || state.TryGetProperty("dungeon", out _) || state.TryGetProperty("glenn_basic_id", out _)
            || DungeonLocation(state))
            return false;
        if (state.TryGetProperty("party_combat_at", out var combat) &&
            state.GetProperty("server_time").GetDateTimeOffset() - combat.GetDateTimeOffset() < TimeSpan.FromSeconds(30))
            return false;
        var gauge = state.GetProperty("bachram");
        if (state.GetProperty("region").GetUInt32() == 0 &&
            (!idleRemoteAllowed || gauge.GetProperty("value").GetDouble() != 0)) return false;
        return gauge.GetProperty("value").ValueKind == JsonValueKind.Number &&
            (!gauge.TryGetProperty("rate", out var rate) || rate.GetDouble() <= 0);
    }

    internal static bool Valid(string? value) => value is not null && Regex.IsMatch(value, @"\A[0-9a-f]{40}\z");

    internal static IEnumerable<(string Key,string Name,string Address)> Sources(Settings s)
    {
        if (s.Airgetlam != null || s.CompanionSource == "wsl")
            yield return ("wsl","WSL 2",WslAirgetlam.Viewer.TrimEnd('/'));
        if (s.ProductionConfigured || s.CompanionSource == "production" || s.ProductionAddress != Settings.DefaultProduction)
            yield return ("production","Production VM",s.ProductionAddress.TrimEnd('/'));
        if (s.RemoteAddress.Length > 0)
            yield return ("remote","Separate machine",s.RemoteAddress.TrimEnd('/'));
    }

    internal static bool ManagedHere(string key) => key is "wsl" or "production";

    internal static bool RemoteEnabled(Settings s, string address) =>
        address.TrimEnd('/') == s.RemoteAddress.TrimEnd('/') &&
        address.TrimEnd('/') == s.RemoteUpdateAddress.TrimEnd('/') &&
        Regex.IsMatch(s.RemoteUpdateUser, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,63}\z") &&
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && !uri.IsLoopback &&
        uri.Scheme is "http" or "https" && uri.UserInfo == "" && uri.Port > 0 &&
        Regex.IsMatch(uri.IdnHost, @"\A[a-zA-Z0-9:][a-zA-Z0-9:.-]*\z");

    internal static async Task InstallRemote(Settings s, string address, string revision)
    {
        if (!RemoteEnabled(s,address) || !Regex.IsMatch(revision, @"\A[a-f0-9]{7,40}\z"))
            throw new IOException("Check remote update authorization in Separate machine setup.");
        var uri = new Uri(address);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe"))
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true,
            RedirectStandardOutput = true, RedirectStandardInput = true
        };
        foreach (var arg in new[] { "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes",
            "-o", "ForwardAgent=no", "-o", "ClearAllForwardings=yes", "-o", "ConnectTimeout=10",
            "-l", s.RemoteUpdateUser, uri.IdnHost, "nuadha-update", uri.Port.ToString(), revision })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Install Windows OpenSSH Client.");
        process.StandardInput.Close();
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw new IOException("SSH timed out. Check the remote service before retrying.");
        }
        await output;
        var detail = (await error).Trim();
        if (process.ExitCode != 0)
            throw new IOException("Check SSH access and nuadha-update on the remote PC. " + detail[..Math.Min(400, detail.Length)]);
        if (!await Matches(address,revision))
            throw new IOException("Remote viewer did not report the expected build. Check the selected address.");
    }

    internal const string Releases = "https://github.com/Root50199/Airgetlam-Releases/releases/latest";
    internal static readonly HttpClient Public = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2_000_000 };
    static ViewerUpdates() => Public.DefaultRequestHeaders.UserAgent.ParseAdd("Nuadha/1.0");
    private static readonly Dictionary<string,(DateTime Until,string? Data)> cache = new();
    internal static void ClearCache() => cache.Clear();
    internal static async Task<string> RefreshParserRelease(string previous)
    {
        const string repo = "Airgetlam-Releases";
        cache.Remove(repo);
        var latest = await LatestRelease(repo) ?? throw new IOException("Airgetlam release unavailable. Check GitHub and try again.");
        if (CompanionRelease.ParseVersion(ReleaseInfo(latest).Tag) < CompanionRelease.ParseVersion(ReleaseInfo(previous).Tag))
            throw new IOException("GitHub returned an older Airgetlam release. Retry later.");
        return latest;
    }

    internal static async Task<string?> LatestRelease(string repo)
    {
        if (repo != "Nuadha" && cache.TryGetValue(repo,out var hit) && hit.Until > DateTime.UtcNow) return hit.Data;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/Root50199/{repo}/releases/latest");
        request.Headers.CacheControl = new() { NoCache = true };
        using var response = await Public.SendAsync(request);
        string? data = null;
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
            data = await response.Content.ReadAsStringAsync();
        }
        cache[repo] = (DateTime.UtcNow.AddMinutes(15),data);
        return data;
    }

    internal static string VersionLabel(string revision)
    {
        if (Valid(revision) && cache.TryGetValue("Airgetlam-Releases", out var entry) && entry.Data != null)
        {
            try
            {
                var release = ReleaseInfo(entry.Data);
                if (revision.StartsWith(release.Revision, StringComparison.OrdinalIgnoreCase))
                    return "ver. " + release.Tag.TrimStart('v');
            }
            catch (Exception) { /* Unavailable release metadata should never hide capture status. */ }
        }
        return "ver. unverified";
    }

    internal static (string Tag,string Revision) ReleaseInfo(string data)
    {
        using var doc = JsonDocument.Parse(data);
        var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
        var match = Regex.Match(doc.RootElement.GetProperty("body").GetString() ?? "",
            @"\bbuilt from\s+" + "\u0060?" + @"([a-f0-9]{7,40})\b",RegexOptions.IgnoreCase);
        if (!match.Success || !Regex.IsMatch(tag,@"\Av?\d+\.\d+\.\d+\z"))
            throw new InvalidDataException("The release lacks a comparable build ID. Check the release notes before updating.");
        return (tag,match.Groups[1].Value.ToLowerInvariant());
    }

    internal static bool OfflineMatches(string metadata, string installed)
    {
        using var doc = JsonDocument.Parse(metadata);
        var asset = doc.RootElement.GetProperty("assets").EnumerateArray()
            .SingleOrDefault(a => a.GetProperty("name").GetString() == "airgetlam");
        if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("digest", out var hash) ||
            hash.GetString() is not string digest || !Regex.IsMatch(digest, @"\Asha256:[a-f0-9]{64}\z") ||
            !Regex.IsMatch(installed, @"\A[a-f0-9]{64}\z"))
            throw new InvalidDataException("Cannot verify the Debian installation against the Linux release checksum.");
        return digest[7..] == installed;
    }

    internal static bool HasGuestUpdater(JsonElement root) =>
        root.TryGetProperty("deployment", out var status) && status.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(status.GetString());

    internal static async Task<bool> Matches(string address,string revision) =>
        (await Probe(address, revision)).Matches;

    internal static async Task<(bool Matches, bool GuestUpdater)> Probe(string address,string revision)
    {
        using var doc = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/"));
        if (!doc.RootElement.TryGetProperty("build_revision",out var id) || !Valid(id.GetString()))
            throw new InvalidDataException("Unknown Airgetlam build. Check the viewer address and build in Web UI.");
        return (id.GetString()!.StartsWith(revision,StringComparison.Ordinal), HasGuestUpdater(doc.RootElement));
    }

    internal static string Help(Exception e, bool viewer = false) => e switch
    {
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests } when !viewer =>
            "GitHub limited access. Wait up to an hour and retry.",
        HttpRequestException or OperationCanceledException when viewer =>
            "Airgetlam did not respond. Start the viewer and check the source address. " + e.Message,
        HttpRequestException or OperationCanceledException =>
            "Cannot reach GitHub. Check internet access to api.github.com and retry. " + e.Message,
        JsonException when viewer => "Unexpected viewer response. Check the source address in Web UI.",
        JsonException => "Unreadable release information. Retry or check the GitHub releases page.",
        FileNotFoundException => "App file missing. Check the installed path or add the app again.",
        UnauthorizedAccessException => "Check write permissions for the installation folder. " + e.Message,
        _ => e.Message
    };

    internal static async Task<string> LatestAsync()
    {
        var head = await Github("Airgetlam/commits/main", ".sha");
        if (!Valid(head)) throw new IOException("Invalid Airgetlam revision.");
        return head;
    }

    internal static async Task<string> Github(string path, string filter)
    {
        var gh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
        if (!File.Exists(gh)) throw new InvalidOperationException("Install GitHub CLI and sign in to check private builds.");
        var info = new ProcessStartInfo(gh)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "api", "--hostname", "github.com", "repos/Root50199/" + path, "--jq", filter }
        };
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        using var process = Process.Start(info) ?? throw new IOException("Unable to start GitHub CLI.");
        using var outputReader = process.StandardOutput;
        var output = outputReader.ReadToEndAsync();
        using var errorsReader = process.StandardError;
        var errors = errorsReader.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            throw new TimeoutException("GitHub did not respond in time.");
        }
        await errors;
        string head = (await output).Trim();
        if (process.ExitCode != 0)
            throw new IOException("Could not check GitHub. Check CLI sign-in and repository access.");
        return head;
    }

    // Only revision IDs from GitHub reach the guest, always as arguments.
    internal static ProcessStartInfo GuestBuild(string revision, string archive)
    {
        if (!Valid(revision)) throw new ArgumentException("Invalid revision.");
        const string script = """
            set -euo pipefail
            [[ $(uname -r) == *microsoft-standard-WSL2* && $1 =~ ^[0-9a-f]{40}$ ]]
            umask 077
            export HOME=/root CGO_ENABLED=0 GOWORK=off GOTOOLCHAIN=local
            cd /opt/airgetlam
            [[ ! -e .nuadha-release ]] || { echo "Use the installation wizard for release updates." >&2; exit 1; }
            [[ -x ./airgetlam ]]
            pid=$(pgrep -x airgetlam)
            [[ $(readlink "/proc/$pid/exe") == "$PWD/airgetlam" ]]
            stage=$(mktemp -d /opt/airgetlam/update.XXXXXXXX)
            trap 'rm -rf -- "$stage"' EXIT
            tar -xzf "$(wslpath -u "$2")" --strip-components=1 -C "$stage"
            cd "$stage"
            if ! command -v go >/dev/null; then
                tool=$(find /root/.local -path '*/go*/bin/go' -type f | sort -V | tail -1)
                [[ -x $tool ]]
                export PATH="$(dirname "$tool"):$PATH"
            fi
            cache=$(wslpath -u "$3")
            if [[ -d $cache ]]; then export GOPROXY="file://$cache,https://proxy.golang.org"; fi
            go build -trimpath -mod=readonly -ldflags="-s -w -X github.com/Root50199/Airgetlam/internal/core.releaseRevision=$1" -o "$stage/next" ./cmd/airgetlam
            cd /opt/airgetlam
            [[ $(readlink "/proc/$pid/exe") == "$PWD/airgetlam" ]]
            "$stage/next" sidekick -replace "$stage/next"
            """;
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsl.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "-d", "Debian", "-u", "root", "--exec", "/bin/bash", "-c",
            script.Replace("\r", ""), "nuadha", revision, archive,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "go", "pkg", "mod", "cache", "download") })
            info.ArgumentList.Add(arg);
        return info;
    }

    private static async Task InstallWslAsync(string head)
    {
        string archive = Path.GetTempFileName();
        try
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "api", "--hostname", "github.com", "repos/Root50199/Airgetlam/tarball/" + head }
            };
            info.Environment["GH_PROMPT_DISABLED"] = "1";
            using var download = Process.Start(info) ?? throw new IOException("GitHub CLI unavailable.");
            using var archiveReader = download.StandardOutput;
            using var errorsReader = download.StandardError;
            var errors = errorsReader.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                await using (var file = File.Create(archive))
                    await archiveReader.BaseStream.CopyToAsync(file, timeout.Token);
                await download.WaitForExitAsync(timeout.Token);
            }
            finally { if (!download.HasExited) download.Kill(); }
            await errors;
            if (download.ExitCode != 0) throw new IOException("Could not fetch the private source archive.");
            using var build = Process.Start(GuestBuild(head, archive)) ?? throw new IOException("Cannot launch Debian.");
            using var stdoutReader = build.StandardOutput;
            var stdout = stdoutReader.ReadToEndAsync();
            using var stderrReader = build.StandardError;
            var stderr = stderrReader.ReadToEndAsync();
            await build.WaitForExitAsync();
            string output = await stdout;
            string error = await stderr;
            if (build.ExitCode != 0 || !output.Contains("Airgetlam handoff:") || output.Contains("capture gap:"))
                throw new IOException("WSL deployment did not confirm a clean handoff. " +
                    (error.Contains("no active capture filter") ? "Install the TAP handoff bootstrap." : "Check restart-capture.log."));
        }
        finally { File.Delete(archive); }
    }

    private static async Task<string> VerifyAsync(string address, string head, bool recorder)
    {
        string status = "Awaiting guest update";
        for (int i = 0; i < 120; i++)
        {
            try
            {
                using var version = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/"));
                var root = version.RootElement;
                if (root.GetProperty("build_revision").GetString() == head)
                {
                    using var state = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/state?topics=capture"));
                    if (state.RootElement.GetProperty("active").GetBoolean() &&
                        !state.RootElement.GetProperty("degraded").GetBoolean())
                    {
                        using var restart = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/restart"));
                        var stats = restart.RootElement;
                        string? handoff = stats.TryGetProperty("handoff", out var value) ? value.GetString() : null;
                        if (handoff != "capture gap" && handoff?.StartsWith("restored ") != true) status = "Waiting for frame replay.";
                        else if (recorder && (!stats.GetProperty("recording").GetBoolean() || stats.GetProperty("records").GetUInt64() == 0))
                            status = "Waiting for the VM to record packets.";
                        else return $"Deployed {head[..12]}. Capture active, {handoff}." + (recorder ? " Logging resumed." : "");
                    }
                    else status = "New revision running. Capture has not recovered.";
                }
                else if (root.TryGetProperty("deployment", out var progress))
                {
                    status = progress.GetString() ?? status;
                    if (status.Contains("failed") || status.StartsWith("waiting") || status.Contains("differs")) return status;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            await Task.Delay(2500);
        }
        return status + " (unverified)";
    }
    internal static bool UpdateSucceeded(string status) =>
        status.StartsWith("Deployed ", StringComparison.Ordinal) ||
        status.StartsWith("Up to date (", StringComparison.Ordinal);

    internal static async Task<string> CheckAsync(string target, string production, string head, bool notify)
    {
        if (!Valid(head)) throw new ArgumentException("Expected a full commit ID.");
        var address = CompanionRouting.Resolve(target, production).Address ?? throw new InvalidOperationException("Choose a viewer.");
        using var result = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/"));
        var root = result.RootElement;
        if (!root.TryGetProperty("service", out var name) || name.GetString() != "Airgetlam")
            throw new IOException("Unexpected viewer response.");
        string? installed = root.TryGetProperty("build_revision", out var revision) ? revision.GetString() : null;
        if (target=="production" && !HasGuestUpdater(root))
            return "Run Bootstrap-Guest.ps1 once in the Windows VM.";
        if (installed == head) return $"Up to date ({head[..12]}).";
        if (!root.TryGetProperty("update_notice", out var route) || route.GetString() != "/api/v2/update-notice")
            return "WSL viewer needs a manual bootstrap.";
        if (!notify) return $"Running {(Valid(installed) ? installed![..12] : "unknown")}. GitHub main is {head[..12]}.";
        using var request = new HttpRequestMessage(HttpMethod.Post, address + "/api/v2/update-notice");
        request.Headers.Add("X-Nuadha-Revision", head);
        using var response = await Local.SendAsync(request);
        response.EnsureSuccessStatusCode();
        if (target == "wsl") await InstallWslAsync(head);
        return await VerifyAsync(address, head, target == "production");
    }
}

// Release contract: portable, single-file Windows executable with matching version and GitHub digest.
internal sealed record CompanionRelease(AppEntry Entry, Version Version, long Asset, string Digest)
{
    internal static string DefaultFolder(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Companions", name);


    internal sealed record Companion(string Name, string Repository, string Description);
    internal static IReadOnlyList<Companion> Manifest { get; } = LoadManifest();

    private static Companion[] LoadManifest()
    {
        using var stream = typeof(CompanionRelease).Assembly.GetManifestResourceStream("Nuadha.Companions")!;
        return JsonSerializer.Deserialize<Companion[]>(stream)!;
    }

    internal static string? Repository(AppEntry app) => Manifest.FirstOrDefault(item =>
        string.Equals(item.Name + ".exe", Path.GetFileName(app.Executable), StringComparison.OrdinalIgnoreCase))?.Repository;

    internal static Version ParseVersion(string raw)
    {
        if (!Version.TryParse(raw.TrimStart('v','V').Split('+')[0], out var value))
            throw new InvalidDataException("Missing numeric release version.");
        return new Version(value.Major,value.Minor,Math.Max(0,value.Build),Math.Max(0,value.Revision));
    }

    private static Version Installed(string path) =>
        ParseVersion(FileVersionInfo.GetVersionInfo(path).FileVersion ?? "");

    internal static async Task<CompanionRelease?> Find(AppEntry app, bool newInstall = false)
    {
        string repo = Repository(app)!;
        string? data = await ViewerUpdates.LatestRelease(repo);
        if (data == null) return null;
        using var doc = JsonDocument.Parse(data);
        var version = ParseVersion(doc.RootElement.GetProperty("tag_name").GetString()!);
        if (!newInstall && version <= Installed(app.Executable)) return null;
        var file = Path.GetFileName(app.Executable);
        var asset = doc.RootElement.GetProperty("assets").EnumerateArray().SingleOrDefault(a =>
            string.Equals(a.GetProperty("name").GetString(),file,StringComparison.OrdinalIgnoreCase));
        if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("digest", out var hash) ||
            hash.GetString() is not string digest || !Regex.IsMatch(digest, @"\Asha256:[a-f0-9]{64}\z"))
            throw new InvalidDataException($"Release {version} needs a portable {file} with a GitHub SHA-256 digest.");
        return new(app, version, asset.GetProperty("id").GetInt64(), digest[7..]);
    }

    internal static async Task DownloadVerified(string repo, long id, string digest, string stage)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
        $"https://api.github.com/repos/Root50199/{repo}/releases/assets/{id}");
        request.Headers.Accept.ParseAdd("application/octet-stream");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var response = await ViewerUpdates.Public.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        response.EnsureSuccessStatusCode();
        await using (var output = new FileStream(stage,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,true))
        {
            await response.Content.CopyToAsync(output,timeout.Token);
            output.Position = 0;
            var hash = await System.Security.Cryptography.SHA256.HashDataAsync(output,timeout.Token);
            if (Convert.ToHexStringLower(hash) != digest)
                throw new IOException("Release verification failed. Retry or contact the publisher.");
        }
    }

    internal async Task InstallNew(AppManager manager)
    {
        var path = Entry.Executable;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await DownloadVerified(Repository(Entry)!, Asset, Digest, stage);
            if (Installed(stage) != Version) throw new IOException("Release version mismatch.");
            File.Move(stage, path);
            try { manager.Add(Entry.Name, path, ""); }
            catch { File.Delete(path); throw; }
        }
        finally { File.Delete(stage); }
    }

    internal async Task Install(AppManager manager, bool restart)
    {
        string stage = Entry.Executable + "." + Guid.NewGuid().ToString("N") + ".exe";
        try
        {
            await DownloadVerified(Repository(Entry)!, Asset, Digest, stage);
            if (Installed(stage) != Version || Installed(Entry.Executable) >= Version)
                throw new IOException("Release version mismatch.");
            await manager.InstallReleaseAsync(Entry,stage,restart);
        }
        finally { File.Delete(stage); }
    }
}

public partial class MainWindow
{
    private readonly System.Windows.Threading.DispatcherTimer viewerPoll = new() { Interval = TimeSpan.FromHours(6) };
    private bool updatingViewers;
    private readonly System.Windows.Threading.DispatcherTimer noticeRetry = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly HashSet<string> announced = new();
    private string[] notices = [];
    private bool checkingNotice;

    private async Task NotifyWhenClear()
    {
        if (checkingNotice || updatingViewers || busy || !IsLoaded) return;
        var batch = notices;
        checkingNotice = true;
        try
        {
            if (!await GameplayClear() || batch != notices || updatingViewers || !IsLoaded) return;
            var fresh = batch.Where(x => !announced.Contains(x)).ToArray();
            if (fresh.Length > 0)
            {
                tray.ShowUpdate(string.Join(", ", fresh.Take(3)) + (fresh.Length > 3 ? " and more" : "") + ". Click to install updates.");
                announced.UnionWith(fresh);
            }
            noticeRetry.Stop();
        }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceWarning("Windows notification failed: {0}", ex.Message); }
        finally { checkingNotice = false; }
    }

    internal void StartViewerUpdates()
    {
        viewerPoll.Tick += async (_, _) => await CheckViewersAsync("both", false);
        viewerPoll.Start();
        tray.UpdateClicked += () => { if (ViewerUpdatesButton.IsEnabled) ViewerUpdatesClicked(this, new RoutedEventArgs()); };
        noticeRetry.Tick += async (_, _) => await NotifyWhenClear();
        Closed += (_, _) => { viewerPoll.Stop(); noticeRetry.Stop(); };
        Loaded += async (_, _) => await CheckViewersAsync("both", false);
    }

    private readonly HashSet<string> deferred = new();
    private string? newerNuadha, promptedNuadha;
    private readonly List<(string Key, string Name, string Address)> parserTargets = new();
    private string? parserMetadata, managerMetadata;

    private static async Task<(bool Matches, bool Offline, bool GuestUpdater)> CheckParser(
        (string Key, string Name, string Address) target, string revision, string metadata)
    {
        try
        {
            var probe = await ViewerUpdates.Probe(target.Address, revision);
            return (probe.Matches, false, probe.GuestUpdater);
        }
        catch (HttpRequestException ex) when (target.Key == "wsl" &&
            ex.InnerException is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused })
        {
            var installed = await Debian("""
                cd /opt/airgetlam
                test -f .nuadha-release && test -x airgetlam || { echo 'Start the WSL viewer or complete Debian setup.' >&2; exit 1; }
                exec 9<.install-lock
                flock -n -x 9 || { echo 'Debian viewer is busy. Retry after startup.' >&2; exit 1; }
                sha256sum airgetlam | cut -d ' ' -f 1
                """);
            return (ViewerUpdates.OfflineMatches(metadata, installed), true, false);
        }
    }

    private async Task InstallPackagedParser(string file, string digest, string revision, bool offline)
    {
        const string swap = """
            cd /opt/airgetlam
            test -f .nuadha-release && test -x airgetlam || exit 1
            exec 9<.install-lock
            flock -n -x 9 || exit 1
            if [[ $1 == rollback ]]; then
                mv -fT .previous-parser airgetlam
                exit
            fi
            tmp=$(mktemp .update.XXXXXXXX)
            trap 'rm -f "$tmp"' EXIT
            install -m 755 "$(wslpath -u "$1")" "$tmp"
            echo "$2  $tmp" | sha256sum -c -
            ln -fT airgetlam .previous-parser
            mv -fT "$tmp" airgetlam
            """;
        async Task Control(string action)
        {
            var result = await manager.ControlAsync(WslAirgetlam.Id, action);
            if (result.Error != null || result.State != (action == "stop" ? "stopped" : "running"))
                throw new IOException(result.Error ?? $"Could not {action} Debian viewer.");
        }
        if (offline)
        {
            // The exclusive install lock also rejects a viewer started during download.
            await Debian(swap.Replace("\r",""), file, digest);
            return;
        }
        var address = WslAirgetlam.Viewer.TrimEnd('/');
        using var before = JsonDocument.Parse(await WslAirgetlam.ReadViewerAsync("api/v2/connection"));
        bool capturing = before.RootElement.GetProperty("running").GetBoolean();
        async Task Resume()
        {
            await Control("start");
            if (!capturing) return;
            using var state = JsonDocument.Parse(await WslAirgetlam.ReadViewerAsync("api/v2/connection"));
            if (!state.RootElement.GetProperty("running").GetBoolean())
            {
                using var response = await captureHttp.PostAsync(address + "/api/v2/capture", null);
                response.EnsureSuccessStatusCode();
            }
            using var check = JsonDocument.Parse(await WslAirgetlam.ReadViewerAsync("api/v2/connection"));
            if (!check.RootElement.GetProperty("running").GetBoolean()) throw new IOException("Capture did not resume.");
        }
        await Control("stop");
        bool replaced = false;
        try
        {
            await Debian(swap.Replace("\r",""), file, digest);
            replaced = true;
            await Resume();
            if (!await ViewerUpdates.Matches(address, revision)) throw new IOException("Unexpected version after restart.");
        }
        catch (Exception failure)
        {
            try
            {
                if (replaced)
                {
                    await Control("stop");
                    await Debian(swap.Replace("\r",""), "rollback");
                }
                await Resume();
            }
            catch (Exception recovery) { throw new IOException(failure.Message + " Recovery failed. " + recovery.Message); }
            throw new IOException("Previous version restarted. " + failure.Message);
        }
    }

    private async Task InstallUpdates(bool manual)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Nuadha");
        var errors = new List<string>();
        async Task<(string File,string Digest)> Save(string repo, string metadata, string name)
        {
            using var doc = JsonDocument.Parse(metadata);
            var tag = doc.RootElement.GetProperty("tag_name").GetString();
            if (tag == null || !Regex.IsMatch(tag, @"\Av?\d+\.\d+\.\d+(?:\.\d+)?\z"))
                throw new InvalidDataException("Invalid release version.");
            var asset = doc.RootElement.GetProperty("assets").EnumerateArray()
                .SingleOrDefault(a => a.GetProperty("name").GetString() == name);
            if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("digest", out var hash) ||
                hash.GetString() is not string digest || !Regex.IsMatch(digest, @"\Asha256:[a-f0-9]{64}\z"))
                throw new InvalidDataException($"Missing {name} or its checksum in {repo} {tag}.");
            var dir = Directory.CreateDirectory(Path.Combine(folder, repo, tag, name == "airgetlam" ? "linux" : "windows")).FullName;
            var file = Path.Combine(dir, name);
            var stage = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            ViewerUpdatesButton.Content = "Downloading " + name + "...";
            try
            {
                await CompanionRelease.DownloadVerified(repo, asset.GetProperty("id").GetInt64(), digest[7..], stage);
                File.Move(stage, file, true);
                return (file, digest[7..]);
            }
            finally { File.Delete(stage); }
        }
        var previous = ViewerUpdatesButton.Content;
        ViewerUpdatesButton.IsEnabled = false;
        try
        {
            if (manual && parserMetadata != null && parserTargets.Count > 0)
            {
                ViewerUpdatesButton.Content = "Checking latest Airgetlam release...";
                parserMetadata = await ViewerUpdates.RefreshParserRelease(parserMetadata);
                var release = ViewerUpdates.ReleaseInfo(parserMetadata);
                var revision = release.Revision;
                foreach (var target in parserTargets)
                {
                    try
                    {
                        if (target.Key == "remote")
                        {
                            ViewerUpdatesButton.Content = "Updating separate machine...";
                            await ViewerUpdates.InstallRemote(settings,target.Address,revision);
                            LogUpdates(target.Name + " - Updated and verified.", true);
                            continue;
                        }
                        if (!ViewerUpdates.ManagedHere(target.Key)) continue;
                        var check = await CheckParser(target, revision, parserMetadata);
                        if (check.Matches) continue;
                        if (target.Key == "production" && !check.GuestUpdater)
                        {
                            var choice = MessageBox.Show(this,
                                $"Airgetlam at {target.Address} requires a manual update. Download {release.Tag}?\n\nYes – Windows x64\nNo – Linux x64\nCancel – Skip this update",
                                "Download Airgetlam", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                            if (choice == MessageBoxResult.Cancel) continue;
                            var name = choice == MessageBoxResult.Yes ? "airgetlam.exe" : "airgetlam";
                            var asset = await Save("Airgetlam-Releases", parserMetadata, name);
                            var folderPath = Path.GetDirectoryName(asset.File)!;
                            await File.WriteAllTextAsync(Path.Combine(folderPath, "SHA256SUMS"), $"{asset.Digest}  {name}\n");
                            LogUpdates($"Verified {name} {release.Tag}. Manual installation required.", true);
                            Process.Start(new ProcessStartInfo(folderPath) { UseShellExecute = true });
                            MessageBox.Show(this,
                                $"Verified {asset.File}\n\nOn the viewer PC, close Airgetlam when safe, replace {name} in its existing folder and restart it with the same settings. Keep your databases and configuration.",
                                "Airgetlam download ready", MessageBoxButton.OK, MessageBoxImage.Information);
                            continue;
                        }
                        if (target.Key == "wsl" && await Debian("if test -f /opt/airgetlam/.nuadha-release; then echo packaged; fi") == "packaged")
                        {
                            var asset = await Save("Airgetlam-Releases", parserMetadata, "airgetlam");
                            ViewerUpdatesButton.Content = "Installing in Debian...";
                            await InstallPackagedParser(asset.File, asset.Digest, revision, check.Offline);
                            LogUpdates(target.Name + " - Updated and verified.", true);
                        }
                        else
                        {
                            var head = await ViewerUpdates.LatestAsync();
                            if (!head.StartsWith(revision, StringComparison.Ordinal))
                                throw new IOException($"Private main ({head[..7]}) differs from {release.Tag} ({revision[..7]}). Update this developer build separately.");
                            ViewerUpdatesButton.Content = "Installing on " + target.Name + "...";
                            var status = await ViewerUpdates.CheckAsync(target.Key, target.Address, head, true);
                            LogUpdates(target.Name + " - " + status, true);
                            if (!ViewerUpdates.UpdateSucceeded(status)) errors.Add(target.Name + " - " + status);
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add(target.Name + " - " + ex.Message);
                        LogUpdates(errors[^1], true);
                    }
                }
            }
            if (errors.Count > 0)
                MessageBox.Show(this, string.Join("\n", errors), "Airgetlam update failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (newerNuadha != null && managerMetadata != null)
            {
                async Task<Version> RefreshManager()
                {
                    var data = await ViewerUpdates.LatestRelease("Nuadha")
                        ?? throw new IOException("No Nuadha release available. Retry later.");
                    using var doc = JsonDocument.Parse(data);
                    var version = CompanionRelease.ParseVersion(doc.RootElement.GetProperty("tag_name").GetString()!);
                    if (version < CompanionRelease.ParseVersion(newerNuadha!))
                        throw new IOException("GitHub returned an older Nuadha release. Retry later.");
                    managerMetadata = data;
                    newerNuadha = version.ToString(3);
                    return version;
                }
                if (manual) await RefreshManager();
                while (true)
                {
                    if (!manual && !await GameplayClear()) return;
                    var offered = CompanionRelease.ParseVersion(newerNuadha!);
                    promptedNuadha = newerNuadha;
                    if (MessageBox.Show(this, "Close Nuadha and install " + newerNuadha + " now?", "Nuadha update",
                        MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    // A confirmation can stay open through multiple releases.
                    if (await RefreshManager() == offered) break;
                }
                var setup = await Save("Nuadha", managerMetadata!, "Nuadha-Setup-win-x64.exe");
                if (!manual && !await GameplayClear()) { promptedNuadha = null; return; }
                var installer = new ProcessStartInfo(setup.File) { UseShellExecute = true };
                installer.ArgumentList.Add("/UPDATE");
                installer.ArgumentList.Add("/VERYSILENT");
                installer.ArgumentList.Add("/NORESTART");
                var installDir = Path.GetDirectoryName(Environment.ProcessPath);
                if (string.IsNullOrEmpty(installDir)) throw new IOException("Cannot locate Nuadha.exe. Run setup manually.");
                installer.ArgumentList.Add("/DIR=" + installDir);
                if (Process.Start(installer) == null) throw new IOException("Could not start Nuadha setup.");
                System.Windows.Application.Current.Shutdown();
            }
        }
        catch (Exception ex)
        {
            ViewerUpdatesButton.ToolTip = ex.Message;
            if (manual || await GameplayClear()) MessageBox.Show(this, ex.Message, "Update failed");
        }
        finally { ViewerUpdatesButton.Content = previous; ViewerUpdatesButton.IsEnabled = true; }
    }

    private bool available, checkFailed, releaseDiffers;
    private string updateReport = "";
    private async Task<bool> GameplayClear(string? guest = null)
    {
        var source = manager.Selection;
        var address = source.Address?.TrimEnd('/');
        if (string.IsNullOrEmpty(address)) return false;
        try
        {
            foreach (var url in new[] { address, guest?.TrimEnd('/') }.OfType<string>().Distinct())
            {
                using var roster = JsonDocument.Parse(await captureHttp.GetStringAsync(url + "/api/v2/clients"));
                var localIps = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Select(a => a.Address.ToString()).ToHashSet();
                bool Local(JsonElement c) => c.TryGetProperty("ip", out var ip) && localIps.Contains(ip.GetString() ?? "");
                var clients = roster.RootElement.GetProperty("clients").EnumerateArray()
                    .Where(c => c.GetProperty("active").GetBoolean()).OrderByDescending(Local);
                bool localClear = false;
                foreach (var client in clients)
                {
                    bool local = Local(client);
                    if (client.GetProperty("degraded").GetBoolean()) return false;
                    var id = client.GetProperty("id").GetString()!;
                    using var doc = JsonDocument.Parse(await captureHttp.GetStringAsync(url +
                        "/api/v2/state?topics=context,timers&client=" + Uri.EscapeDataString(id)));
                    if (doc.RootElement.GetProperty("client_id").GetString() != id ||
                        !ViewerUpdates.SafeForUpdate(doc.RootElement, localClear && !local)) return false;
                    localClear |= local;
                }
            }
            return manager.Selection == source && !busy;
        }
        catch (Exception) { return false; }
    }

    private async void ViewerUpdatesClicked(object sender, RoutedEventArgs e)
    {
        if (updatingViewers || busy) return;
        if (newerNuadha == null && !releaseDiffers && !available && !checkFailed)
        {
            await CheckViewersAsync("retry", false);
            return;
        }
        if (newerNuadha != null || releaseDiffers)
        {
            if (updatingViewers || busy) return;
            updatingViewers = true;
            try { await InstallUpdates(manual: true); }
            finally { updatingViewers = false; }
            if (!available) { await CheckViewersAsync("retry",false); return; }
        }
        if (checkFailed)
        {
            var more = available || releaseDiffers;
            var action = MessageBox.Show(this, updateReport + "\n\nCheck again now?" + (more ? " Choose No to review available updates." : ""),
                "Update details",more ? MessageBoxButton.YesNoCancel : MessageBoxButton.YesNo,MessageBoxImage.Warning);
            if (action == MessageBoxResult.Cancel) return;
            if (action == MessageBoxResult.Yes) { await CheckViewersAsync("retry",false); return; }
        }
        if (!available) return;
        if (MessageBox.Show(this, "Install available updates? Airgetlam updates can briefly interrupt capture. Running apps will ask before restarting.",
            "Updates", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
            await CheckViewersAsync("both", true);
    }

    private async Task CheckViewersAsync(string selection, bool manual)
    {
        if (updatingViewers || busy) return;
        updatingViewers = true;
        ViewerUpdatesButton.IsEnabled = false;
        ViewerUpdatesButton.Content = manual ? "Updating..." : "Checking for updates...";
        bool failed = false;
        var pending = new List<string>();
        var notes = new List<string>();
        var alerts = new HashSet<string>();
        parserTargets.Clear();
        releaseDiffers = false;
        bool Deploy() => manual || (selection != "retry" && settings.AutoUpdateApps);
        if (manual || selection == "retry") ViewerUpdates.ClearCache();
#if NUADHA_DEVELOPMENT
        async Task CheckGuest(string key, string title, string head)
        {
            try
            {
                var status = await ViewerUpdates.CheckAsync(key,settings.ProductionAddress,head,false);
                if (status.StartsWith("Running ",StringComparison.Ordinal))
                {
                    if (Deploy() && (manual || await GameplayClear(key == "wsl" ? WslAirgetlam.Viewer : settings.ProductionAddress)))
                    {
                        ViewerUpdatesButton.Content = "Updating Airgetlam...";
                        status = await ViewerUpdates.CheckAsync(key,settings.ProductionAddress,head,true);
                    }
                    else { pending.Add(title); alerts.Add(title + " " + head[..8]); }
                }
                if (!status.StartsWith("Up to date") && !status.StartsWith("Deployed") && !status.StartsWith("Running ")) failed = true;
                notes.Add(title + " - " + status);
            }
            catch (Exception ex) { failed = true; notes.Add(title + " - " + ViewerUpdates.Help(ex,true)); }
        }
#endif
        async Task CheckCompanion(AppEntry app)
        {
            try
            {
                var update = await CompanionRelease.Find(app);
                if (update == null) { notes.Add(app.Name + " - No newer release."); return; }
                string label = $"{app.Name} {update.Version}";
                pending.Add(app.Name); alerts.Add(label);
                notes.Add(label + " available");
                if (!Deploy() || (!manual && !await GameplayClear())) return;
                bool running = AppManager.UpdateState(app) == "running";
                if (running)
                {
                    if (!manual && !deferred.Add(label)) return;
                    if (MessageBox.Show(this, $"Install {label} and restart {app.Name} now? Save your work first.",
                        "Update available", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    { deferred.Add(label); return; }
                }
                ViewerUpdatesButton.Content = "Updating " + app.Name + "...";
                await update.Install(manager,running);
                pending.Remove(app.Name); alerts.Remove(label);
                notes.Add(label + " installed");
            }
            catch (Exception ex) { failed = true; notes.Add(app.Name + " - " + ViewerUpdates.Help(ex)); }
        }
        try
        {
            var sources = ViewerUpdates.Sources(settings).ToList();
            if (sources.Any(t => t.Key == "remote" && !ViewerUpdates.RemoteEnabled(settings,t.Address)))
                notes.Add("Separate machine - Check and install Airgetlam updates on that computer.");
            var targets = sources.Where(t => ViewerUpdates.ManagedHere(t.Key)).ToList();
#if NUADHA_DEVELOPMENT
            var managed = targets.ToArray();
            targets.Clear();
            if (managed.Length > 0)
            {
                try
                {
                    var head = await ViewerUpdates.LatestAsync();
                    foreach (var t in managed) await CheckGuest(t.Key,t.Name,head);
                }
                catch (Exception ex) { failed = true; notes.Add("Developer builds - " + ex.Message); }
            }
#endif
            targets.AddRange(sources.Where(t => t.Key == "remote" && ViewerUpdates.RemoteEnabled(settings,t.Address)));
            if (targets.Count > 0)
            {
                try
                {
                    var release = ViewerUpdates.ReleaseInfo(parserMetadata = await ViewerUpdates.LatestRelease("Airgetlam-Releases")
                        ?? throw new IOException("Public release unavailable. Check the Airgetlam releases page and retry."));
                    foreach (var t in targets)
                    {
                        try
                        {
                            var (matches, offline, _) = await CheckParser(t, release.Revision, parserMetadata);
                            if (offline) notes.Add("WSL 2 - Viewer stopped. Checked the installed Linux file directly.");
                            releaseDiffers |= !matches;
                            if (!matches) parserTargets.Add(t);
                            if (!matches) alerts.Add("Airgetlam " + release.Tag);
                            notes.Add(t.Name + (matches ? " - Up to date " : " - Build differs from public release ") + release.Tag);
                        }
                        catch (Exception ex) { failed = true; notes.Add(t.Name + " - " + ViewerUpdates.Help(ex,true)); }
                    }
                }
                catch (Exception ex) { failed = true; notes.Add("Airgetlam release - " + ViewerUpdates.Help(ex)); }
            }
            try
            {
                newerNuadha = null;
                if (await ViewerUpdates.LatestRelease("Nuadha") is string data)
                {
                    using var json = JsonDocument.Parse(data);
                    var latest = CompanionRelease.ParseVersion(json.RootElement.GetProperty("tag_name").GetString()!);
                    if (latest > typeof(ViewerUpdates).Assembly.GetName().Version)
                    {
                        managerMetadata = data;
                        newerNuadha = latest.ToString(3);
                        notes.Add("Nuadha " + newerNuadha + " available");
                        if (selection != "retry" && settings.AutoUpdateApps && promptedNuadha != newerNuadha && IsVisible && await GameplayClear()) await InstallUpdates(manual: false);
                    }
                }
            }
            catch (Exception ex) { failed = true; notes.Add("Nuadha - " + ViewerUpdates.Help(ex)); }
            foreach (var app in manager.Entries().Where(a => CompanionRelease.Repository(a) != null))
                await CheckCompanion(app);
        }
        finally { updatingViewers = false; }
        string report = string.Join("\n",notes);
        available = pending.Count > 0;
        checkFailed = failed;
        updateReport = report;
        if (newerNuadha != null && promptedNuadha != newerNuadha) alerts.Add("Nuadha " + newerNuadha);
        bool hasUpdate = newerNuadha != null || releaseDiffers || available;
        ViewerUpdatesButton.Content = hasUpdate ? "Update available" : failed ? "Update issue - View details"
            : notes.Count == 0 ? "No apps configured" : "Up to date";
        ViewerUpdatesButton.Style = (Style)FindResource(hasUpdate ? "PrimaryCardButton" : "CardButton");
        notices = alerts.Where(x => !announced.Contains(x)).ToArray();
        noticeRetry.Stop();
        if (notices.Length > 0)
        {
            noticeRetry.Start();
            _ = NotifyWhenClear();
        }
        ViewerUpdatesButton.IsEnabled = true;
        System.Windows.Controls.ToolTipService.SetShowOnDisabled(ViewerUpdatesButton,true);
        ViewerUpdatesButton.ToolTip = $"Checked at {DateTime.Now:MM/dd/yy h:mm:ss tt}. Checks at startup and every six hours. Click Up to date to check now.\n{report}";
        LogUpdates(report, manual || selection == "retry");
    }

    private static void LogUpdates(string report, bool manual)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "airgetlam-updates.log");
            if (File.Exists(path) && new FileInfo(path).Length >= 1024 * 1024)
                File.Move(path, path + ".previous", overwrite: true);
            var source = manual ? "Manual" : "Automatic";
            var summary = report.ReplaceLineEndings(" | ");
            File.AppendAllText(path, $"{DateTime.Now:MM/dd/yy h:mm:ss tt} [{source}] {summary}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Cannot write Airgetlam update log: {0}", ex.Message);
        }
    }
}
