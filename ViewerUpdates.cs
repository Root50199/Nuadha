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

    internal static async Task<string> CheckAsync(string target, string production, string head, bool notify)
    {
        if (!Valid(head)) throw new ArgumentException("Expected a full commit ID.");
        var address = CompanionRouting.Resolve(target, production).Address ?? throw new InvalidOperationException("Choose a viewer.");
        using var result = JsonDocument.Parse(await Local.GetStringAsync(address + "/api/v2/"));
        var root = result.RootElement;
        if (!root.TryGetProperty("service", out var name) || name.GetString() != "Airgetlam")
            throw new IOException("Unexpected viewer response.");
        if (!root.TryGetProperty("update_notice", out var route) || route.GetString() != "/api/v2/update-notice")
            return "Older viewer. Update manually once to enable notices.";
        string? installed = root.TryGetProperty("build_revision", out var revision) ? revision.GetString() : null;
        bool known = Valid(installed);
        if (notify)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, address + "/api/v2/update-notice");
            request.Headers.Add("X-Nuadha-Revision", head);
            using var response = await Local.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
        if (installed == head) return $"Up to date ({head[..12]}).";
        string current = known ? $"Running {installed![..12]}." : "Running revision unknown.";
        return $"{current} GitHub main is {head[..12]}." + (notify ? " Notice sent." : "");
    }
}

public partial class MainWindow
{
    private void ViewerUpdatesClicked(object sender, RoutedEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = ViewerUpdatesButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (key, title) in new[] { ("wsl", "WSL 2"), ("production", "Production VM"), ("both", "Both viewers") })
        {
            var item = new System.Windows.Controls.MenuItem { Header = "Check and notify " + title };
            item.Click += async (_, _) => await CheckViewersAsync(key);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task CheckViewersAsync(string selection)
    {
        ViewerUpdatesButton.IsEnabled = false;
        Status.Text = "Checking Airgetlam on GitHub...";
        try
        {
            string head = await ViewerUpdates.LatestAsync();
            var lines = new List<string>();
            foreach (var (key, title) in new[] { ("wsl", "WSL 2"), ("production", "Production VM") })
            {
                if (selection != "both" && selection != key) continue;
                try { lines.Add(title + " - " + await ViewerUpdates.CheckAsync(key, settings.ProductionAddress, head, true)); }
                catch (Exception ex) { lines.Add(title + " - " + ex.Message); }
            }
            Status.Text = "Airgetlam check finished.";
            MessageBox.Show(this, string.Join("\n\n", lines), "Airgetlam updates");
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { ViewerUpdatesButton.IsEnabled = true; }
    }
}
