using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace Nuadha;

internal record ReaderAdapter(string Mac, string Address, bool Gateway)
{
    internal static ReaderAdapter Choose(IEnumerable<ReaderAdapter> adapters, string? saved)
    {
        var all = adapters.ToArray();
        var matches = all.Where(a => a.Mac == saved).ToArray();
        if (matches.Length == 1) return matches[0];
        var routes = all.Where(a => a.Gateway).ToArray();
        if (routes.Length == 1) return routes[0];
        throw new IOException("No unique active connection. Connect the saved adapter or Shift-click WSL reader to select one.");
    }

    internal static ReaderAdapter Detect(string? saved) => Choose(
        from nic in NetworkInterface.GetAllNetworkInterfaces()
        where nic.OperationalStatus == OperationalStatus.Up && nic.GetPhysicalAddress().GetAddressBytes().Length == 6
        let info = nic.GetIPProperties()
        from ip in info.UnicastAddresses
        where ip.Address.AddressFamily == AddressFamily.InterNetwork
        select new ReaderAdapter(nic.GetPhysicalAddress().ToString(), ip.Address.ToString(),
            info.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)), saved);
}

public partial class MainWindow
{
    private int readerMisses;
    private DateTime retryReader;
    private bool readerDenied;
    private string? readerProblem;
    private bool LocalFeed => settings.CompanionSource == "wsl" && settings.Airgetlam != null &&
        settings.PendingSetup == null && IsLoaded && !busy && !updatingViewers;

    private static async Task<bool> TapReady() =>
        await Debian("test -e /sys/class/net/pktmon0 && echo ready || echo waiting") == "ready";

    private static async Task StartReader(string mac, string ip)
    {
        var python = await ReaderPython() ?? throw new IOException("Packet Monitor needs a system installation of 64-bit Python 3.10 or later.");
        using var reader = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("Nuadha.PacketFeed.py")!);
        var start = new ProcessStartInfo(python) { UseShellExecute = !IsAdministrator, CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        if (!IsAdministrator) start.Verb = "runas";
        foreach (var arg in new[]{"-I","-S","-c",reader.ReadToEnd(),mac,ip}) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not launch Packet Monitor reader.");
        for (int i=0; i<30; i++)
        {
            await Task.Delay(1000);
            var health = ReaderState();
            if (health.StartsWith("Reader failed")) throw new IOException(health);
            if (health.StartsWith("Running") && await TapReady()) return;
            if (process.HasExited) break;
        }
        throw new IOException("Packet Monitor reader did not create pktmon0. Check for another Packet Monitor session.");
    }

    internal static bool RecoveryActive(JsonElement root)
    {
        bool active = root.GetProperty("running").GetBoolean();
        var next = root.GetProperty("next");
        if (active && !JsonElement.DeepEquals(root.GetProperty("settings"), next))
            throw new IOException("Capture has pending settings. Apply or discard them before restoring Packet Monitor.");
        if (next.GetProperty("device").GetString() != "pktmon0")
            throw new IOException("Another capture adapter is selected. Left it unchanged.");
        return active;
    }

    internal static bool NeedsReader(bool auto, bool stopped, bool offline, bool feed, bool running, bool failed, bool healthy) =>
        auto && !stopped && (offline || feed && (running ? !healthy : failed));

    private async Task CheckReader(bool offline, bool running, bool failed, bool feed)
    {
        if (!LocalFeed || controllingCapture) return;
        if (readerDenied && !(running && ReaderState().StartsWith("Running")))
        {
            CaptureConnection.Text = readerProblem;
            return;
        }
        if (!NeedsReader(settings.Airgetlam!.ResumeCapture, settings.ReaderStopped, offline, feed,
            running, failed, running && ReaderState().StartsWith("Running")))
        {
            readerMisses = 0;
            readerDenied = false;
            readerProblem = null;
            return;
        }
        if (++readerMisses >= 2 && DateTime.UtcNow >= retryReader)
            await RepairReader(offline, running);
        if (readerProblem != null) CaptureConnection.Text = readerProblem;
    }

