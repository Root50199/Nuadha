using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Nuadha;

public partial class MainWindow
{
    private static async Task<string?> PickDistribution(Window owner,bool linux)
    {
        var name=linux?"airgetlam":"airgetlam.exe";
        var bundled=Path.Combine(AppContext.BaseDirectory,"distribution",name);
        if(File.Exists(bundled))return bundled;
        try { return await ParserRelease.Fetch(linux); }
        catch(Exception e) when(e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException or System.ComponentModel.Win32Exception){
            var choice=MessageBox.Show(owner,"Automatic download failed. Download "+name+" and SHA256SUMS together.\n\nYes opens the release in your browser. No lets you choose a local copy. Cancel returns to setup.",
                "Get Airgetlam",MessageBoxButton.YesNoCancel);
            if(choice==MessageBoxResult.Cancel)return null;
            if(choice==MessageBoxResult.Yes)Process.Start(new ProcessStartInfo(ParserRelease.Page){UseShellExecute=true});
        }
        var picker=new OpenFileDialog{Title="Choose the trusted "+(linux?"Linux":"Windows")+" x64 release",Filter="Airgetlam|"+name};
        if(picker.ShowDialog(owner)!=true)return null;
        var file=AirgetlamProfile.Local(picker.FileName);
        if(Path.GetFileName(file)!=name)throw new IOException("Choose "+name);
        return file;
    }

