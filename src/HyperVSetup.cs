using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Nuadha;

public partial class MainWindow
{
    private sealed record HyperVStatus(string Edition, string Feature, bool FirmwareVirtualization,
        bool HypervisorRunning, bool SwitchCommands, bool ServiceRunning, bool MirrorCommands, string ServiceState, string StartMode, uint ExitCode, string Platform, string Boot, string Diagnostics, HostService[] Hosts);
    private sealed record HostService(string Name, string State, string Mode, string Blocked);

    private static string WindowsPowerShell => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    private void HyperVSetupClicked(object sender, RoutedEventArgs e) => ShowHyperSetup(Window.GetWindow((Button)sender) ?? this);

    private Button HyperVGuide(Window owner)
    {
        var button = new Button { Content="After enabling Hyper-V  /  Illustrated VM and mirror setup" };
        button.Click += (_,_) =>
        {
            var steps = new StackPanel { Margin=new Thickness(16) };
            var guide = new Window { Title="Nuadha  /  Hyper-V capture VM", Owner=owner,
                Width=Math.Min(800,SystemParameters.WorkArea.Width), Height=Math.Min(760,SystemParameters.WorkArea.Height),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Content=new ScrollViewer { Content=steps, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } };
            void Step(string title, string text, params string[] pictures)
            {
                steps.Children.Add(new TextBlock { Text=title, FontSize=18, Margin=new Thickness(0,16,0,6), TextWrapping=TextWrapping.Wrap });
                steps.Children.Add(new TextBlock { Text=text, FontSize=14, TextWrapping=TextWrapping.Wrap });
                foreach(var picture in pictures)
                    steps.Children.Add(new Expander { Header="Show screenshot  /  "+picture, Margin=new Thickness(0,6,0,0),
                        Content=new Image { Source=new System.Windows.Media.Imaging.BitmapImage(
                            new Uri("pack://application:,,,/HyperVGuide/"+picture+".png")), StretchDirection=StretchDirection.DownOnly } });
            }
            Step("Host  /  Connect the game network",
                "Open Hyper-V Manager and select this PC. In Virtual Switch Manager reuse the external switch on your game connection. If none exists, choose External > Create Virtual Switch. Name it Parser Switch, select the physical game adapter and keep management OS sharing enabled. Apply locally when a brief network interruption is safe.", "External","Switch");
            Step("Host  /  Create or reuse the capture VM",
                "With one external switch and the Default Switch, use Create new VM from ISO in the installation wizard. Otherwise use Hyper-V Manager > New > Virtual Machine. Choose Generation 2, 4 GB RAM, Default Switch, a 64 GB virtual disk and your Windows or Linux x64 ISO. Set two processors under Settings. For signed Linux media choose the Microsoft UEFI Certificate Authority template under Security.", "Processor");
            Step("Host  /  Mirror traffic",
                "Keep the first adapter on Default Switch for management. Quick setup adds Monitor automatically. For manual setup use Settings > Add Hardware > Network Adapter and connect this second adapter to Parser Switch. In Nuadha check this PC again, select that external adapter and configure the mirror. Nuadha sets the switch source and VM destination. Verify Destination under Advanced Features on the second adapter.", "Adapter","Destination");
            Step("Guest  /  Install the operating system",
                "Choose Connect > Start. Click inside the console and press a key at the DVD prompt. Install onto the new virtual disk, eject the ISO under Media > DVD Drive and install guest updates.", "Boot");
            Step("Guest  /  Verify capture",
                "On Windows install Npcap inside the guest with WinPcap API compatibility. Linux skips this step. Follow the wizard\u2019s guest instructions to start Airgetlam. Select the mirrored adapter for capture and use the management IP to connect Nuadha. Verify traffic in both directions while playing on the host.", "Npcap");
            ThemeSettings(guide);
            guide.ShowDialog();
        };
        return button;
    }

