using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Nuadha;

internal sealed record SourceSelection(string Source, string? Address);
internal sealed record SourceChange(SourceSelection Selection, string[] Restarted, string[] Errors);

internal static class CompanionRouting
{
    internal const string Variable = "NUADHA_AIRGETLAM_URL";
    internal static bool Supports(AppEntry app) => Path.GetFileNameWithoutExtension(app.Executable).ToLowerInvariant()
        is "looted" or "mabistonks" or "tuantimer" or "mabipartybuildercompanion" or "mabicharactersimulator";

    internal static SourceSelection Resolve(string source, string production)
    {
        if (source == "default") return new(source, null);
        if (source == "wsl") return new(source, WslAirgetlam.Viewer.TrimEnd('/'));
        if (source != "production") throw new InvalidOperationException("Select WSL, production, or app defaults.");
        if (!Uri.TryCreate(production, UriKind.Absolute, out var uri) || uri.Scheme != "http" ||
            uri.AbsolutePath != "/" || uri.UserInfo.Length + uri.Query.Length + uri.Fragment.Length != 0 || uri.Port == 0)
            throw new InvalidOperationException("Invalid production Airgetlam URL.");
        return new(source, uri.GetLeftPart(UriPartial.Authority));
    }

    internal static void Apply(AppEntry app, ProcessStartInfo start, SourceSelection selection)
    {
        start.Environment.Remove(Variable);
        if (Supports(app) && selection.Address is string address)
            start.Environment[Variable] = address;
    }

    internal static async Task VerifyAsync(SourceSelection selection)
    {
        if (selection.Address is null) return;
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(4) };
        using var api = JsonDocument.Parse(await http.GetStringAsync(selection.Address + "/api/v2/"));
        if (!api.RootElement.TryGetProperty("clients", out var clients) || clients.GetString() != "/api/v2/clients")
            throw new InvalidOperationException("The selected server is not an Airgetlam v2 service.");
    }
}

internal sealed partial class AppManager
{
    internal SourceSelection Selection
    {
        get { lock (gate) return CompanionRouting.Resolve(settings.CompanionSource, settings.ProductionAddress); }
    }

    internal async Task<SourceChange> SelectSourceAsync(string source)
    {
        await operations.WaitAsync();
        try
        {
            var next = CompanionRouting.Resolve(source, settings.ProductionAddress);
            await CompanionRouting.VerifyAsync(next);
            var targets = Entries().Where(CompanionRouting.Supports).Select(Status).ToArray();
            lock (gate)
            {
                var saved = settings.CompanionSource;
                settings.CompanionSource = source;
                try { SettingsStore.Save(settings); }
                catch { settings.CompanionSource = saved; throw; }
            }
            var restarted = new List<string>();
            var errors = new List<string>();
            foreach (var target in targets)
            {
                if (target.State == "stopped") continue;
                if (target.State != "running")
                {
                    errors.Add($"{target.Name}: {target.Error}");
                    continue;
                }
                try
                {
                    await ControlLockedAsync(target.Id, "restart");
                    restarted.Add(target.Name);
                }
                catch (Exception e) { errors.Add($"{target.Name}: {e.Message}"); }
            }
            return new(next, restarted.ToArray(), errors.ToArray());
        }
        finally { operations.Release(); }
    }
}

public partial class MainWindow
{
    private void SourceClicked(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var menu = new ContextMenu { PlacementTarget = SourceButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (key, label) in new[] { ("wsl", "WSL 2"), ("production", "Production VM"), ("default", "App defaults") })
        {
            var choice = CompanionRouting.Resolve(key, settings.ProductionAddress);
            var item = new MenuItem { Header = label + (choice.Address is null ? "" : "   " + choice.Address),
                IsChecked = settings.CompanionSource == key };
            item.Click += async (_, _) =>
            {
                if (busy || MessageBox.Show(this,
                    $"Use {label} for all five companions? Running companions will restart. Save changes first.",
                    "Switch Airgetlam source", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                busy = true;
                try
                {
                    Refresh();
                    Status.Text = "Checking the selected source and restarting companions…";
                    var change = await manager.SelectSourceAsync(key);
                    Status.Text = change.Errors.Length == 0 ? $"Source saved. Restarted {change.Restarted.Length} companions."
                        : "Source saved. Check these companions: " + string.Join(" / ", change.Errors);
                }
                catch (Exception ex) { Status.Text = ex.Message; }
                finally { busy = false; Refresh(); }
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