    private static async Task<string> ReleaseDigest(string file)
    {
        var suffix="  "+Path.GetFileName(file);
        var manifest=Path.Combine(Path.GetDirectoryName(file)!,"SHA256SUMS");
        var digest=File.ReadLines(manifest).SingleOrDefault(s=>s.EndsWith(suffix,StringComparison.Ordinal))?.Split(' ')[0];
        using var input=File.OpenRead(file);
        var actual=Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input));
        if(!actual.Equals(digest,StringComparison.OrdinalIgnoreCase))throw new IOException("The file does not match SHA256SUMS. Obtain a matching release.");
        return actual.ToLowerInvariant();
    }

    private static string WslTool => Path.Combine(Environment.SystemDirectory, "wsl.exe");
    private static async Task<bool> ParserCurrent() =>
        await Debian("cd /opt/airgetlam 2>/dev/null && test -x airgetlam && { test ! -e .nuadha-release || echo \"$1  airgetlam\" | sha256sum --status -c -; } && echo yes || echo no",ParserRelease.LinuxDigest)=="yes";

    private static async Task<string> Debian(params string[] args)
    {
        var start = new ProcessStartInfo(WslTool) { UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardOutput=true, RedirectStandardError=true };
        foreach (var arg in new[]{"-d","Debian","-u","root","--exec","/bin/bash","-c",
            "set -eu; [[ $(uname -r) == *microsoft-standard-WSL2* && $(uname -m) == x86_64 ]] || { echo 'Requires Debian x64 on WSL 2' >&2; exit 1; }; "+WslCommands.BashScript(args[0]),"setup"}.Concat(args.Skip(1)))
            start.ArgumentList.Add(arg);
        using var proc = Process.Start(start)!;
        var output = proc.StandardOutput.ReadToEndAsync();
        var error = proc.StandardError.ReadToEndAsync();
        try { await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45)); }
        catch (TimeoutException) { proc.Kill(); throw; }
        if (proc.ExitCode != 0) throw new IOException((await error + await output).Replace("\0","").Trim() + " Check Debian and its installed files.");
        return (await output).Trim();
    }

    private static string[] Distros()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        if (key == null) return [];
        return key.GetSubKeyNames().Select(name => {
            using var d = key.OpenSubKey(name);
            return $"{d?.GetValue("DistributionName")} | WSL {d?.GetValue("Version")}";
        }).ToArray();
    }

    private const string WslRequirements = """
        $ErrorActionPreference='Stop'
        $WarningPreference='SilentlyContinue'
        $ProgressPreference='SilentlyContinue'
        $os=Get-CimInstance Win32_OperatingSystem
        $cpu=Get-CimInstance Win32_Processor | Select-Object -First 1
        $pc=Get-CimInstance Win32_ComputerSystem
        $ok=$true
        $restart=$false
        if([int]$os.BuildNumber -lt 19045 -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64'){
            throw 'This installer requires x64 Windows 10 22H2 or newer. Update Windows or use a remote parser.'
        }
        if(!$pc.HypervisorPresent){
            if($pc.Model -eq 'Virtual Machine'){
                "Check nested virtualization on the VM host before using WSL 2."
            } elseif($cpu.VirtualizationFirmwareEnabled -ne $true){
                "Virtualization not confirmed. On $($pc.Manufacturer) $($pc.Model), open BIOS/UEFI and enable Intel VT-x or AMD SVM. Save and restart."
                $ok=$false
            }
            if($cpu.SecondLevelAddressTranslationExtensions -ne $true){
                "SLAT not confirmed. Check CPU support for EPT or NPT after enabling firmware virtualization."
                $ok=$false
            }
            if($admin){
                if($launch -eq 'Off'){
                    "Hypervisor launch is disabled. If intentional, keep it off. Otherwise run bcdedit /set hypervisorlaunchtype auto in Administrator Command Prompt and restart."
                    $ok=$false
                } elseif($launch -eq 'Unknown'){
                    "Boot settings unreadable. Check hypervisorlaunchtype with bcdedit in Administrator Command Prompt."
                }
            }
        }
        foreach($name in 'Microsoft-Windows-Subsystem-Linux','VirtualMachinePlatform'){
            try {
                if($admin){
                    $state=[string](Get-WindowsOptionalFeature -Online -FeatureName $name).State
                } else {
                    $feature=Get-CimInstance Win32_OptionalFeature -Filter "Name='$name'"
                    $state=switch ([int]$feature.InstallState){1{'Enabled'} 2{'Disabled'} 3{'DisabledWithPayloadRemoved'} default{'Unknown'}}
                }
                if($repair -and $state -in 'Disabled','DisabledWithPayloadRemoved'){
                    $result=Enable-WindowsOptionalFeature -Online -FeatureName $name -All -NoRestart
                    if($result.RestartNeeded){$restart=$true}
                    $state=[string](Get-WindowsOptionalFeature -Online -FeatureName $name).State
                }
                "$name  $state"
                switch($state){
                    'Enabled' {}
                    'Disabled' { $ok=$false; 'Use Check and enable below. If still disabled, check Windows Features and administrator policies.' }
                    'DisabledWithPayloadRemoved' { $ok=$false; 'Component files missing. Connect to Windows Update and retry enablement.' }
                    {$_ -match 'Pending'} { $restart=$true }
                    default { $ok=$false; 'Check as administrator. If unavailable, install Windows updates and check optional features with DISM.' }
                }
            } catch {
                $ok=$false
                "$name  $($_.Exception.Message)"
                switch -Regex ("$_"){
                    '800f081f|800f0906|800f0954' {'Check Windows Update access or ask your administrator for matching Windows feature installation media.'}
                    '800f080c' {'Feature missing from this Windows image. Update Windows or repair the component store.'}
                    default {'Check Windows Features and C:\Windows\Logs\DISM\dism.log for the servicing error.'}
                }
            }
        }
        foreach($service in 'vmcompute','hns','WslService','LxssManager'){
            $item=Get-Service -Name $service -ErrorAction SilentlyContinue
            if($item -and $item.StartType -eq 'Disabled'){
                if($repair){
                    try { Set-Service -Name $service -StartupType Manual; "$service restored to Manual" }
                    catch { $ok=$false; "$service repair failed: $($_.Exception.Message)" }
                } else { $ok=$false; "$service disabled. Use Check and enable to restore Manual startup." }
            }
        }
        if($restart){'Restart Windows when ready, then reopen Local WSL 2 and check again.'}
        elseif($ok -and !$pc.HypervisorPresent){'Features enabled but the hypervisor is offline. Restart and recheck. If still offline inspect Hyper-V-Hypervisor events in the System log.'}
        elseif($ok){'READY: Windows prerequisites enabled. Install Debian or verify your existing WSL 2 distribution below.'}
        """;

    // The reader runs elevated. Never resolve its executable through PATH or a Store alias.
    internal static async Task<string?> ReaderPython() =>
        (await RunWindowsPowerShellAsync("""
        $ErrorActionPreference='Stop'
        [Console]::OutputEncoding=[Text.Encoding]::UTF8
        $paths = @(Get-ItemProperty 'HKLM:\SOFTWARE\Python\PythonCore\*\InstallPath' -ErrorAction SilentlyContinue |
            ForEach-Object { if ($_.ExecutablePath) { $_.ExecutablePath } else { Join-Path $_.'(default)' 'python.exe' } })
        foreach ($exe in $paths) {
            try {
                if ($exe -notmatch '^[a-zA-Z]:\\.*\\python\.exe$' -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
                $sig=Get-AuthenticodeSignature -LiteralPath $exe
                if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '^CN=Python Software Foundation,') { continue }
                $result=& $exe -I -S -c "import sys,struct,ctypes,subprocess,ipaddress;print(int(sys.version_info >= (3,10) and struct.calcsize('P') == 8))"
                if ($LASTEXITCODE -eq 0 -and $result -eq '1') { Write-Output $exe; break }
            } catch { continue }
        }
        """)).Trim() is { Length: > 0 } path ? path : null;

    private static async Task InstallReaderPython()
    {
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (!File.Exists(winget)) throw new IOException("Windows Package Manager is missing. Install App Installer or use the Python link below and choose Install for all users.");
        var start = new ProcessStartInfo(winget) {
            UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Environment.SystemDirectory,
            ArgumentList={"install","--id","Python.Python.3.13","--exact","--source","winget","--scope","machine",
                "--architecture","x64","--silent","--disable-interactivity","--accept-source-agreements","--accept-package-agreements","--no-upgrade"}
        };
        using var process = Process.Start(start) ?? throw new IOException("Could not start Windows Package Manager.");
        await process.WaitForExitAsync();
        if (await ReaderPython() == null)
            throw new IOException($"Python setup did not finish (0x{process.ExitCode:X8}). Use the Python link below, choose Windows installer (64-bit) and Install for all users, then Check again.");
    }

    private static Task<string> CheckWsl(bool repair) => RunWindowsPowerShellAsync(
        (IsAdministrator ? BootProbe+"\n$admin=$true\n" : "$admin=$false\n") +
        (repair && IsAdministrator ? "$repair=$true\n" : "$repair=$false\n") + WslRequirements);

    private static async Task<string> SetupReport(bool hyper)
    {
        var info = await RunWindowsPowerShellAsync("""
            $ErrorActionPreference='Stop'
            $os=Get-CimInstance Win32_OperatingSystem
            $cpu=Get-CimInstance Win32_Processor | Select-Object -First 1
            $pc=Get-CimInstance Win32_ComputerSystem
            "$env:COMPUTERNAME   $($os.Caption)   Build $($os.BuildNumber)   $env:PROCESSOR_ARCHITECTURE"
            "$($pc.Manufacturer) $($pc.Model)   $($cpu.Name)   $([math]::Round($pc.TotalPhysicalMemory/1GB)) GB RAM"
            "Hypervisor running $($pc.HypervisorPresent)   Firmware virtualization $($cpu.VirtualizationFirmwareEnabled)   SLAT $(if($pc.HypervisorPresent){'hypervisor active'}else{$cpu.SecondLevelAddressTranslationExtensions})"
            Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object {"$($_.DeviceID)  $([math]::Round($_.FreeSpace/1GB)) GB free"}
            foreach($name in 'Microsoft-Windows-Subsystem-Linux','VirtualMachinePlatform','Microsoft-Hyper-V-All'){
                try {
                    $feature=Get-CimInstance Win32_OptionalFeature -Filter "Name='$name'"
                    $state=switch ([int]$feature.InstallState){1{'enabled'} 2{'disabled'} 3{'payload absent'} default{'unknown - check as administrator'}}
                    "$name  $state"
                } catch { "$name  query failed: $($_.Exception.Message)" }
            }
            "Packet Monitor installed $(Test-Path $env:SystemRoot\System32\pktmon.exe)   Driver $((Get-Service pktmon -ErrorAction SilentlyContinue).Status)"
            Get-NetIPConfiguration | ForEach-Object {"$($_.InterfaceAlias)  $($_.InterfaceDescription)  $($_.NetAdapter.MacAddress)  IPv4 $($_.IPv4Address.IPAddress)  Gateway $($_.IPv4DefaultGateway.NextHop)"}
            """ + (hyper ? """

            if(Get-Command Get-VM -ErrorAction SilentlyContinue){
                try{
                    Get-VMSwitch | ForEach-Object {"Switch $($_.Name)  $($_.SwitchType)  $($_.NetAdapterInterfaceDescription)"}
                    Get-VM | Get-VMNetworkAdapter | ForEach-Object {"VM $($_.VMName)  $($_.Name)  $($_.SwitchName)  $($_.PortMirroring)  $($_.IPAddresses -join ' ')"}
                }catch{'Use administrator inspection in Hyper-V setup.'}
            }
            """ : ""));
        var game = GameDataSettings.Load();
        return info.Trim()+"\nWSL distributions   "+string.Join(", ",Distros().DefaultIfEmpty("None"))+
            "\nGame packages   "+(string.IsNullOrEmpty(game.PackageDirectory)?DetectPackageDirectory():game.PackageDirectory)+
            "\nGame dump   "+(game.DumpRoot.Length>0?game.DumpRoot:game.DumpLocation);
    }

    internal static bool IsAdministrator
    {
        get
        {
            using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }

    internal void OpenAdminSetup(string route)
    {
        if(route=="hyper") ShowHyperSetup(this);
        else ShowInstallWizard(this,route);
    }

    private static bool RestartSetup(Window owner,string route)
    {
        if(IsAdministrator)return false;
        if(MessageBox.Show(owner,"Restart Nuadha as administrator? Save any edits first. Select the action again after restart. Reopen Nuadha normally after setup. Your companions will keep running.",
            "Administrator access required",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return true;
        try
        {
            var start=new ProcessStartInfo(Environment.ProcessPath!){Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory};
            start.ArgumentList.Add("--admin-setup");
            start.ArgumentList.Add(route);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            using var child=Process.Start(start)??throw new IOException("Could not restart Nuadha.");
            owner.Dispatcher.BeginInvoke(new Action(()=>Application.Current.Shutdown()));
        }
        catch(System.ComponentModel.Win32Exception ex) when(ex.NativeErrorCode==1223){}
        catch(Exception ex){MessageBox.Show(owner,ex.Message,"Nuadha setup");}
        return true;
    }

    private static string ReaderState()
    {
        try {
            using var map=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(@"Local\NuadhaPacketFeedState",System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read);
            using var stream=map.CreateViewStream(0,2048,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
            byte[] buffer=new byte[2048];
            stream.ReadExactly(buffer);
            return Encoding.UTF8.GetString(buffer).TrimEnd((char)0);
        } catch(IOException){return "";} catch(UnauthorizedAccessException){return "";}
    }

    internal void ShowInstallWizard(Window? owner,string? adminRoute=null)
    {
        var page = new StackPanel { Margin=new Thickness(24,10,24,20) };
        var scroll = new ScrollViewer { Content=page, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        var win = new Window { Owner=owner, Title="Nuadha   /   Installation wizard", Width=820, Height=710,
            MinWidth=560, MinHeight=400, MaxHeight=SystemParameters.WorkArea.Height,
            WindowStartupLocation=owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner, Content=scroll };
        bool newReader=false;
        if(adminRoute!=null && IsAdministrator)win.Title+=" (Administrator)";
        ThemeSettings(win);
        bool pythonOffered=false;
        bool working=false;
        win.Closing += (_,e)=>e.Cancel=working;
        void Line(string value,int size=14) => page.Children.Add(new TextBlock { Text=value, FontSize=size,
            TextWrapping=TextWrapping.Wrap, Foreground=size>16?Brushes.White:Brushes.LightSteelBlue,
            Margin=new Thickness(0,size>16?16:4,0,6) });
        Button Btn(string title, Action action)
        {
            var b=new Button { Content=title, HorizontalContentAlignment=HorizontalAlignment.Left, Margin=new Thickness(0,4,0,2) };
            b.Click+=(_,_)=>action(); page.Children.Add(b); return b;
        }
        void Guide(string title,string link) => Btn(title,()=> {
            try { Process.Start(new ProcessStartInfo(link){UseShellExecute=true}); }
            catch(Exception ex){MessageBox.Show(win,ex.Message);}
        });
        void Screenshot(string label,string url)
        {
            var holder=new Expander{Header=label+"   /   Microsoft Learn", Margin=new Thickness(0,6,0,6)};
            holder.Expanded+=(_,_)=>{
                if(holder.Content!=null)return;
                var image=new Image{MaxHeight=285,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left};
                image.ImageFailed+=(_,_)=>holder.Content=new TextBlock{Text="Image unavailable. Use the guide below.",Foreground=Brushes.LightSteelBlue};
                holder.Content=image;
                image.Source=new System.Windows.Media.Imaging.BitmapImage(new Uri(url));
            };
            page.Children.Add(holder);
        }
        Button Job(string title,Func<Task<string>> run,string? elevation=null)
        {
            var msg=new TextBlock { TextWrapping=TextWrapping.Wrap };
            var button=Btn(title,async ()=>{
                if(working)return;
                working=true;page.IsEnabled=false;msg.Foreground=Brushes.LightSteelBlue;msg.Text=title.StartsWith("Set up Airgetlam")||title.StartsWith("Export verified")?"Checking and downloading Airgetlam from GitHub...":"Working...";
                try { if(elevation!=null && RestartSetup(win,elevation))return; var result=await run();msg.Foreground=Brushes.Aquamarine;msg.Text=result; }
                catch(Exception ex){msg.Foreground=Brushes.LightSalmon;msg.Text=ex.Message;}
                finally{working=false;page.IsEnabled=true;if(msg.Text.Length>0)msg.BringIntoView();}
            });
            page.Children.Add(msg);
            return button;
        }
        void CopyText(string value){try{Clipboard.SetText(value);}catch(Exception e){MessageBox.Show(win,e.Message);}}
        void Reset(){page.Children.Clear();scroll.ScrollToTop();}
        // Opening the reader for maintenance must not enroll a configured PC in setup.
        bool readerOnly = adminRoute == "wsl-feed" && settings.PendingSetup == null;
        void Remember(string? route)
        {
            if(readerOnly || settings.PendingSetup == route) return;
            var previous=settings.PendingSetup;
            try { settings.PendingSetup=route; SettingsStore.Save(settings); }
            catch { settings.PendingSetup=previous; throw; }
        }
        void Start()
        {
            Reset();
            Remember("start");
            Line("Where should Nuadha and your companions run?",23);
            Line("Continue below for this Windows PC, or choose another destination.");
            Btn("Windows Hyper-V guest",()=>Transfer(true));
            Btn("Another Windows PC",()=>Transfer(false));
            Line("Where should Airgetlam (the parser core) run?",23);
            Line("Choose a capture setup for Nuadha on this PC.");
            Btn("Local WSL 2     /     Easiest",()=>Configure("wsl",true));
            Line("One PC. Windows Packet Monitor feeds Debian. No separate hardware or full Hyper-V role. Windows 10 22H2 or later recommended. Home validation is pending.");
            Btn("Hyper-V     /     More involved",()=>OS("production"));
            Line("One PC with Hyper-V and a mirrored virtual switch. Can be slightly faster depending on the workload. Requires a supported Windows edition or a more involved activation process. On Home, check manual options for your build.");
            Btn("Separate machine     /     Extra hardware",()=>OS("remote"));
            Line("A second computer plus a network tap or a router/switch with port mirroring. Keep a separate connection for management.");
            Btn("Connect to an existing Airgetlam viewer",()=>Configure("remote",false,true));
            Btn("Set up later",win.Close);
        }
        void Transfer(bool vm)
        {
            Reset();
            Btn("Back",Start);
            Line(vm?"Run Nuadha in a Windows Hyper-V guest":"Run Nuadha on another Windows PC",23);
            if(vm){
                Line("On the host, enable Hyper-V and create a Windows x64 VM with network access. A mirror is only needed if this VM also captures traffic.");
                var check=Btn("Check or enable Hyper-V",()=>{});
                check.Click+=HyperVSetupClicked;
                Guide("Open Hyper-V Manager",Path.Combine(Environment.SystemDirectory,"virtmgmt.msc"));
                Screenshot("Show Hyper-V Quick Create","https://learn.microsoft.com/en-us/windows/msix/packaging-tool/images/quickcreatevm.png");
                Guide("Create a virtual machine","https://learn.microsoft.com/en-us/virtualization/hyper-v-on-windows/quick-start/quick-create-virtual-machine");
            }
            Line("Copy the Nuadha ZIP to the "+(vm?"Windows guest":"target PC")+". Close Nuadha here, extract the ZIP there and run Nuadha.exe on that machine.");
            Line("On the target, choose a capture setup or connect to an existing viewer using its private network address. If the wizard does not appear, open Settings > Setup > Installation wizard.");
            Line("Install the Windows companions there and use Add application to register each executable. This PC will not transfer your settings or credentials.");
            Btn("Close Nuadha",()=>{win.Close();Dispatcher.BeginInvoke(()=>Close());});
        }
        void OS(string route)
        {
            Reset(); Btn("Back to installation types",Start);
            Line(route=="production"?"Choose the Hyper-V guest OS":"Choose the second computer's OS",23);
            Btn("Linux     /     x64",()=>Configure(route,true));
            Btn("Windows     /     x64 with Npcap",()=>Configure(route,false));
        }
        void Configure(string route,bool linux,bool existing=false,int step=1)
        {
            Reset();
            bool local=route=="wsl", hyper=route=="production";
            Remember(local ? $"wsl-{step}" : existing ? "existing" : route+(linux?"-linux":"-windows"));
            Btn("Back",()=>{
                if(local && step>1) Configure(route,linux,false,step-1);
                else if(local || existing)Start();else OS(route);
            });
            if(local){
                string[] titles=["Check Windows","Prepare Debian","Install Airgetlam and game data","Connect the game network","Start and connect"];
                Line($"Local WSL 2   /   Step {step} of {titles.Length}",14);
                Line(titles[step-1],23);
                if(step<5){
                    Local(step,titles[step]);
                    return;
                }
            } else {
                Line(existing?"Connect to an existing viewer":(hyper?"Hyper-V":"Separate machine")+"   /   "+(linux?"Linux":"Windows"),23);
                Line("Check this computer",18);
                var report=new TextBox { IsReadOnly=true, TextWrapping=TextWrapping.Wrap, MaxHeight=165,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
                page.Children.Add(report);
                async Task Scan(){
                    report.Text="Checking Windows and network adapters...";
                    try { report.Text=await SetupReport(hyper).WaitAsync(TimeSpan.FromSeconds(35)); }
                    catch(Exception ex){report.Text=ex.Message;}
                }
                _=Scan();
                Btn("Check again",async ()=>await Scan());
                Btn("Copy system details",()=>CopyText(report.Text));
                Line("The report stays local. It includes network addresses and machine names.");
            }
            var url=new TextBox { IsReadOnly=local,Text=local?WslAirgetlam.Viewer:hyper?settings.ProductionAddress:settings.RemoteAddress };
            if(existing) Line("Enter the viewer address reachable from this machine. Use 127.0.0.1 only for a local viewer or local forwarding.");
            else if(local) StartLocalViewer();
            else Guest(hyper,linux,url,step);
            Line("Connect companions",18);
            page.Children.Add(url);
            if(!local) Line("Use the management address, for example http://192.168.1.20:8317. Only connect over a trusted private network.");
            if (!local)
            {
                var results = new ComboBox { Visibility = Visibility.Collapsed };
                results.SelectionChanged += (_,_) => { if (results.SelectedItem is string address) url.Text = address; };
                Job("Find Airgetlam on LAN", async () => {
                    var found = await CompanionRouting.DiscoverAsync();
                    results.ItemsSource = found;
                    results.Visibility = found.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                    return found.Length == 0 ? "No replies. Discovery requires Airgetlam UDP 8318 on the same subnet. The manual viewer command uses direct address only."
                        : "Choose a trusted address below, then test it.";
                });
                page.Children.Add(results);
            }
            SourceSelection Choice()=>CompanionRouting.Resolve(route,url.Text.Trim(),url.Text.Trim());
            Job("Test viewer",async ()=>{await CompanionRouting.VerifyAsync(Choice());return "Airgetlam v2 responded. Verify live traffic separately below.";});
            Job("Use this source",async ()=>{
                var choice=Choice();
                await CompanionRouting.VerifyAsync(choice);
                if(MessageBox.Show(win,"Save this connection and restart affected running companions? Save edits first.","Connect companions",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return "No changes made.";
                var old=settings.ProductionAddress;var remote=settings.RemoteAddress;
                try{
                    if(hyper)settings.ProductionAddress=choice.Address!;
                    if(route=="remote")settings.RemoteAddress=choice.Address!;
                    SettingsStore.Save(settings);
                } catch {settings.ProductionAddress=old;settings.RemoteAddress=remote;throw;}
                var change=await manager.SelectSourceAsync(route);
                Remember(null);
                Refresh();
                return change.Errors.Length==0?"Source selected.":"Check companion restarts: "+string.Join(", ",change.Errors);
            });
            Line("Confirm capture",18);
            Line(local ? "Connect Packet Monitor above. If the feed stops, use WSL reader on the main panel to reconnect. Check the Web UI for an active client." : "Open the Web UI. Choose the monitoring adapter, set Connection type to Auto and start capture. Check for a connected client and fresh traffic in both directions. A green connection alone only confirms the viewer.");
            Btn("Open Web UI",async ()=>{
                try{var choice=Choice();await CompanionRouting.VerifyAsync(choice);Process.Start(new ProcessStartInfo(choice.Address!){UseShellExecute=true});}
                catch(Exception e){MessageBox.Show(win,e.Message);}
            });
            Btn("Close wizard",()=>{
                if(working)return;
                try { Remember(null); }
                catch(Exception ex) {
                    MessageBox.Show(win,"Could not save setup completion. " + ex.Message,
                        "Installation wizard",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return;
                }
                win.Close();
            });
        }
        void Local(int step,string nextTitle)
        {
            int revision=0;
            Button? advance=null, retry=null, parser=null, gameData=null;
            UIElement[] actions=[];
            var status=new TextBlock { TextWrapping=TextWrapping.Wrap, FontSize=16, Margin=new Thickness(0,12,0,12) };
            var details=new TextBox { IsReadOnly=true, TextWrapping=TextWrapping.Wrap, MaxHeight=140, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            page.Children.Add(status);
            var more=new Expander {Header="Technical details",Content=details};
            page.Children.Add(more);
            Button? stopReader=null, installPython=null;
            UIElement[] pythonTools=[];
            if(step==1){
                int startPython=page.Children.Count;
                installPython=Job("Install Python 3.13 x64 for all users",async ()=>{
                    status.Text="Installing Python with Windows Package Manager. Approve the Windows prompt if shown...";
                    await InstallReaderPython();
                    await Check();
                    return "";
                });
                Guide("Manual installation   /   Python for Windows","https://www.python.org/downloads/windows/");
                pythonTools=page.Children.Cast<UIElement>().Skip(startPython).ToArray();
                foreach(var item in pythonTools)item.Visibility=Visibility.Collapsed;
            }

            if(step==4){
                stopReader=Job("Stop background reader (administrator)",async ()=>{
                    using var signal=System.Threading.EventWaitHandle.OpenExisting(@"Local\NuadhaPacketFeedStop");
                    signal.Set();
                    for(int i=0;i<60 && ReaderState().Length>0;i++)await Task.Delay(250);
                    await Check();
                    return ReaderState().Length==0?"Reader stopped.":"Reader is still stopping.";
                },"wsl-feed");
                stopReader.Visibility=Visibility.Collapsed;
            }
            int firstAction=page.Children.Count;
            bool HasDebian()=>Distros().Any(x=>x.StartsWith("Debian |",StringComparison.OrdinalIgnoreCase));
            async Task Check(bool repair=false)
            {
                int id=++revision;
                advance!.IsEnabled=false;
                retry!.IsEnabled=false;
                foreach(var action in actions) action.IsEnabled=false;
                bool parserReady=false, dataReady=false;
                status.Foreground=Brushes.LightSteelBlue;
                status.Text=repair?"Enabling Windows features. This can take several minutes...":"Checking this step...";
                string message;
                bool ready=false;
                try {
                    if(step==1){
                        var python=await ReaderPython();
                        if(id!=revision)return;
                        foreach(var item in pythonTools)item.Visibility=python==null?Visibility.Visible:Visibility.Collapsed;
                        if(python==null){
                            status.Text="The Packet Monitor reader needs a signed 64-bit Python 3.10 or newer installed for all users. Install Python below to continue. This uses WinGet and accepts its package and source agreements.";
                            details.Text="No compatible machine-wide Python installation found.";
                            retry.IsEnabled=true;
                            retry.Visibility=Visibility.Visible;
                            foreach(var action in actions)action.Visibility=Visibility.Collapsed;
                            if(!pythonOffered && !working && status.IsLoaded){
                                pythonOffered=true;
                                if(MessageBox.Show(win,"The WSL capture reader needs 64-bit Python. Install Python 3.13 for all users now? This uses Windows Package Manager and accepts its package and source agreements.",
                                    "Set up Python",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)
                                    installPython!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            }
                            return;
                        }
                        details.Text="Python: "+python+"\n"+(await CheckWsl(repair)).Trim();
                        ready=details.Text.Contains("READY: Windows prerequisites enabled.");
                        message=ready?"Windows is ready for WSL 2.":string.Join("\n",details.Text.Split('\n')
                            .Where(x=>!x.StartsWith("Microsoft-Windows-Subsystem-Linux  ") && !x.StartsWith("VirtualMachinePlatform  ")).Distinct());
                        if(!ready && details.Text.Contains("  Disabled"))
                            message="Windows needs the WSL and Virtual Machine Platform features. Select Enable below.\n"+message;
                    } else if(step==2){
                        details.Text=string.Join("\n",Distros());
                        if(!HasDebian()) message="Select Prepare Debian to finish setup.";
                        else if(!Distros().Contains("Debian | WSL 2",StringComparer.OrdinalIgnoreCase))
                            message="Debian is registered but WSL 2 is not confirmed. Back up Debian before converting it with wsl --set-version Debian 2.";
                        else {
                            details.Text+="\n"+await Debian("uname -r; if command -v wslinfo >/dev/null; then wslinfo --networking-mode; fi");
                            if(await Debian("command -v ip >/dev/null && command -v perl >/dev/null && echo yes || echo no")!="yes"){
                                message="Select Prepare Debian to install missing network tools.";
                            } else {
                                ready=!details.Text.Contains("mirrored",StringComparison.OrdinalIgnoreCase);
                                message=ready?"Debian is running in WSL 2.":"Switch WSL networking to NAT in WSL Settings, restart WSL when safe and check again.";
                            }
                        }
                    } else if(step==3){
                        var installed=await ParserCurrent();
                        var dump=GameDataSettings.Load().DumpRoot;
                        details.Text="Game dump: "+dump;
                        var data=Directory.Exists(dump);
                        parserReady=installed && settings.Airgetlam!=null;
                        dataReady=data;
                        ready=parserReady && dataReady;
                        message=(installed && settings.Airgetlam!=null?"Airgetlam is set up.":"Select Set up Airgetlam below.")+
                            (data?" Game data found.":" Open game data settings and update the dump.");
                    } else {
                        details.Text=await Debian("ip -br address; test -e /sys/class/net/pktmon0 && echo feed-present || echo feed-missing");
                        ready=details.Text.EndsWith("feed-present");
                        if(stopReader!=null)stopReader.Visibility=ReaderState().Length>0?Visibility.Visible:Visibility.Collapsed;
                        message=ready?"The capture adapter is present. Continue to check live traffic.":"Choose the adapter you play on and start the reader below.";
                    }
                } catch(Exception ex){
                    details.Text=ex.Message;
                    message=step==1?"Windows could not check its features. Try the administrator check below.": "Debian did not respond as expected. Finish installation or restart Windows if requested, then check again.";
                }
                if(id!=revision)return;
                advance.IsEnabled=ready;
                retry.IsEnabled=true;
                retry.Visibility=ready?Visibility.Collapsed:Visibility.Visible;
                foreach(var action in actions){
                    action.IsEnabled=true;
                    bool done=ready || (action==parser && parserReady) || (action==gameData && dataReady);
                    action.Visibility=done?Visibility.Collapsed:Visibility.Visible;
                }
                status.Text=message;
                status.Foreground=ready?Brushes.Aquamarine:Brushes.LightSalmon;
            }
            if(step==1){
                Line("Nuadha checks the two Windows features used by WSL 2. Full Hyper-V is optional.");
                Job("Enable or repair WSL 2 (administrator)",async ()=>{
                    if(MessageBox.Show(win,"Enable missing WSL and Virtual Machine Platform features and restore disabled WSL, Host Compute and Host Network services to Manual? Windows will not restart automatically.","WSL 2 setup",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return "No changes made.";
                    await Check(true);
                    return "";
                },"wsl");
            } else if(step==2){
                Line("Nuadha reuses Debian or installs it in WSL 2, checks the network tools and retries with a direct download if needed. A newly imported Debian runs as root inside WSL. Existing accounts are unchanged.");
                var log=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=140,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                var transcript=new Expander { Header="Installation log",Content=log,Visibility=Visibility.Collapsed };
                async Task<(int Code,string Text)> RunWsl(string args,string progress)
                {
                    status.Text=progress;
                    status.Foreground=Brushes.LightSteelBlue;
                    transcript.Visibility=Visibility.Visible;
                    log.AppendText("wsl "+args+"\n");
                    var start=new ProcessStartInfo(WslTool,args){ UseShellExecute=false,CreateNoWindow=true,
                        RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true };
                    using var p=Process.Start(start)??throw new IOException("Windows could not launch WSL.");
                    p.StandardInput.Close();
                    static async Task<string> Read(Stream stream){
                        using var bytes=new MemoryStream();
                        await stream.CopyToAsync(bytes);
                        var data=bytes.ToArray();
                        var encoding=data.Length>1 && (data[1]==0 || (data[0]==255 && data[1]==254)) ? Encoding.Unicode : Encoding.UTF8;
                        return encoding.GetString(data).Replace("\0","").Trim('\uFEFF',' ','\r','\n');
                    }
                    var stdout=Read(p.StandardOutput.BaseStream);
                    var stderr=Read(p.StandardError.BaseStream);
                    await p.WaitForExitAsync();
                    var text=(await stderr+"\n"+await stdout).Trim();
                    log.AppendText($"{(args=="--help" && text.Contains("--install") ? "Detected WSL installer options" : text)}\nExit {p.ExitCode} (0x{p.ExitCode:X8})\n");
                    log.ScrollToEnd();
                    if(args.StartsWith("--",StringComparison.Ordinal) && args!="--help" &&
                        WslCommands.RequiresRestart(p.ExitCode,text))
                        throw new WslCommands.RestartRequired();
                    return (p.ExitCode,text);
                }
                async Task<string> Install()
                {
                    ++revision;
                    advance!.IsEnabled=false;
                    log.Clear();
                    transcript.IsExpanded=false;
                    void Failure(string action,int code,string output){
                        var raw=$"{output} 0x{code:X8}".ToLowerInvariant();
                        var hint=raw switch {
                            _ when code==3010 || raw.Contains("reboot") || raw.Contains("restart required") => "Restart Windows when convenient, then return to this step.",
                            _ when raw.Contains("80370102") || raw.Contains("8007019e") => "Return to Check Windows and repair the virtualization features. Restart if requested.",
                            _ when raw.Contains("800701bc") => "Check Windows Update for a WSL kernel update, then select Prepare Debian again.",
                            _ when raw.Contains("80072") => "Check your internet connection and proxy settings, then retry.",
                            _ when raw.Contains("80070005") => "Windows denied access. Check administrator permissions and installation policies.",

                            _ => "Open the installation log below and copy the error for troubleshooting."
                        };
                        var error=System.Text.RegularExpressions.Regex.Match(raw,@"0x[0-9a-f]{8}").Value;
                        status.Text=$"{action} did not finish ({error}). {hint}";
                        status.Foreground=Brushes.LightSalmon;
                    }
                    try {
                        async Task<WslCommands> Detect(){
                            var probe=await RunWsl("--help","Checking available WSL commands...");
                            return new WslCommands(probe.Text);
                        }
                        async Task<bool> RegisterPackage(){
                            if(HasDebian())return true;
                            status.Text="Looking for the installed Debian package...";
                            string archive;
                            try {
                                archive=(await RunWindowsPowerShellAsync("""
                                    $pkg=Get-AppxPackage -Name TheDebianProject.DebianGNULinux -ErrorAction Stop |
                                        Where-Object PackageFamilyName -eq 'TheDebianProject.DebianGNULinux_76v4gfsz19hv4' | Select-Object -First 1
                                    if($pkg){
                                        Get-ChildItem -LiteralPath $pkg.InstallLocation -File -Filter 'install.tar*' |
                                            Where-Object Name -in 'install.tar.gz','install.tar' | Select-Object -First 1 -ExpandProperty FullName
                                    }
                                    """)).Trim();
                            } catch(Exception e){log.AppendText(e.Message+"\n");return false;}
                            if(!File.Exists(archive) || HasDebian())return HasDebian();
                            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Nuadha","WSL","Debian");
                            if(Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                                throw new IOException("A previous Debian disk exists at "+folder+". Back it up and check WSL registration before continuing. No files were replaced.");
                            Directory.CreateDirectory(folder);
                            var imported=await RunWsl($"--import Debian \"{folder}\" \"{archive}\" --version 2","Registering the installed Debian package in WSL 2...");
                            if(imported.Code!=0 && !HasDebian())log.AppendText("Package registration failed.\n");
                            return HasDebian();
                        }
                        for(int attempt=0;attempt<2 && !HasDebian();attempt++){
                            bool update=attempt==1;
                            if(update)log.AppendText("Retrying with WSL repair and direct download.\n");
                            var commands=await Detect();
                            if(commands.Bootstrap(update) is string install){
                                var result=await RunWsl(install,"Installing WSL before Debian...");
                                if(result.Code!=0){
                                    if(!update)continue;
                                    Failure("WSL installation",result.Code,result.Text);return "";
                                }
                                commands=await Detect();
                                if(commands.InstallerOnly){
                                    status.Foreground=Brushes.LightSalmon;
                                    status.Text="Windows still reports only the WSL installer. Restart Windows when ready, then return to Prepare Debian.";
                                    return "";
                                }
                            }
                            else if(update && commands.CanUpdate){
                                var result=await RunWsl("--update","Updating WSL before retrying Debian...");
                                if(result.Code!=0 && commands.Web)
                                    result=await RunWsl("--update --web-download","Trying the direct WSL update...");
                                commands=await Detect();
                            }
                            // WSL checks this per-user flag when registering the first distro.
                            // Skip only the informational Windows tour, never Debian initialization.
                            try {
                                using var lxss=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                                    @"Software\Microsoft\Windows\CurrentVersion\Lxss");
                                if(lxss.GetValue("OOBEComplete")==null)
                                    lxss.SetValue("OOBEComplete",1,Microsoft.Win32.RegistryValueKind.DWord);
                            } catch(Exception ex) when(ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) {
                                log.AppendText("Windows may show a WSL welcome tour. You can close it.\n");
                            }
                            if(await RegisterPackage())break;
                            if(commands.Debian(update) is not string debian){
                                if(!update)continue;
                                status.Foreground=Brushes.LightSalmon;
                                status.Text="Windows cannot install Debian unattended. Install Debian from Microsoft Store, then select Prepare Debian again.";
                                return "";
                            }
                            var download=await RunWsl(debian,"Installing Debian. This may take a few minutes...");
                            if(await RegisterPackage())break;
                            if(update){
                                if(download.Code!=0)Failure("Debian installation",download.Code,download.Text);
                                else {
                                    status.Foreground=Brushes.LightSalmon;
                                    status.Text="Windows did not register Debian after both attempts. Open Debian once from Start, complete any prompts and select Check again.";
                                }
                                return "";
                            }
                        }
                        if(Distros().Contains("Debian | WSL 2",StringComparer.OrdinalIgnoreCase)){
                            status.Text="Checking Debian network tools...";
                            if(await Debian("command -v ip >/dev/null && command -v perl >/dev/null && echo yes || echo no")=="no"){
                                var tools=await RunWsl("-d Debian -u root --exec /bin/bash -c \"export DEBIAN_FRONTEND=noninteractive; apt-get update && apt-get install -y --no-install-recommends iproute2 perl-base\"","Installing missing network tools in Debian...");
                                if(tools.Code!=0){Failure("Network tool setup",tools.Code,tools.Text);return "";}
                            }
                        }
                        await Check();
                        return "";
                    } catch(WslCommands.RestartRequired) {
                        Reset();
                        Line("Local WSL 2   /   Step 2 of 5",14);
                        Line("Restart Windows to continue",23);
                        Line("Windows needs a restart to apply the WSL changes. Nuadha has paused setup. You do not need to open Debian or run any commands.");
                        Line("Save your work and select Start > Power > Restart. Then reopen Nuadha and choose Settings > Setup > Installation wizard > Local WSL 2. Return to Prepare Debian to finish setup.");
                        page.Children.Add(transcript);
                        Btn("Close wizard",win.Close);
                        return "";
                    } catch(Exception ex) {
                        status.Foreground=Brushes.LightSalmon;
                        status.Text="Windows could not finish WSL setup. Check the installation log.";
                        transcript.Visibility=Visibility.Visible;
                        log.AppendText(ex.Message);
                        return "";
                    }
                }
                Job("Prepare Debian (administrator)",Install,"wsl-debian");
                page.Children.Add(transcript);
            } else if(step==3){
                Line("Nuadha reuses the parser in Debian or downloads and verifies the Linux release from GitHub. If prompted, choose the Linux x64 file named airgetlam with SHA256SUMS beside it. Existing databases are kept.");
                parser=Job("Set up Airgetlam (the parser core)",async ()=>{
                if(!await ParserCurrent()){
                    var file=await PickDistribution(win,true);
                    if(file==null)return "Canceled.";
                    var digest=await ReleaseDigest(file);
                    if(!String.Equals(digest,ParserRelease.LinuxDigest,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Select the verified Linux release for this version of Nuadha.");
                    await Debian("""
                        src=$(wslpath -u "$1")
                        dest=/opt/airgetlam
                        user=nuadha-airgetlam
                        root=/var/lib/nuadha-airgetlam
                        mkdir -p "$dest"
                        [[ ! -L $dest && $(stat -c %u "$dest") == 0 && -z $(find "$dest" -maxdepth 0 -perm /022) ]]
                        command -v setpriv >/dev/null
                        exec 9>"$dest/.install-lock"
                        flock -n -x 9 || { echo 'Stop the viewer before updating.' >&2; exit 1; }
                        if [[ ! -e $dest/.nuadha-release ]]; then
                            [[ ! -e $dest/airgetlam && ! -L $dest/airgetlam && ! -e $root && ! -L $root ]] || exit 1
                            useradd --system --user-group --no-create-home --home-dir "$root" --shell /usr/sbin/nologin "$user"
                            install -d -m 0700 -o "$user" -g "$user" "$root"
                        fi
                        [[ $(id -u "$user") != 0 && $(stat -c %U "$root") == "$user" ]]
                        tmp=$(mktemp "$dest/.install.XXXXXX")
                        trap 'rm -f "$tmp"' EXIT
                        install -m 755 "$src" "$tmp"
                        echo "$2  $tmp" | sha256sum -c -
                        test "$(od -An -tx1 -N5 "$tmp" | tr -d ' ')" = 7f454c4602
                        touch "$dest/.nuadha-release"
                        mv -fT "$tmp" "$dest/airgetlam"
                        """.Replace("\r",""),file,digest);
                }
                if(await Debian("test -f /opt/airgetlam/.nuadha-release && test ! -e /var/lib/nuadha-airgetlam/general.sqlite && echo fresh || echo existing")=="fresh"
                   && await ParserRelease.GeneralSeed() is {} seed)
                    await Debian("""
                        root=/var/lib/nuadha-airgetlam
                        user=nuadha-airgetlam
                        [[ ! -L $root && $(stat -c %U "$root") == "$user" ]]
                        exec 9>/opt/airgetlam/.install-lock
                        flock -n -x 9
                        tmp=$(mktemp /opt/airgetlam/.general.XXXXXX)
                        trap 'rm -f "$tmp"' EXIT
                        cp -- "$(wslpath -u "$1")" "$tmp"
                        echo "$2  $tmp" | sha256sum --status -c -
                        chown "$user:$user" "$tmp"
                        [[ -e $root/general.sqlite ]] || ln -T "$tmp" "$root/general.sqlite"
                        """.Replace("\r",""),seed.File,seed.Digest);
                if(settings.Airgetlam==null)manager.ConfigureAirgetlam(new AirgetlamProfile());
                Refresh();await Check();return "";
            });
            gameData=Job("Game data settings   /   Install patcher and extract dump",async ()=>{GameDataSettingsClicked(win,new RoutedEventArgs());await Check();return "";});

            } else {
            Line("Choose the Windows game connection. Skip this step if a feed is already running. Requires 64-bit Python 3. The reader runs in the background until stopped here or Windows shuts down.");
            var nics=new ComboBox();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.GetPhysicalAddress().GetAddressBytes().Length==6))
            foreach(var ip in nic.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork)){
                var mac=BitConverter.ToString(nic.GetPhysicalAddress().GetAddressBytes());
                nics.Items.Add(new ComboBoxItem{Content=$"{nic.Name}    {ip.Address}    {mac}",Tag=new[]{mac,ip.Address.ToString()}});
            }
            var options=nics.Items.Cast<ComboBoxItem>().ToArray();
            if(options.Length>0)nics.SelectedIndex=0;
            var hint=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue};
            page.Children.Add(hint);
            bool manual=false;
            nics.SelectionChanged+=(_,_)=>{manual=true;hint.Text="";};
            async Task DetectReaderAdapter()
            {
                try {
                    var found=(await RunWindowsPowerShellAsync("""
                        $ErrorActionPreference='Stop'
                        if((Get-Service pktmon -ErrorAction SilentlyContinue).Status -eq 'Running'){
                            $filters=@(& "$env:SystemRoot\System32\pktmon.exe" filter list 2>$null | Where-Object { $_ -match '^\s*\d+\s+' })
                            if($filters.Count -eq 1 -and $filters[0] -match '^\s*1\s+MainUplink\s+([0-9.]+)\s*$'){ "reader $($Matches[1])"; return }
                        }
                        $clients=@(Get-Process -Name Client -ErrorAction SilentlyContinue | ForEach-Object Id)
                        if($clients.Count){
                            $ips=@(Get-NetTCPConnection -State Established -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -in $clients -and $_.LocalAddress -match '^[0-9.]+$' } | Select-Object -ExpandProperty LocalAddress -Unique)
                            if($ips.Count -eq 1){ "game $($ips[0])"; return }
                        }
                        $route=Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -and $_.NetAdapter.Status -eq 'Up' } | Sort-Object { $_.NetIPv4Interface.InterfaceMetric } | Select-Object -First 1
                        if($route.IPv4Address){ "gateway $(@($route.IPv4Address)[0].IPAddress)" }
                        """).WaitAsync(TimeSpan.FromSeconds(10))).Trim().Split(' ');
                    if(manual || working || found.Length!=2)return;
                    var choices=options.Where(o=>o.Tag is string[] item && item[1]==found[1]).ToArray();
                    if(choices.Length!=1)return;
                    nics.SelectedItem=choices[0];
                    hint.Text=found[0] switch {
                        "reader"=>"Found a previous reader on this connection. Nuadha will verify it before reconnecting.",
                        "game"=>"Selected the connection used by the game.",
                        _=>"Suggested connection based on the Windows gateway. Check it before starting."
                    };
                } catch(Exception){ /* Manual selection remains available without network inspection rights. */ }
            }
            _=DetectReaderAdapter();
            page.Children.Add(nics);

            Job("Start Packet Monitor reader  (administrator)",async ()=>{
                if(nics.SelectedItem is not ComboBoxItem {Tag:string[] nic})throw new IOException("Choose a connected adapter.");
                await Debian("test -c /dev/net/tun && command -v perl && command -v ip && test ! -e /sys/class/net/pktmon0 || { echo 'Check for a running feed or missing TAP, Perl or ip.'; exit 1; }");
                var python=await ReaderPython() ?? throw new IOException("Return to Check Windows to install Python.");
                using var reader=new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("Nuadha.PacketFeed.py")!);
                var start=new ProcessStartInfo(python){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory};
                foreach(var a in new[]{"-I","-S","-c",reader.ReadToEnd(),nic[0],nic[1]})start.ArgumentList.Add(a);
                using var p=Process.Start(start)!;
                for(int i=0;i<30&&!p.HasExited;i++){
                    await Task.Delay(1000);
                    var health=ReaderState();
                    if(health.StartsWith("Reader failed"))throw new IOException(health);
                    if(health.StartsWith("Running") && await Debian("test -e /sys/class/net/pktmon0 && echo ready || echo waiting")=="ready")
                        { newReader=true; await Check(); return "Reader running in the background. Select Next to connect the viewer."; }
                }
                throw new IOException("Reader not confirmed. Check Debian and Packet Monitor. ");
            },"wsl-feed");
            }
            actions=page.Children.Cast<UIElement>().Skip(firstAction).Where(x=>x is not Expander).ToArray();
            advance=Btn("Next   /   "+nextTitle,()=>Configure("wsl",true,false,step+1));
            retry=Btn("Check again",async ()=>await Check());
            _=Check();
        }
        void StartLocalViewer()
        {
            Line("Start Airgetlam inside Debian, then use this source to connect your companions.");
            Button? startViewer=null;
            startViewer=Job("Start viewer and connect Packet Monitor",async ()=>{
                await Debian("test -x /opt/airgetlam/airgetlam && test -e /sys/class/net/pktmon0 || { echo 'Go back and start the Packet Monitor reader. Keep it running.'; exit 1; }");
                var result=await manager.ControlAsync(WslAirgetlam.Id,"start");
                if(result.State!="running")throw new IOException(result.Error??result.State);
                const string api=WslAirgetlam.Viewer+"api/v2/";
                async Task<System.Text.Json.JsonElement> Read(string route) =>
                    System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(await captureHttp.GetStringAsync(api+route));
                if(!(await Read("interfaces")).EnumerateArray().Any(d=>d.GetProperty("name").GetString()=="pktmon0"))
                    throw new IOException("Airgetlam cannot see the reader. Check that the reader is still running in Debian and try again.");
                var state=await Read("connection");
                bool running=state.GetProperty("running").GetBoolean();
                var next=state.GetProperty("next");
                bool HasFeed(System.Text.Json.JsonElement settings) =>
                    settings.GetProperty("device").GetString()=="pktmon0" ||
                    settings.GetProperty("monitor_device").GetString()=="pktmon0" ||
                    (settings.TryGetProperty("extra_devices",out var more) && more.EnumerateArray().Any(x=>x.GetString()=="pktmon0"));
                if(running && (newReader || !HasFeed(state.GetProperty("settings"))) &&
                    MessageBox.Show(win,"Connect to the current Packet Monitor reader and restart capture? A few packets may be missed.","Connect Packet Monitor",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)
                    return "Capture unchanged. Select pktmon0 in the Web UI to receive the Windows feed.";
                if(!HasFeed(next) && !(running && HasFeed(state.GetProperty("settings")))){
                    var device=next.GetProperty("device").GetString();
                    if(!running && !string.IsNullOrEmpty(device) && MessageBox.Show(win,"Change the saved capture adapter to pktmon0?","Connect Packet Monitor",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)
                        return "Saved adapter unchanged.";
                    var body=System.Text.Json.Nodes.JsonNode.Parse(next.GetRawText())!;
                    body["device"]="pktmon0";
                    using var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Put,api+"connection");
                    request.Headers.Add("X-Airgetlam-Connection","1");
                    request.Content=new System.Net.Http.StringContent(body.ToJsonString(),Encoding.UTF8,"application/json");
                    using var saved=await captureHttp.SendAsync(request);
                    saved.EnsureSuccessStatusCode();
                }
                if(running && (newReader || !HasFeed(state.GetProperty("settings")))){
                    using var stop=await captureHttp.DeleteAsync(api+"capture");
                    stop.EnsureSuccessStatusCode();
                    for(int n=0;(await Read("connection")).GetProperty("running").GetBoolean();n++){
                        if(n>=30)throw new IOException("Capture is still stopping. Try again.");
                        await Task.Delay(150);
                    }
                    running=false;
                }
                if(!running){
                    using var start=await captureHttp.PostAsync(api+"capture",null);
                    start.EnsureSuccessStatusCode();
                }
                for(int n=0;n<25;n++){
                    state=await Read("connection");
                    if(state.GetProperty("running").GetBoolean() && HasFeed(state.GetProperty("settings"))){
                        newReader=false;
                        startViewer!.Visibility=Visibility.Collapsed;
                        return "Capturing on the Windows Packet Monitor feed. Check for your character in the Web UI.";
                    }
                    await Task.Delay(200);
                }
                throw new IOException("Capture on pktmon0 was not confirmed. Check the Web UI for errors.");
            });
        }
        void Guest(bool hyper,bool linux,TextBox url,int step)
        {
            if(hyper && linux && step==1)
            {
                Line("Headless Debian 13",20);
                Line("Nuadha creates a 2 CPU, 4 GB VM with a 64 GB expanding disk. Debian and Airgetlam start automatically. The first download is 3 GiB. No Linux sign-in is needed.");
                Btn("Check Hyper-V or set up an external switch",()=>ShowHyperSetup(win));
                if(!IsAdministrator){
                    Btn("Continue as administrator",()=>RestartSetup(win,"vm-linux"));
                } else {
                    Line("Select the external switch carrying game traffic. Nuadha enables port mirroring on this switch and uses the Default Switch for management.");
                    var switches=new ComboBox { DisplayMemberPath="Name" };
                    page.Children.Add(switches);
                    var status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue};
                    async Task LoadSwitches(){
                        switches.ItemsSource=null;
                        try{
                            var json=await RunWindowsPowerShellAsync("""
                                $ErrorActionPreference='Stop'
                                $null=Get-VMSwitch -Name 'Default Switch'
                                ConvertTo-Json -InputObject @(Get-VMSwitch -SwitchType External | Select-Object @{Name='Id';Expression={$_.Id.ToString()}},Name) -Compress
                                """);
                            var choices=System.Text.Json.JsonSerializer.Deserialize<CloudSwitch[]>(json)??[];
                            switches.ItemsSource=choices;
                            if(choices.Length==1)switches.SelectedIndex=0;
                            status.Text=choices.Length==0?"Create an external switch in Hyper-V Manager, then refresh.":"";
                        }catch(Exception e){status.Text="Check Hyper-V and the Default Switch. "+e.Message;}
                    }
                    Btn("Refresh switches",async ()=>await LoadSwitches());
                    _=LoadSwitches();
                    var tables=new CheckBox{Content="Include game tables and English names from my game dump",IsChecked=true};
                    page.Children.Add(tables);
                    Btn("Game data settings",()=>GameDataSettingsClicked(win,new RoutedEventArgs()));
                    Line("The SSH admin key stays in your Windows profile under .ssh\\Nuadha-Capture. Only use trusted networks. Other guests on the Default Switch may reach the viewer.");
                    page.Children.Add(status);
                    var progress=new ProgressBar{Height=5,IsIndeterminate=true,Visibility=Visibility.Collapsed};
                    page.Children.Add(progress);
                    Button? install=null;
                    install=Job("Set up headless Debian and Airgetlam",async ()=>{
                        if(switches.SelectedItem is not CloudSwitch network)throw new IOException("Choose the game connection's external switch first.");
                        string? dump=null;
                        if(tables.IsChecked==true){
                            var data=GameDataSettings.Load();
                            dump=string.IsNullOrWhiteSpace(data.DumpRoot)?data.DumpLocation:data.DumpRoot;
                            if(string.IsNullOrWhiteSpace(dump)||!Directory.Exists(dump))throw new IOException("Extract the dump in Game data settings, or uncheck game tables for basic capture.");
                        }
                        if(MessageBox.Show(win,$"Start Nuadha-Capture and mirror game traffic from {network.Name} to its Monitor adapter? This changes the external switch's mirror settings.","Set up Debian",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return "Canceled.";
                        progress.Visibility=Visibility.Visible;
                        try{
                            url.Text=await InstallHeadless(network,dump,text=>status.Text=text);
                            status.Text="Checking port mirroring...";
                            var adapter=(await GetMirrorAdaptersAsync()).SingleOrDefault(x=>x.Vm=="Nuadha-Capture" && x.Adapter=="Monitor" && x.Switch==network.Name)
                                ?? throw new IOException("The monitoring adapter changed. Review the VM in Hyper-V Manager.");
                            if(!adapter.Source || adapter.Destination!="Destination")await ConfigureMirrorAsync(adapter);
                            install!.IsEnabled=false;
                            return $"Debian is running. Select Use this source below, then check for game traffic. For SSH maintenance, connect as nuadha@{new Uri(url.Text).Host} with the Nuadha-Capture key.";
                        }finally{progress.Visibility=Visibility.Collapsed;status.Text="";}
                    });
                }
                Btn("Use a Linux ISO or existing VM instead",()=>Configure("production",true,false,2));
                return;
            }

            Line((hyper?"Prepare the virtual machine":"Wire the monitoring port"),18);
            if(hyper){
                Line("Game adapter   >   External switch   >   Mirror destination on the VM");
                Line("Check Hyper-V first. In Hyper-V Manager create a Generation 2 guest from a trusted x64 ISO. Use a management NIC and a dedicated monitoring NIC on the external switch. Creating a switch can interrupt your connection. Return here and select the monitoring NIC in mirror setup.");
                var h=Btn("Check or enable Hyper-V and configure mirroring",()=>{});
                h.Click+=HyperVSetupClicked;
                page.Children.Add(HyperVGuide(win));
                Line("Optional quick setup uses the Default Switch for management and the only external switch for monitoring. Creates Nuadha-Capture with 2 virtual CPUs, 4 GB RAM and a 64 GB dynamic disk. Existing VMs and switches are left alone.");
                Job("Create new VM from ISO  (administrator)",async ()=>{
                    var iso=new OpenFileDialog{Filter="Bootable OS image|*.iso"};
                    if(iso.ShowDialog(win)!=true)return "Canceled.";
                    var path=AirgetlamProfile.Local(iso.FileName);
                    if(MessageBox.Show(win,"Create Nuadha-Capture using "+path+"? The VM will remain off for inspection.","Create VM",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return "Canceled.";
                    var script=$$"""
                        $ErrorActionPreference='Stop'
                        $iso=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{Convert.ToBase64String(Encoding.UTF8.GetBytes(path))}}'))
                        $external=@(Get-VMSwitch | Where-Object SwitchType -eq External)
                        $mgmt=Get-VMSwitch -Name 'Default Switch'
                        $name='Nuadha-Capture'
                        $disk=Join-Path (Get-VMHost).VirtualHardDiskPath 'Nuadha-Capture.vhdx'
                        if($external.Count -ne 1 -or !$mgmt -or (Get-VM | Where-Object Name -eq $name) -or (Test-Path -LiteralPath $disk)){exit 2}
                        $vm=New-VM -Name $name -Generation 2 -MemoryStartupBytes 4GB -SwitchName $mgmt.Name -NewVHDPath $disk -NewVHDSizeBytes 64GB
                        Set-VMProcessor -VM $vm -Count 2
                        Add-VMNetworkAdapter -VM $vm -Name Monitor -SwitchName $external[0].Name
                        $dvd=Add-VMDvdDrive -VM $vm -Path $iso -Passthru
                        Set-VMFirmware -VM $vm -FirstBootDevice $dvd -EnableSecureBoot On -SecureBootTemplate '{{(linux?"MicrosoftUEFICertificateAuthority":"MicrosoftWindows")}}'
                        """;
                    if(await RunElevatedHyperVAsync(script)!=0)throw new IOException("Check Hyper-V Manager for an existing or partially created VM. Quick setup requires the Default Switch and exactly one external switch.");
                    return "Created Nuadha-Capture. In Hyper-V Manager choose Connect, then Start. Install the OS, then use mirror setup above for Monitor.";
                },linux?"vm-linux":"vm-windows");
                Guide("Open Hyper-V Manager",Path.Combine(Environment.SystemDirectory,"virtmgmt.msc"));
            }else{
                Line("Game PC  >  router mirror source (both directions)  >  monitor port  >  second PC");
                Line("Mirror ingress and egress of the game PC port to a dedicated monitoring port. Alternatively connect a network tap inline and use its monitor output. Keep the management NIC on your normal network.");
                Guide("Screenshots   /   Port mirroring example (TP-Link, page 49)","https://static.tp-link.com/2020/202011/20201102/1910012911_Easy%20Smart%20Configuration%20Utility_UG.pdf#page=49");
            }
            Line(linux?"Linux x64   /   On the capture machine only":"Windows x64   /   On the capture machine only",18);
            if(!linux)Guide("Install Npcap inside the capture machine","https://npcap.com/#download");
            Line("Copy the matching distribution executable, SHA256SUMS and your game dump into a dedicated folder on the capture machine. Name the dump folder GameDump. Run the inspection command there and choose the private management IPv4 for the viewer. Allow TCP 8317 only from the game PC.");
            Job("Export verified "+(linux?"Linux":"Windows")+" viewer ZIP for transfer",async ()=>{
                var file=await PickDistribution(win,linux);
                if(file==null)return "Canceled.";
                var digest=await ReleaseDigest(file);
                if(digest!=(linux?ParserRelease.LinuxDigest:ParserRelease.WindowsDigest))
                    throw new IOException("Choose the current Airgetlam release for this platform.");
                var output=new SaveFileDialog{Title="Choose a new ZIP file",Filter="Viewer package|*.zip",FileName="Airgetlam-"+(linux?"linux":"windows")+"-x64.zip"};
                if(output.ShowDialog(win)!=true)return "Canceled.";
                if(!output.FileName.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a ZIP file.");
                var seed=await ParserRelease.GeneralSeed();
                await using var dest=new FileStream(output.FileName,FileMode.CreateNew,FileAccess.Write);
                using var archive=new System.IO.Compression.ZipArchive(dest,System.IO.Compression.ZipArchiveMode.Create);
                var name=Path.GetFileName(file);
                using(var entry=archive.CreateEntry(name,System.IO.Compression.CompressionLevel.Fastest).Open())
                using(var input=File.OpenRead(file))await input.CopyToAsync(entry);
                if(seed is {} db){
                    using var dbEntry=archive.CreateEntry("general.sqlite",System.IO.Compression.CompressionLevel.Fastest).Open();
                    using var dbInput=File.OpenRead(db.File);
                    await dbInput.CopyToAsync(dbEntry);
                }
                using(var writer=new StreamWriter(archive.CreateEntry("SHA256SUMS").Open()))
                    writer.Write(digest+"  "+name+"\n"+(seed is {} general?general.Digest+"  general.sqlite\n":""));
                return "Extract on the capture machine and add the GameDump folder separately. No personal data included.";
            });
            void Copy(string label,string cmd){
                page.Children.Add(new TextBox{Text=cmd,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas")});
                Btn(label,()=>CopyText(cmd));
            }
            Copy("Copy inspection command",linux?"uname -m; ip -br address; ip route; df -h .":"Get-NetIPConfiguration; Get-NetAdapter; Get-Service npcap; Get-Volume");
            var ip=new TextBox{ToolTip="Capture machine management IPv4"};
            page.Children.Add(ip);
            var command=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Text="Enter the management IPv4 above."};
            page.Children.Add(command);
            var copy=Btn("Copy viewer command for "+(linux?"Linux shell":"guest PowerShell"),()=>CopyText(command.Text));
            copy.IsEnabled=false;
            ip.TextChanged+=(_,_)=>{
                copy.IsEnabled=System.Net.IPAddress.TryParse(ip.Text.Trim(),out var addr)&&addr.AddressFamily==AddressFamily.InterNetwork&&!System.Net.IPAddress.IsLoopback(addr)&&
                    addr.GetAddressBytes() is [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_];
                if(copy.IsEnabled)url.Text=$"http://{addr}:8317";
                command.Text=copy.IsEnabled?(linux?"grep '  airgetlam$' SHA256SUMS | sha256sum -c - && chmod +x airgetlam && sudo setpriv --reuid=$(id -u) --regid=$(id -g) --clear-groups --no-new-privs --bounding-set=-all,+net_raw --inh-caps=-all,+net_raw --ambient-caps=-all,+net_raw ./airgetlam":
                    "if ((Get-Content SHA256SUMS) -contains ((Get-FileHash .\\airgetlam.exe).Hash + '  airgetlam.exe')) { .\\airgetlam.exe")+
                    $" serve -bind {addr} -port 8317 -api-port 0 -database "+(linux?"\"$PWD/me.sqlite\" -general-database \"$PWD/general.sqlite\"":"(Join-Path $PWD me.sqlite) -general-database (Join-Path $PWD general.sqlite)")+" -data GameDump -auction-timezone America/Los_Angeles"+
                    (linux?"":" } else { throw 'Checksum failed' }"):"Enter a private LAN IPv4 address.";
            };
        }
        if(adminRoute==null)
        {
            var pending=settings.PendingSetup;
            if(pending is "wsl-1" or "wsl-2" or "wsl-3" or "wsl-4" or "wsl-5")
                Configure("wsl",true,false,pending[^1]-'0');
            else if(pending=="existing") Configure("remote",false,true);
            else if(pending is "production-linux" or "production-windows" or "remote-linux" or "remote-windows")
                Configure(pending.Split('-')[0],pending.EndsWith("-linux"));
            else Start();
        }
        else if(adminRoute.StartsWith("wsl",StringComparison.Ordinal)) Configure("wsl",true,false,adminRoute switch {"wsl-debian"=>2,"wsl-feed"=>4,_=>1});
        else Configure("production",adminRoute!="vm-windows");
        win.ShowDialog();
    }
}