    private void ShowHyperSetup(Window? owner)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        var dialog = new Window
        {
            Owner = owner, Title = IsAdministrator ? "Hyper-V setup (Administrator)" : "Hyper-V setup", Width = 610,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner,
            MaxHeight = SystemParameters.WorkArea.Height, Content = new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto }
        };
        ThemeSettings(dialog);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        var check = new Button { Content = "Check this PC again", Margin = new Thickness(0, 4, 0, 0) };
        var enable = new Button { Content = "Enable Hyper-V (administrator)", Margin = new Thickness(0, 4, 0, 0),
            Visibility = Visibility.Collapsed };
        var help = HyperVGuide(dialog);
        var manual = new Button { Content="Search Google for manual Hyper-V enablement", Visibility=Visibility.Collapsed };
        string activationQuery = "";
        var search = new Button { Content = "Search for Hyper-V setup help", Margin = new Thickness(0, 4, 0, 0) };
        string windows = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
        string searchQuery = $"{windows} Hyper-V setup troubleshooting";
        using var bios = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        var model = string.Join(" ", new[]{"SystemManufacturer","SystemProductName","BaseBoardProduct"}
            .Select(k=>bios?.GetValue(k) as string).Where(s=>!string.IsNullOrWhiteSpace(s) &&
                s!="System Product Name" && s!="To be filled by O.E.M.").Distinct());
        void Google(string query) {
            var terms=(model+" "+query).Trim();
            if(MessageBox.Show(dialog,"Search Google for the following terms?\n\n"+terms,"Hyper-V help",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            try { Process.Start(new ProcessStartInfo("https://www.google.com/search?q="+Uri.EscapeDataString(terms)){UseShellExecute=true}); }
            catch(Exception ex){status.Text=ex.Message;}
        }
        search.Click += (_,_)=>Google(searchQuery);
        manual.Click += (_,_)=>Google(activationQuery);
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
        bool NeedsRestart()=>RestartSetup(dialog,"hyper");
        var diagnose = new Button { Content="Check hypervisor boot setting (administrator)", Margin=new Thickness(0,4,0,0) };
        var repair = new Button { Margin=new Thickness(0,4,0,0) };
        string? boot = null;
        bool disabled = false;
        panel.Children.Add(diagnose);
        var serviceActions = new StackPanel();
        panel.Children.Add(serviceActions);
        panel.Children.Add(repair);
        panel.Children.Add(check);
        panel.Children.Add(enable);
        panel.Children.Add(help);
        panel.Children.Add(manual);
        panel.Children.Add(search);

        async Task RefreshAsync()
        {
            serviceActions.Children.Clear();
            help.Visibility = manual.Visibility = Visibility.Collapsed;
            check.IsEnabled = false;
            repair.Visibility = diagnose.Visibility = Visibility.Collapsed;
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
                var compute = state.Hosts.Single(s=>s.Name=="vmcompute");
                bool blocked = compute.Mode=="Disabled" || compute.Blocked.Length>0;
                var summary = string.Join("\n", state.Hosts.Select(s=>
                    $"{s.Name}: {s.State}   Startup: {s.Mode}" + (s.Blocked.Length>0 ? $"   Disabled dependencies: {s.Blocked}" : "")));
                foreach(var svc in state.Hosts)
                {
                    if(svc.Name is not ("vmcompute" or "HvHost" or "hns"))continue;
                    bool restore = svc.Mode=="Disabled";
                    bool retry = svc.Name=="vmcompute" && svc.State=="Stopped" && state.ServiceState=="Stopped" && state.HypervisorRunning;
                    if(!restore && !retry)continue;
                    string label = svc.Name switch { "vmcompute"=>"Hyper-V Host Compute", "HvHost"=>"HV Host", _=>"Host Network Service" };
                    bool startNow = svc.Name=="vmcompute" && state.HypervisorRunning && svc.State=="Stopped" && svc.Blocked.Length==0;
                    string action = restore ? "Set "+label+" to Manual"+(startNow?" and start it":"") : "Start "+label;
                    var button=new Button {Content=action+" (administrator)",Margin=new Thickness(0,4,0,0)};
                    serviceActions.Children.Add(button);
                    button.Click+=async (_,_)=>{
                        if(NeedsRestart())return;
                        if(MessageBox.Show(dialog,action+" ("+svc.Name+")?"+(startNow?" Windows may also start required dependencies.":"")+
                            "\nNo other startup types will change.","Hyper-V services",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                        panel.IsEnabled=false;
                        try {
                            string script="$ErrorActionPreference='Stop'; try { $s=Get-Service -Name "+svc.Name+"; "+
                                (restore?"if($s.StartType -eq 'Disabled'){Set-Service -Name $s.Name -StartupType Manual}; ":"")+
                                (startNow?"Start-Service -Name $s.Name; ":"")+"exit 0 } catch {exit 1}";
                            int result=await RunElevatedHyperVAsync(script);
                            await RefreshAsync();
                            if(result!=0)status.Text+="\nWindows could not complete the repair for "+svc.Name+". Check its startup type and the System log.";
                        } catch(Exception ex){status.Text=ex.Message;}
                        finally{panel.IsEnabled=true;}
                    };
                }
                string launch = boot ?? state.Boot;
                disabled = state.StartMode == "Disabled";
                if (state.Feature == "Enabled" && !state.HypervisorRunning && launch == "Unknown")
                    diagnose.Visibility = Visibility.Visible;
                if (!blocked && state.HypervisorRunning && state.ServiceState == "Stopped" && state.StartMode is "Auto" or "Manual" or "Disabled")
                {
                    repair.Content = disabled ? "Set VM Management to Automatic and start it (administrator)" : "Start VM Management (administrator)";
                    repair.Visibility = Visibility.Visible;
                }
                var ready = !blocked && state.HypervisorRunning && state.SwitchCommands && state.ServiceRunning && state.MirrorCommands;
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
                activationQuery = $"how to enable Hyper-V on {windows} {(home?"Home":state.Edition)} {build} missing Windows Features Hyper-V Manager";
                help.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
                string next;
                if (ready)
                {
                    MirrorAdapter[] adapters;
                    try { adapters = await GetMirrorAdaptersAsync(); }
                    catch when (!IsAdministrator)
                    {
                        inspect.Visibility = Visibility.Visible;
                        status.Text = summary+"\nHyper-V is running. Windows requires administrator access to inspect its switches. The check reads the current settings.";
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
                else if (state.Feature == "Enabled" && state.Platform == "Disabled")
                    next = "The Hyper-V hypervisor component is disabled. Open Windows Features and enable Hyper-V > Hyper-V Platform > Hyper-V Hypervisor.";
                else if (state.Feature == "Enabled" && !state.HypervisorRunning && launch == "Off")
                    next = "The current Windows boot entry explicitly disables the hypervisor. If intentional, keep it disabled and use another PC. Otherwise review the boot configuration before changing it to Auto.";
                else if (state.Feature == "Enabled" && !state.HypervisorRunning && !state.FirmwareVirtualization)
                    next = "Windows cannot confirm firmware virtualization. Check Intel VT-x or AMD SVM in UEFI and check the boot setting below.";
                else if (state.Feature == "Enabled" && !state.HypervisorRunning)
                    next = launch == "Unknown" ? "The hypervisor is not running. Check the boot setting below to see if launch was disabled." :
                        "The hypervisor did not start. Check Hyper-V-Hypervisor events in the System log and verify firmware virtualization.";
                else if (state.Feature=="Enabled" && blocked)
                {
                    next = compute.Mode=="Disabled" ? "Hyper-V Host Compute is disabled. Restore it below, then start VM Management if it remains stopped." :
                        "A required Host Compute dependency is disabled. Check the named dependency in Windows before starting vmcompute.";
                    searchQuery = $"{windows} Hyper-V vmcompute disabled service";
                }
                else if (disabled)
                    next = "VM Management is disabled. A restart alone will leave it disabled.";
                else if (state.ServiceState == "Stopped" && state.ExitCode is 0x8007000E or 14)
                {
                    next = "VM Management returned an allocation error. Check Host Compute first, then check Task Manager > Performance > Memory > Committed. If close to the limit, free memory and check the paging file before retrying.";
                    searchQuery = $"{windows} Hyper-V vmms 0x8007000E memory allocation failure";
                }
                else if (state.ServiceState == "Stopped")
                    next = "VM Management is installed but stopped. Start it below. If it fails, inspect Hyper-V-VMMS > Admin in Event Viewer.";
                else if (state.Feature == "Enabled" && state.ServiceState == "Missing")
                    next = "VM Management is missing. Check Hyper-V Platform > Hyper-V Services in Windows Features.";
                else if (state.Feature == "Enabled" && !state.ServiceRunning)
                    next = "Check the vmms service in Services. Windows may be changing its state or restricting access.";
                else if (home)
                    next = "Nuadha cannot enable Hyper-V automatically on this Home installation. Manual methods are unsupported and may vary by build. Review the search below, then check this PC again.";
                else if (!state.FirmwareVirtualization && !state.HypervisorRunning)
                    next = "Windows could not confirm hardware virtualization. Check whether Intel VT-x or AMD-V is enabled in your PC's firmware, then check again.";
                else if (state.Feature == "Enabled")
                    next = "Enable Hyper-V Management Tools > Hyper-V Module for Windows PowerShell in Windows Features.";
                else if (state.Feature != "Disabled")
                    next = "Windows did not report an installable Hyper-V feature. Check the manual setup options for your build below.";
                else
                {
                    next = "Enable Hyper-V, restart Windows when the installation finishes, then reopen this page.";
                    enable.Visibility = Visibility.Visible;
                }

                if (!ready && enable.Visibility != Visibility.Visible && state.Feature != "Enabled")
                    manual.Visibility = Visibility.Visible;
                status.Text = $"Windows edition: {state.Edition}\nHyper-V feature: {state.Feature}\n" +
                    $"Hypervisor component: {state.Platform}   Running: {(state.HypervisorRunning ? "Yes" : "No")}   Boot launch: {launch}\n" +
                    $"VM Management (vmms): {state.ServiceState}   Startup: {state.StartMode}" +
                    (state.ExitCode == 0 ? "" : $"   Windows exit code: {state.ExitCode} (0x{state.ExitCode:X8})") + "\n" +
                    summary + "\n" +
                    $"Virtual switch and mirror tools: {(state.SwitchCommands && state.MirrorCommands ? "Available" : "Unavailable")}\n\n{next}\n{state.Diagnostics}";
            }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                status.Text = "Administrator access was cancelled. You can run the mirror check again.";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { check.IsEnabled = true; }
        }

        async Task AdminCheck(bool start)
        {
            if(NeedsRestart())return;
            if(start && MessageBox.Show(dialog, disabled ? "Change the disabled vmms service to Automatic and start it? This can start VMs configured for automatic startup." :
                "Start vmms? This can start VMs configured for automatic startup.", "VM Management", MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            panel.IsEnabled=false;
            try
            {
                var code=await RunElevatedHyperVAsync(start ?
                    "$ErrorActionPreference='Stop'; try { "+(disabled?"Set-Service vmms -StartupType Automatic; ":"")+"Start-Service vmms; exit 0 } catch { exit 1 }" :
                    BootProbe + "\nif($launch -eq 'Off'){exit 10}; if($launch -eq 'Auto'){exit 11}; if($launch -eq 'Default'){exit 12}; exit 1");
                if(!start)boot=code switch {10=>"Off",11=>"Auto",12=>"Default",_=>"Unknown"};
                await RefreshAsync();
                if(start && code!=0)status.Text+="\nWindows could not start vmms. Check Hyper-V-VMMS > Admin in Event Viewer.";
                if(!start && code==1)status.Text+="\nWindows could not read the current boot entry.";
            }
            catch(Exception ex){status.Text=ex.Message;}
            finally{panel.IsEnabled=true;}
        }
        diagnose.Click+=async (_,_)=>await AdminCheck(false);
        repair.Click+=async (_,_)=>await AdminCheck(true);
        check.Click+=(_,_)=>boot=null;

        configure.Click += async (_, _) =>
        {
            if (mirrors.SelectedItem is not MirrorAdapter target)
                return;
            if(NeedsRestart())return;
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
        inspect.Click += (_,_)=>NeedsRestart();
        check.Click += async (_,_)=>await RefreshAsync();
        dialog.Loaded += async (_, _) => await RefreshAsync();
        enable.Click += async (_, _) =>
        {
            if(NeedsRestart())return;
            enable.IsEnabled = false;
            check.IsEnabled = false;
            try
            {
                var start = new ProcessStartInfo(WindowsPowerShell)
                {
                    UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
                };
                start.Arguments = "-NoProfile -NonInteractive -Command \"try { " +
                    "Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V -All -NoRestart -ErrorAction Stop | Out-Null; " +
                    "exit 0 } catch { exit 1 }\"";
                using var process = Process.Start(start) ?? throw new IOException("Could not start Hyper-V setup.");
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                    throw new IOException("Windows could not enable Hyper-V. Use the manual setup search below, then check this PC again.");
                enable.Visibility = Visibility.Collapsed;
                status.Text = "Windows enabled Hyper-V. Restart the PC when ready, then reopen this page to verify the VM service and tools.";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally {
                if(enable.Visibility==Visibility.Visible) manual.Visibility=Visibility.Visible;
                enable.IsEnabled = true; check.IsEnabled = true;
            }
        };

        dialog.ShowDialog();
    }

    private const string BootProbe = """
        $launch='Unknown'
        $entry = & "$env:SystemRoot\System32\bcdedit.exe" /enum '{current}' 2>$null
        if($LASTEXITCODE -eq 0){
            $launch='Default'
            foreach($line in $entry){if($line -match '^\s*hypervisorlaunchtype\s+(\S+)'){ $launch=$Matches[1] }}
        }
        """;

    private static async Task<HyperVStatus> ProbeHyperVAsync()
    {
        const string command = BootProbe + "\n" + """
            $edition = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').EditionID
            $platform = Get-CimInstance Win32_OptionalFeature -Filter "Name = 'Microsoft-Hyper-V-Hypervisor'" -ErrorAction SilentlyContinue
            $optional = Get-CimInstance Win32_OptionalFeature -Filter "Name = 'Microsoft-Hyper-V'" -ErrorAction SilentlyContinue
            $service=$null
            $serviceState='Unknown'
            try {
                $service=Get-CimInstance Win32_Service -Filter "Name='vmms'" -ErrorAction Stop
                $serviceState=if($service){$service.State}else{'Missing'}
            } catch { $serviceState='Query failed' }
            $hostsInfo = foreach($name in 'vmcompute','HvHost','hns'){
                $item=Get-Service -Name $name -ErrorAction SilentlyContinue
                $blocked=@()
                if($item){
                    $blocked=@($item.ServicesDependedOn | Where-Object {$_.StartType -eq 'Disabled'} | ForEach-Object {$_.Name})
                }
                [pscustomobject]@{
                    Name=$name
                    State=if($item){[string]$item.Status}else{'Not found or inaccessible'}
                    Mode=if($item){[string]$item.StartType}else{'Unknown'}
                    Blocked=$blocked -join ', '
                }
            }
            $details=''
            if($serviceState -eq 'Stopped' -and $service.ExitCode){
                $memory=Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory -ErrorAction SilentlyContinue
                if($memory.CommitLimit){
                    $details="Current memory commit: $([math]::Round($memory.CommittedBytes/1GB,1)) / $([math]::Round($memory.CommitLimit/1GB,1)) GB. Available RAM: $($memory.AvailableMBytes) MB."
                }
                $event=Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-Hyper-V-VMMS-Admin';Level=1,2;StartTime=(Get-Date).AddHours(-1)} -MaxEvents 1 -ErrorAction SilentlyContinue
                if($event){
                    $msg=([string]$event.Message -replace '\s+',' ').Trim()
                    $details+="`nVMMS event $($event.Id) at $($event.TimeCreated.ToString('t'))  "+$msg.Substring(0,[math]::Min(260,$msg.Length))
                }
            }
            $computer = Get-CimInstance Win32_ComputerSystem
            $processor = Get-CimInstance Win32_Processor | Select-Object -First 1
            $featureState = if ($optional.InstallState -eq 1) { 'Enabled' }
                elseif ($optional.InstallState -eq 2) { 'Disabled' }
                else { 'Unavailable' }
            [pscustomobject]@{
                Edition = [string]$edition
                Feature = $featureState
                FirmwareVirtualization = [bool]$processor.VirtualizationFirmwareEnabled
                HypervisorRunning = [bool]$computer.HypervisorPresent
                SwitchCommands = [bool](Get-Command Get-VMSwitch -ErrorAction SilentlyContinue)
                ServiceRunning = $serviceState -eq 'Running'
                ServiceState = $serviceState
                StartMode = if($service){[string]$service.StartMode}else{'Unknown'}
                ExitCode = [uint32]$service.ExitCode
                Diagnostics = $details
                Hosts = @($hostsInfo)
                Platform = switch($platform.InstallState){1{'Enabled'} 2{'Disabled'} default{'Unknown'}}
                Boot = $launch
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