    private async Task RepairReader(bool offline, bool running, bool manual = false)
    {
        if (!LocalFeed || controllingCapture) return;
        controllingCapture = true;
        CaptureStart.IsEnabled = CaptureStop.IsEnabled = CaptureRestart.IsEnabled = false;
        try
        {
            if (offline)
            {
                var config = await Debian("home=/root; if test -e /opt/airgetlam/.nuadha-release; then home=/var/lib/nuadha-airgetlam; fi; cat \"$home/.config/Airgetlam/capture-options.json\"");
                using var saved = JsonDocument.Parse(config);
                if (!LocalFeed) return;
                if (saved.RootElement.GetProperty("device").GetString() != "pktmon0")
                {
                    if (manual)
                    {
                        var viewer = await manager.ControlAsync(WslAirgetlam.Id,"start");
                        FooterMessage = viewer.Error ?? "WSL viewer started.";
                    }
                    return;
                }
            }
            CaptureState.Text = "Checking WSL Packet Monitor reader...";
            bool replaced = !await TapReady();
            if (replaced)
            {
                if (ReaderState() is "Starting" || ReaderState().StartsWith("Reconnecting")) return;
                var nic = ReaderAdapter.Detect(settings.ReaderMac);
                if (!LocalFeed) return;
                CaptureState.Text = "Restoring Packet Monitor on " + nic.Address + "...";
                // Do not prompt for elevation repeatedly if Windows refuses or the reader exits.
                try { await StartReader(BitConverter.ToString(Convert.FromHexString(nic.Mac)), nic.Address); }
                catch
                {
                    if (!IsAdministrator) readerDenied = true;
                    throw;
                }
                settings.ReaderMac = nic.Mac;
                SettingsStore.Save(settings);
            }
            else if (running)
            {
                readerProblem = null;
                FooterMessage = "pktmon0 is present and capture is running.";
                return;
            }
            if (!LocalFeed) return;
            CaptureState.Text = "Connecting Airgetlam to pktmon0...";
            if (offline)
            {
                var result = await manager.ControlAsync(WslAirgetlam.Id,"start");
                if (result.State != "running") throw new IOException(result.Error ?? "WSL viewer did not start.");
            }
            const string api = WslAirgetlam.Viewer + "api/v2/";
            async Task<bool> Active()
            {
                using var doc = JsonDocument.Parse(await captureHttp.GetStringAsync(api+"connection"));
                return RecoveryActive(doc.RootElement);
            }
            if (!LocalFeed) return;
            if (await Active() && LocalFeed && running && replaced)
            {
                using var stop = await captureHttp.DeleteAsync(api+"capture");
                stop.EnsureSuccessStatusCode();
                for (int i=0; await Active(); i++)
                {
                    if (i>=30) throw new IOException("Still waiting for the previous capture to stop.");
                    await Task.Delay(150);
                }
            }
            if (!LocalFeed) return;
            if (!await Active())
            {
                using var start = await captureStartHttp.PostAsync(api+"capture",null);
                if (!start.IsSuccessStatusCode) throw new IOException(await start.Content.ReadAsStringAsync());
            }
            if (!await Active()) throw new IOException("Packet Monitor is ready but capture is stopped.");
            readerProblem = null;
            readerMisses = 0;
            FooterMessage = "WSL capture restored.";
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            readerDenied = true;
            readerProblem = "Reader elevation cancelled. Select WSL reader to retry.";
        }
        catch (Exception e) { readerProblem = "WSL recovery: " + e.GetBaseException().Message; }
        finally
        {
            retryReader = DateTime.UtcNow.AddSeconds(45);
            controllingCapture = false;
            CaptureState.Text = readerProblem ?? "Refreshing WSL capture status...";
            CaptureStart.IsEnabled = !running;
            CaptureStop.IsEnabled = running;
        }
    }
}
