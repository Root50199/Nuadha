using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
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
        is "looted" or "mabistonks" or "tuantimer" or "mabipartybuildercompanion" or "mabicharactersimulator" or "mabidamage" or "midirtl";

    internal static SourceSelection Resolve(string source, string production, string remote = "")
    {
        if (source == "default") return new(source, null);
        if (source == "wsl") return new(source, WslAirgetlam.Viewer.TrimEnd('/'));
        if (source == "remote") production = remote;
        else if (source != "production") throw new InvalidOperationException("Select WSL, production, or app defaults.");
        if (!Uri.TryCreate(production, UriKind.Absolute, out var uri) || uri.Scheme != "http" ||
            uri.AbsolutePath != "/" || uri.UserInfo.Length + uri.Query.Length + uri.Fragment.Length != 0 || uri.Port == 0)
            throw new InvalidOperationException("Enter an HTTP viewer address with a host and port.");
        return new(source, uri.GetLeftPart(UriPartial.Authority));
    }

    internal static void Apply(AppEntry app, ProcessStartInfo start, SourceSelection selection)
    {
        start.Environment.Remove(Variable);
        if (Path.GetFileNameWithoutExtension(app.Executable).Equals("MabiCharacterSimulator", StringComparison.OrdinalIgnoreCase))
        {
            // A development shell can make Electron exit as a headless Node process.
            start.Environment.Remove("ELECTRON_RUN_AS_NODE");
            start.Environment.Remove("VITE_DEV_SERVER_URL");
        }
        if (Supports(app) && selection.Address is string address)
            start.Environment[Variable] = address;
    }

    internal static string? ParseReply(IPEndPoint peer, byte[] bytes)
    {
        const string prefix = "AIRGETLAM_SERVICE_V2 ";
        if (peer.Port != 8318 || bytes.Length > 64 || !Private(peer.Address)) return null;
        var text = Encoding.ASCII.GetString(bytes);
        if (!text.StartsWith(prefix, StringComparison.Ordinal) ||
            !ushort.TryParse(text.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var port) || port == 0) return null;
        return $"http://{peer.Address}:{port}";
    }

    private static bool Private(IPAddress ip) => ip.GetAddressBytes() is
        [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_];

    internal static async Task<string[]> DiscoverAsync()
    {
        var probes = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => Private(a.Address) && a.PrefixLength is > 0 and < 31)
            .Select(Probe);
        return (await Task.WhenAll(probes)).SelectMany(x => x).Distinct().Order().ToArray();

        static async Task<HashSet<string>> Probe(UnicastIPAddressInformation local)
        {
            var results = new HashSet<string>();
            try
            {
                var mask = local.IPv4Mask.GetAddressBytes();
                var ip = local.Address.GetAddressBytes();
                var broadcast = new IPAddress(ip.Select((b,i) => (byte)(b | ~mask[i])).ToArray());
                using var socket = new UdpClient(new IPEndPoint(local.Address, 0)) { EnableBroadcast = true };
                using var timeout = new CancellationTokenSource(1500);
                await socket.SendAsync("AIRGETLAM_DISCOVER_V2"u8.ToArray(), new IPEndPoint(broadcast,8318), timeout.Token);
                while (!timeout.IsCancellationRequested && results.Count < 32)
                {
                    var reply = await socket.ReceiveAsync(timeout.Token);
                    var src = reply.RemoteEndPoint.Address.GetAddressBytes();
                    if (src.Where((b,i) => ((b ^ ip[i]) & mask[i]) != 0).Any()) continue;
                    if (ParseReply(reply.RemoteEndPoint, reply.Buffer) is string address) results.Add(address);
                }
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or NetworkInformationException) { }
            return results;
        }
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
        get { lock (gate) return CompanionRouting.Resolve(settings.CompanionSource, settings.ProductionAddress, settings.RemoteAddress); }
    }

    internal async Task<SourceChange> SelectSourceAsync(string source, string? detected = null)
    {
        await operations.WaitAsync();
        try
        {
            var next = CompanionRouting.Resolve(source, settings.ProductionAddress, detected ?? settings.RemoteAddress);
            try
            {
                await CompanionRouting.VerifyAsync(next);
            }
            catch (HttpRequestException ex) when (source == "wsl" &&
                ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
            {
                if (settings.Airgetlam is null)
                    throw new InvalidOperationException("Run Local WSL 2 setup on this PC first.");
                var viewer = await ControlLockedAsync(WslAirgetlam.Id, "start");
                if (viewer.State != "running")
                    throw new InvalidOperationException(viewer.Error ?? "Debian viewer failed to start.");
                await CompanionRouting.VerifyAsync(next);
            }
            var targets = Entries().Where(CompanionRouting.Supports).Select(Status).ToArray();
            lock (gate)
            {
                var saved = settings.CompanionSource;
                var previousAddress = settings.RemoteAddress;
                if (source == "remote") settings.RemoteAddress = next.Address!;
                var configured = settings.ProductionConfigured;
                settings.ProductionConfigured |= source == "production" || saved == "production";
                settings.CompanionSource = source;
                try { SettingsStore.Save(settings); }
                catch { settings.RemoteAddress = previousAddress; settings.CompanionSource = saved; settings.ProductionConfigured = configured; throw; }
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
        foreach (var (key, label) in new[] { ("wsl", "WSL 2"), ("production", "Production VM"), ("remote", "Separate machine"), ("default", "App defaults") })
        {
            if (key == "remote" && settings.RemoteAddress.Length == 0) continue;
            var choice = CompanionRouting.Resolve(key, settings.ProductionAddress, settings.RemoteAddress);
            AddChoice(key, label, choice);
        }
        void AddChoice(string key, string label, SourceSelection choice, string? detected = null)
        {
            var item = new MenuItem { Header = label + (choice.Address is null ? "" : "   " + choice.Address),
                IsChecked = detected == null && settings.CompanionSource == key };
            item.Click += async (_, _) =>
            {
                if (busy || MessageBox.Show(this,
                    $"Use {label} {choice.Address} for all companions? {(key == "wsl" ? "Nuadha will start the local Debian viewer if stopped. " : "")}Running companions will restart. Save changes first.",
                    "Switch Airgetlam source", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                busy = true;
                try
                {
                    Refresh();
                    FooterMessage = "Checking the selected source and restarting companions…";
                    var change = await manager.SelectSourceAsync(key, detected);
                    FooterMessage = change.Errors.Length == 0 ? $"Source saved. Restarted {change.Restarted.Length} companions."
                        : "Source saved. Check these companions: " + string.Join(" / ", change.Errors);
                }
                catch (Exception ex) { FooterMessage = $"Switch failed. Current source: {manager.Selection.Address ?? "App defaults"}. {ex.Message}"; }
                finally { busy = false; Refresh(); }
            };
            bool configured = settings.CompanionSource == key || key switch
            {
                "wsl" => settings.Airgetlam != null,
                "production" => settings.ProductionConfigured || choice.Address != Settings.DefaultProduction,
                _ => true
            };
            if (!configured)
            {
                item.Visibility = Visibility.Collapsed;
                _ = RevealIfDetectedAsync(item, choice);
            }
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var setup = new MenuItem { Header = "Set up a source..." };
        setup.Click += (_, _) => ShowInstallWizard(this);
        menu.Items.Add(setup);
        var search = new MenuItem { Header = "Searching LAN...", IsEnabled = false };
        menu.Items.Add(search);
        menu.IsOpen = true;
        _ = FindSources();

        async Task FindSources()
        {
            try
            {
                var found = await CompanionRouting.DiscoverAsync();
                if (!menu.IsOpen) return;
                search.Header = found.Length == 0 ? "No LAN replies" : "Detected on LAN";
                foreach (var address in found)
                    if (address != settings.RemoteAddress && address != settings.ProductionAddress)
                        AddChoice("remote", "Airgetlam", CompanionRouting.Resolve("remote", "", address), address);
                if (menu.Items[menu.Items.Count - 1] == search && found.Length > 0) menu.Items.Remove(search);
            }
            catch (Exception) { search.Header = "LAN discovery unavailable"; }
        }

        static async Task RevealIfDetectedAsync(MenuItem item, SourceSelection choice)
        {
            try { await CompanionRouting.VerifyAsync(choice); }
            catch (Exception) { return; }
            item.Visibility = Visibility.Visible;
        }
    }
}
