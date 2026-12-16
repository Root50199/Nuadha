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

    internal static bool Valid(string? value) => value is not null && Regex.IsMatch(value, @"\A[0-9a-f]{40}\z");

    internal static async Task<string> LatestAsync()
    {
        var gh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
        if (!File.Exists(gh)) throw new InvalidOperationException("Install GitHub CLI and sign in to check private builds.");
        var info = new ProcessStartInfo(gh)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "api", "--hostname", "github.com", "repos/Root50199/Airgetlam/commits/main", "--jq", ".sha" }
        };
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        using var process = Process.Start(info) ?? throw new IOException("Unable to start GitHub CLI.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            throw new TimeoutException("GitHub did not respond in time.");
        }
        await errors;
        string head = (await output).Trim();
        if (process.ExitCode != 0 || !Valid(head))
            throw new IOException("Could not read Airgetlam main. Check GitHub CLI sign-in and repository access.");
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
            var errors = download.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                await using (var file = File.Create(archive))
                    await download.StandardOutput.BaseStream.CopyToAsync(file, timeout.Token);
                await download.WaitForExitAsync(timeout.Token);
            }
            finally { if (!download.HasExited) download.Kill(); }
            await errors;
            if (download.ExitCode != 0) throw new IOException("Could not fetch the private source archive.");
            using var build = Process.Start(GuestBuild(head, archive)) ?? throw new IOException("Cannot launch Debian.");
            var stdout = build.StandardOutput.ReadToEndAsync();
            var stderr = build.StandardError.ReadToEndAsync();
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
                        if (handoff == "capture gap") return "Updated with a capture gap. Check restart-capture.log.";
                        if (handoff?.StartsWith("restored ") != true) status = "Waiting for frame replay.";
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
    internal static async Task<string> CheckAsync(string target, string production, string head, bool notify)
    {
        if (!Valid(head)) throw new ArgumentException("Expected a full commit ID.");
        var address = CompanionRouting.Resolve(target, production).Address ?? throw new InvalidOperationException("Choose a viewer.");
        using var result = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/"));
        var root = result.RootElement;
        if (!root.TryGetProperty("service", out var name) || name.GetString() != "Airgetlam")
            throw new IOException("Unexpected viewer response.");
        string? installed = root.TryGetProperty("build_revision", out var revision) ? revision.GetString() : null;
        if (target=="production" && (!root.TryGetProperty("deployment", out var capability) || string.IsNullOrEmpty(capability.GetString())))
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

public partial class MainWindow
{
    private readonly System.Windows.Threading.DispatcherTimer viewerPoll = new() { Interval = TimeSpan.FromMinutes(5) };
    private bool updatingViewers;
    internal void StartViewerUpdates()
    {
        viewerPoll.Tick += async (_, _) => await CheckViewersAsync("both", false);
        viewerPoll.Start();
        Closed += (_, _) => viewerPoll.Stop();
        Loaded += async (_, _) => await CheckViewersAsync("both", false);
    }

    private void ViewerUpdatesClicked(object sender, RoutedEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = ViewerUpdatesButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (key, title) in new[] { ("both", "both viewers"), ("wsl", "WSL 2"), ("production", "Production VM") })
        {
            var item = new System.Windows.Controls.MenuItem { Header = "Update and deploy to " + title };
            item.Click += async (_, _) => await CheckViewersAsync(key, true);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task CheckViewersAsync(string selection, bool manual)
    {
        if (updatingViewers || busy) return;
        updatingViewers = true;
        ViewerUpdatesButton.IsEnabled = false;
        string report;
        try
        {
            string head = await ViewerUpdates.LatestAsync();
            var jobs = new[] { ("wsl", "WSL 2"), ("production", "Production VM") }
                .Where(x => selection == "both" || selection == x.Item1)
                .Select(async x =>
                {
                    try { return x.Item2 + " - " + await ViewerUpdates.CheckAsync(x.Item1, settings.ProductionAddress, head, true); }
                    catch (Exception ex) { return x.Item2 + " - " + ex.Message; }
                });
            report = string.Join("\n", await Task.WhenAll(jobs));
        }
        catch (Exception ex) { report = ex.Message; }
        finally { updatingViewers = false; ViewerUpdatesButton.IsEnabled = true; }
        ViewerUpdatesButton.ToolTip = $"Checked at {DateTime.Now:t}. Automatic checks every five minutes.\n{report}";
        if (manual && IsLoaded) MessageBox.Show(this, report, "Airgetlam updates");
    }
}
