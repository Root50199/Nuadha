using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Nuadha;

public partial class MainWindow
{
    private sealed record HyperVStatus(string Edition, string Feature, bool FirmwareVirtualization,
        bool HypervisorRunning, bool SwitchCommands, bool ServiceRunning, bool MirrorCommands);

    private static string WindowsPowerShell => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    private async void HyperVSetupClicked(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        var dialog = new Window
        {
            Owner = this, Title = "Hyper-V setup", Width = 610,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel
        };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        var check = new Button { Content = "Check this PC again", Margin = new Thickness(0, 4, 0, 0) };
        var enable = new Button { Content = "Enable Hyper-V (administrator)", Margin = new Thickness(0, 4, 0, 0),
            Visibility = Visibility.Collapsed };
        var help = new Button { Content = "Open Microsoft's Hyper-V setup guide", Margin = new Thickness(0, 4, 0, 0) };
        var search = new Button { Content = "Search for Hyper-V setup help", Margin = new Thickness(0, 4, 0, 0) };
        string windows = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
        string searchQuery = $"{windows} Hyper-V setup troubleshooting";
        search.Click += (_, _) => Process.Start(new ProcessStartInfo(
            "https://www.google.com/search?q=" + Uri.EscapeDataString(searchQuery))
        { UseShellExecute = true });
        var mirrors = new ComboBox { DisplayMemberPath = nameof(MirrorAdapter.Display), Visibility = Visibility.Collapsed };
        var configure = new Button { Content = "Configure selected mirror (administrator)",
            Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        mirrors.SelectionChanged += (_, _) =>
        {
            configure.IsEnabled = mirrors.SelectedItem is MirrorAdapter candidate &&
                !(candidate.Source && candidate.Destination == "Destination") && candidate.Destination != "Source";
        };
        panel.Children.Add(status);
        panel.Children.Add(mirrors);
        panel.Children.Add(configure);
        var inspect = new Button { Content = "Check mirror settings as administrator",
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        panel.Children.Add(inspect);
        bool useElevatedInspection = false;
        panel.Children.Add(check);
        panel.Children.Add(enable);
        panel.Children.Add(help);
        panel.Children.Add(search);

        async Task RefreshAsync()
        {
            check.IsEnabled = false;
            enable.Visibility = Visibility.Collapsed;
            mirrors.Visibility = configure.Visibility = inspect.Visibility = Visibility.Collapsed;
            status.Text = "Checking Windows edition, virtualization, and Hyper-V tools…";
            try
            {
                if (!File.Exists(WindowsPowerShell))
                {
                    status.Text = "Windows PowerShell 5.1 is missing. It normally comes with Windows 10 and 11. Restore the built-in component, then check again.";
                    search.Content = "Search for Windows PowerShell repair help";
                    searchQuery = $"{windows} restore missing built-in Windows PowerShell 5.1 powershell.exe";
                    return;
                }
                var state = await ProbeHyperVAsync();
                var ready = state.HypervisorRunning && state.SwitchCommands && state.ServiceRunning && state.MirrorCommands;
                bool home = state.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
                string build = $"build {Environment.OSVersion.Version.Build}";
                (string searchLabel, string query) = (ready, home, state.FirmwareVirtualization || state.HypervisorRunning) switch
                {
                    (true, _, _) => ("Search for virtual switch mirroring help", $"{windows} Hyper-V external virtual switch port mirroring"),
                    (_, _, false) => ("Search for firmware virtualization help", $"{windows} enable Intel VT-x AMD-V virtualization in UEFI"),
                    (_, true, _) => ("Search for Hyper-V on this Windows Home build", $"{windows} Home {build} Hyper-V PowerShell VM management enable"),
                    _ => ("Search for Hyper-V troubleshooting", $"{windows} {build} {state.Edition} Hyper-V {state.Feature} VMMS PowerShell troubleshooting")
                };
                search.Content = searchLabel;
                searchQuery = query;
                string next;
                if (ready)
                {
                    MirrorAdapter[] adapters;
                    try { adapters = await GetMirrorAdaptersAsync(useElevatedInspection); }
                    catch when (!useElevatedInspection)
                    {
                        inspect.Visibility = Visibility.Visible;
                        status.Text = "Hyper-V is running. Windows requires administrator access to inspect its switches. The check reads the current settings.";
                        return;
                    }
                    mirrors.ItemsSource = adapters;
                    mirrors.SelectedItem = adapters.FirstOrDefault(adapter => adapter.Source && adapter.Destination == "Destination")
                        ?? (adapters.Length == 1 ? adapters[0] : null);
                    if (adapters.Length > 0)
                    {
                        mirrors.Visibility = configure.Visibility = Visibility.Visible;
                        next = "Choose the Airgetlam VM adapter to inspect. After setup, verify that Airgetlam receives traffic.";
                    }
                    else
                        next = "Connect the Airgetlam VM to an existing external Hyper-V switch, then check again.";
                }
                else if (state.Feature is "EnablePending")
                    next = "Windows needs a restart to finish enabling Hyper-V. Restart, then reopen this page.";
                else if (home)
                    next = "Windows Home has no supported Hyper-V role installer. If you already have a working manual setup, restart if needed and check again here. You can also use a remote Airgetlam installation.";
                else if (!state.FirmwareVirtualization && !state.HypervisorRunning)
                    next = "Windows could not confirm hardware virtualization. Check whether Intel VT-x or AMD-V is enabled in your PC's firmware, then check again.";
                else if (state.Feature == "Enabled")
                    next = "Hyper-V is enabled, but the VM service or switch tools are unavailable. Restart Windows, then check again.";
                else
                {
                    next = "Enable Hyper-V, restart Windows when the installation finishes, then reopen this page.";
                    enable.Visibility = Visibility.Visible;
                }

                status.Text = $"Windows edition: {state.Edition}\nHyper-V feature: {state.Feature}\n" +
                    $"Hyper-V VM service: {(state.ServiceRunning ? "Running" : "Unavailable")}\n" +
                    $"Virtual switch and mirror tools: {(state.SwitchCommands && state.MirrorCommands ? "Available" : "Unavailable")}\n\n{next}";
            }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                status.Text = "Administrator access was cancelled. You can run the mirror check again.";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { check.IsEnabled = true; }
        }

        configure.Click += async (_, _) =>
        {
            if (mirrors.SelectedItem is not MirrorAdapter target)
                return;
            if (System.Windows.MessageBox.Show(dialog,
                $"Enable external-port mirroring on {target.Switch} and make {target.Vm} / {target.Adapter} a mirror destination?",
                "Confirm Hyper-V mirror", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            configure.IsEnabled = check.IsEnabled = mirrors.IsEnabled = false;
            try
            {
                await ConfigureMirrorAsync(target);
                await RefreshAsync();
                var selected = (mirrors.ItemsSource as MirrorAdapter[])?.FirstOrDefault(candidate =>
                    candidate.Vm == target.Vm && candidate.Adapter == target.Adapter && candidate.Switch == target.Switch);
                if (selected is not null)
                    mirrors.SelectedItem = selected;
                if (selected is not { Source: true, Destination: "Destination" })
                    status.Text = "Windows did not confirm both mirror settings. Check this PC again.";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally
            {
                check.IsEnabled = mirrors.IsEnabled = true;
                configure.IsEnabled = mirrors.SelectedItem is MirrorAdapter current &&
                    !(current.Source && current.Destination == "Destination") && current.Destination != "Source";
            }
        };
        inspect.Click += async (_, _) =>
        {
            useElevatedInspection = true;
            try { await RefreshAsync(); }
            finally
            {
                if (mirrors.Visibility != Visibility.Visible)
                {
                    useElevatedInspection = false;
                    inspect.Visibility = Visibility.Visible;
                }
            }
        };
        check.Click += async (_, _) =>
        {
            useElevatedInspection = false;
            await RefreshAsync();
        };
        dialog.Loaded += async (_, _) => await RefreshAsync();
        help.Click += (_, _) => Process.Start(new ProcessStartInfo(
            "https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/get-started/Install-Hyper-V")
        { UseShellExecute = true });

        enable.Click += async (_, _) =>
        {
            enable.IsEnabled = false;
            check.IsEnabled = false;
            try
            {
                var start = new ProcessStartInfo(WindowsPowerShell)
                {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
                };
                start.Arguments = "-NoProfile -NonInteractive -Command \"try { " +
                    "Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V -All -NoRestart -ErrorAction Stop | Out-Null; " +
                    "exit 0 } catch { exit 1 }\"";
                using var process = Process.Start(start) ?? throw new IOException("Could not start Hyper-V setup.");
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                    throw new IOException("Windows could not enable Hyper-V. Open the setup guide or check this PC again.");
                enable.Visibility = Visibility.Collapsed;
                status.Text = "Windows enabled Hyper-V. Restart the PC when ready, then reopen this page to verify the VM service and tools.";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { enable.IsEnabled = true; check.IsEnabled = true; }
        };

        dialog.ShowDialog();
    }

    private static async Task<HyperVStatus> ProbeHyperVAsync()
    {
        const string command = """
            $edition = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').EditionID
            $feature = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending' -ErrorAction SilentlyContinue
            $optional = Get-CimInstance Win32_OptionalFeature -Filter "Name = 'Microsoft-Hyper-V'" -ErrorAction SilentlyContinue
            $service = Get-Service vmms -ErrorAction SilentlyContinue
            $computer = Get-CimInstance Win32_ComputerSystem
            $processor = Get-CimInstance Win32_Processor | Select-Object -First 1
            $featureState = if ($feature -and $optional.InstallState -eq 1 -and $service.Status -ne 'Running') { 'EnablePending' }
                elseif ($optional.InstallState -eq 1) { 'Enabled' }
                elseif ($optional.InstallState -eq 2) { 'Disabled' }
                else { 'Unavailable' }
            [pscustomobject]@{
                Edition = [string]$edition
                Feature = $featureState
                FirmwareVirtualization = [bool]$processor.VirtualizationFirmwareEnabled
                HypervisorRunning = [bool]$computer.HypervisorPresent
                SwitchCommands = [bool](Get-Command Get-VMSwitch -ErrorAction SilentlyContinue)
                ServiceRunning = $service.Status -eq 'Running'
                MirrorCommands = [bool](Get-Command Get-VMSystemSwitchExtensionPortFeature -ErrorAction SilentlyContinue) -and
                    [bool](Get-Command Add-VMSwitchExtensionPortFeature -ErrorAction SilentlyContinue) -and
                    [bool](Get-Command Set-VMNetworkAdapter -ErrorAction SilentlyContinue)
            } | ConvertTo-Json -Compress
            """;
        return JsonSerializer.Deserialize<HyperVStatus>(await RunWindowsPowerShellAsync(command)) ??
            throw new IOException("Windows did not return Hyper-V diagnostics.");
    }

    private static async Task<string> RunWindowsPowerShellAsync(string command)
    {
        var start = new ProcessStartInfo(WindowsPowerShell)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not check Hyper-V.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException((await errors).Trim());
        return await output;
    }
}

