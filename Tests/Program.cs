using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Nuadha;

if (args is ["--reader-recovery"])
{
    var saved = new ReaderAdapter("A","192.0.2.15",false);
    var route = new ReaderAdapter("B","192.0.2.16",true);
    if (ReaderAdapter.Choose([saved,route],"A") != saved ||
        ReaderAdapter.Choose([saved,route],null) != route ||
        ReaderAdapter.Choose([route],"A") != route) throw new Exception("Adapter recovery");
    try { ReaderAdapter.Choose([route,saved with {Gateway=true}],null); throw new Exception("Ambiguous route"); }
    catch (IOException) {}
    foreach (var pending in new[] { """{"device":"eth0"}""", """{"device":"pktmon0","ports":"123"}""" })
    {
        using var connection = System.Text.Json.JsonDocument.Parse("""{"running":true,"settings":{"device":"pktmon0"},"next":""" + pending + "}");
        try { MainWindow.RecoveryActive(connection.RootElement); throw new Exception("Pending capture settings were ignored"); }
        catch (IOException) {}
    }
    if (!MainWindow.NeedsReader(true,false,true,false,false,false,false) ||
        !MainWindow.NeedsReader(true,false,false,true,true,false,false) ||
        !MainWindow.NeedsReader(true,false,false,true,false,true,false) ||
        MainWindow.NeedsReader(true,false,false,true,true,false,true) ||
        MainWindow.NeedsReader(true,false,false,true,false,false,false) ||
        MainWindow.NeedsReader(true,false,false,false,true,false,false) ||
        MainWindow.NeedsReader(true,true,true,false,false,false,false) ||
        MainWindow.NeedsReader(false,false,true,false,false,false,false))
        throw new Exception("Unexpected reader recovery decision");
    Console.WriteLine("Reader recovery checks passed");
    return;
}

if (args is ["--browse"])
{
    var dir = Directory.CreateTempSubdirectory();
    try
    {
        var file = Path.Combine(dir.FullName, "mabi-patcher.exe");
        if (GameDataSettings.BrowseDirectory(file) != dir.FullName ||
            GameDataSettings.BrowseDirectory(dir.FullName) != dir.FullName ||
            GameDataSettings.BrowseDirectory("", dir.FullName) != dir.FullName ||
            GameDataSettings.BrowseDirectory("") != AppContext.BaseDirectory)
            throw new Exception("Unexpected browse folder");
        Console.WriteLine("Browse directory tests passed.");
    }
    finally { dir.Delete(); }
    return;
}

if (args is ["--headless-tables"])
{
    var folder=Directory.CreateTempSubdirectory();
    try {
        var db=Directory.CreateDirectory(Path.Combine(folder.FullName,"data","db"));
        File.WriteAllText(Path.Combine(db.FullName,"Race.xml"),"<test/>");
        File.WriteAllText(Path.Combine(db.FullName,"private.sqlite"),"private");
        var path=Path.Combine(folder.FullName,"seed.zip");
        MainWindow.PackTables(folder.FullName,path);
        using var archive=System.IO.Compression.ZipFile.OpenRead(path);
        if(archive.Entries.Count!=1 || archive.GetEntry("db/race.xml")==null)throw new Exception("Wrong Linux tables");
        Console.WriteLine("Headless table packaging passed.");
    } finally { folder.Delete(true); }
    return;
}

if (args is ["--capture-details"])
{
    foreach (bool restart in new[] { false, true })
    {
        using var http = new HttpClient(new CaptureResponses(restart));
        var info = await CaptureDetails.Read(http, "http://localhost");
        if (info.Restart != restart || info.Clients != (restart ? "Client counts unavailable" : "1 active   0 degraded"))
            throw new Exception("Optional capture endpoints must fail independently");
    }
    Console.WriteLine("Capture details checks passed");
    return;
}

if (args is ["--verify-stonks"])
{
    var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    var path = Path.Combine(folder, "MabiStonks.exe");
    try
    {
        var release = await CompanionRelease.Find(new AppEntry("test", "MabiStonks", path, ""), newInstall: true)
            ?? throw new Exception("Missing MabiStonks release");
        Directory.CreateDirectory(folder);
        await CompanionRelease.DownloadVerified(CompanionRelease.Repository(release.Entry)!, release.Asset, release.Digest, path);
        if (await CompanionRelease.Find(release.Entry) != null) throw new Exception("Version mismatch");
        if (!File.Exists(path)) throw new Exception("Missing installed file");
        Console.WriteLine($"Verified MabiStonks {release.Version}");
    }
    finally { File.Delete(path); if (Directory.Exists(folder)) Directory.Delete(folder); }
    return;
}

if (args is ["--update-scope"])
{
    using (var deployments = System.Text.Json.JsonDocument.Parse("""[{},{"deployment":""},{"deployment":null},{"deployment":"ready"}]"""))
    {
        if (!deployments.RootElement.EnumerateArray().Select(ViewerUpdates.HasGuestUpdater).SequenceEqual(new[]{false,false,false,true}))
            throw new Exception("Standalone viewers must not use the private guest updater.");
    }
    if (!ViewerUpdates.ManagedHere("wsl") || !ViewerUpdates.ManagedHere("production") ||
        ViewerUpdates.ManagedHere("remote") || ViewerUpdates.ManagedHere("unknown"))
        throw new Exception("Unexpected update target");
    var config = new Settings { RemoteAddress = "http://guest:8317", RemoteUpdateUser = "operator" };
    if (ViewerUpdates.RemoteEnabled(config,config.RemoteAddress)) throw new Exception("Missing opt-in");
    config.RemoteUpdateAddress = config.RemoteAddress;
    if (!ViewerUpdates.RemoteEnabled(config,config.RemoteAddress) || ViewerUpdates.RemoteEnabled(config,"http://other:8317"))
        throw new Exception("Invalid SSH scope");
    config.RemoteUpdateUser = "-oProxyCommand";
    if (ViewerUpdates.RemoteEnabled(config,config.RemoteAddress)) throw new Exception("Invalid user");
    Console.WriteLine("Update scope passed");
    return;
}

if (args is ["--process-check"])
{
    using var current = Process.GetCurrentProcess();
    if (!AppManager.MatchesExecutable(current, Environment.ProcessPath!) ||
        AppManager.MatchesExecutable(current, typeof(AppManager).Assembly.Location))
        throw new Exception("Executable matching failed");
    var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    using var ended = Process.Start(new ProcessStartInfo(cmd, "/d /c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
    ended.WaitForExit();
    if (AppManager.MatchesExecutable(ended, cmd)) throw new Exception("Matched exited process");
    Console.WriteLine("Process checks passed");
    return;
}

if (WslCommands.BashScript("cd /opt/airgetlam\r\ntest -x airgetlam\nexit\r\n") !=
    "cd /opt/airgetlam\ntest -x airgetlam\nexit\n")
    throw new Exception("Windows line endings leaked into Debian commands");

var linuxHash = new string('a', 64);
var linuxRelease = """{"assets":[{"name":"airgetlam.exe","digest":"sha256:other"},{"name":"airgetlam","digest":"sha256:HASH"}]}""".Replace("HASH", linuxHash);
if (!ViewerUpdates.OfflineMatches(linuxRelease, linuxHash) || ViewerUpdates.OfflineMatches(linuxRelease, new string('b', 64)))
    throw new Exception("Offline Linux version comparison failed");
try { ViewerUpdates.OfflineMatches(linuxRelease, ""); throw new Exception("Accepted missing installed hash"); }
catch (InvalidDataException) { }

foreach (var (region, rate, dungeon, recent, allowUpdate) in new[] {
    (14, 0, false, false, true), (0, 0, false, false, false),
    (14, 1, false, false, false), (14, 0, true, false, false), (14, 0, false, true, false) })
{
    var snapshot = new Dictionary<string,object> { ["active"]=true, ["degraded"]=false,
        ["region"]=region, ["region_template"]=0, ["bachram"]=new {value=5, rate}, ["server_time"]=DateTimeOffset.UtcNow };
    if (dungeon) snapshot["dungeon"]=new {};
    if (recent) snapshot["party_combat_at"]=DateTimeOffset.UtcNow;
    if (ViewerUpdates.SafeForUpdate(System.Text.Json.JsonSerializer.SerializeToElement(snapshot)) != allowUpdate)
        throw new Exception("Unexpected gameplay update decision");
}
foreach (var (remote, value, rate, allowed) in new[] {
    (true,0,0,true), (false,0,0,false), (true,0,1,false), (true,5,0,false) })
{
    var state = System.Text.Json.JsonSerializer.SerializeToElement(new {
        active=true, degraded=false, region=0, region_template=0, bachram=new {value,rate} });
    if (ViewerUpdates.SafeForUpdate(state, remote) != allowed)
        throw new Exception("Unexpected missing region decision");
}
foreach (var (region,template,map,path,allowed) in new[] {
    (4016,4016,"TR_main_field_01","",true), (35026,4016,"TR_main_field_01","",false),
    (35088,0,"","data/world/TR_main_field_01/region_variation_empty_715500.xml",false),
    (35088,0,"","region_variation_718000.xml",false), (438,0,"","",false),
    (45000,0,"Longa Ruins Dungeon Lobby","",true), (5038,0,"MNN_temple","",true),
    (35026,501,"Avon_main_field","",true), (35026,502,"","",false),
    (401,0,"Tara_main_field","region_variation_700008.xml",false),
    (60217,0,"","",false), (125,0,"","",true), (126,0,"","",false)
})
{
    var state = System.Text.Json.JsonSerializer.SerializeToElement(new {
        active=true, degraded=false, region, region_template=template, region_map=map,
        region_path=path, bachram=new {value=0,rate=0} });
    if (ViewerUpdates.SafeForUpdate(state)!=allowed) throw new Exception($"Region check failed for {region}/{template} {path}");
}
if (!ViewerUpdates.UpdateSucceeded("Deployed abc. Capture active, capture gap. Logging resumed.") ||
    !ViewerUpdates.UpdateSucceeded("Up to date (abc).") ||
    ViewerUpdates.UpdateSucceeded("Waiting for the VM to record packets. (unverified)") ||
    ViewerUpdates.UpdateSucceeded("guest handoff failed"))
    throw new Exception("Unexpected update dialog decision.");
// Simulate a WSL forwarder resetting the first connection during restart.
using (var viewerProbe = new TcpListener(IPAddress.Loopback, 0))
{
    viewerProbe.Start();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
    var read = WslAirgetlam.ReadViewerAsync($"http://{viewerProbe.LocalEndpoint}/api/v2/connection");
    for (int attempt = 0; attempt < 2; attempt++)
    {
        using var peer = await viewerProbe.AcceptTcpClientAsync(deadline.Token);
        var stream = peer.GetStream();
        using var reader = new StreamReader(stream);
        if (await reader.ReadLineAsync(deadline.Token) != "GET /api/v2/connection HTTP/1.1")
            throw new Exception("Expected viewer status read");
        while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 }) { }
        if (attempt == 0) peer.LingerState = new LingerOption(true, 0);
        else await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray());
    }
    if (await read != "ok") throw new Exception("Viewer reconnect failed");
}
var publicApp = new AppEntry("test", "Looted", "LOOTED.exe", "");
if (CompanionRelease.Repository(publicApp) != "Looted" ||
    CompanionRelease.Repository(publicApp with { Executable = "custom.exe" }) != null)
    throw new Exception("Incorrect public companion lookup");
if (Environment.GetEnvironmentVariable("NUADHA_TEST_LOOTED") == "1")
{
    var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    var path = Path.Combine(folder, "Looted.exe");
    try
    {
        var release = await CompanionRelease.Find(publicApp with { Executable = path }, newInstall: true)
            ?? throw new Exception("Missing Looted release");
        Directory.CreateDirectory(folder);
        await CompanionRelease.DownloadVerified(CompanionRelease.Repository(publicApp)!, release.Asset, release.Digest, path);
        if (await CompanionRelease.Find(release.Entry) != null) throw new Exception("Version mismatch");
        if (!File.Exists(path)) throw new Exception("Missing installed file");
        Console.WriteLine($"Verified Looted {release.Version}");
    }
    finally { File.Delete(path); if (Directory.Exists(folder)) Directory.Delete(folder); }
}
if (CompanionRelease.DefaultFolder("Looted") != System.IO.Path.Combine(AppContext.BaseDirectory, "Companions", "Looted"))
    throw new Exception("Incorrect companion install directory");
if (Environment.GetEnvironmentVariable("NUADHA_TEST_GAMEPLAY")=="1") return;

if(Environment.GetEnvironmentVariable("NUADHA_TEST_PYTHON")=="1")
    Console.WriteLine("Packet reader Python: " + (await MainWindow.ReaderPython() ?? throw new Exception("No compatible Python found.")));

if(Environment.GetEnvironmentVariable("NUADHA_TEST_RELEASE")=="1"){
    foreach(var linux in new[]{true,false})
        Console.WriteLine("Verified "+Path.GetFileName(await ParserRelease.Fetch(linux)));
}

var packagesTest = Directory.CreateTempSubdirectory("NuadhaPackages");
try
{
    var root = packagesTest.FullName;
    var nexon = Directory.CreateDirectory(Path.Combine(root, @"Nexon\Mabinogi\appdata\package")).FullName;
    var custom = Path.Combine(root, "Custom Library");
    var steam = Directory.CreateDirectory(Path.Combine(custom, @"steamapps\common\Mabinogi\package")).FullName;
    Directory.CreateDirectory(Path.Combine(root, "steamapps"));
    File.WriteAllText(Path.Combine(root, @"steamapps\libraryfolders.vdf"), "\"path\"  \"" + custom.Replace(@"\", @"\\") + "\"");
    File.WriteAllText(Path.Combine(steam, "data_00001.it"), "test");
    if (MainWindow.FindPackages([root], [root]) != steam) throw new Exception("Steam library detection failed.");
    File.WriteAllText(Path.Combine(nexon, "data_00001.it"), "test");
    if (MainWindow.FindPackages([root], []) != nexon) throw new Exception("Nexon package detection failed.");
}
finally { packagesTest.Delete(true); }
Console.WriteLine("Detected packages: " + MainWindow.DetectPackageDirectory());

if (!WslCommands.RequiresRestart(0, "The requested operation is successful. Changes will not be effective until the system is rebooted.") ||
    !WslCommands.RequiresRestart(3010, "") || !WslCommands.RequiresRestart(0, "Restart required") ||
    WslCommands.RequiresRestart(0, "No restart is required.") ||
    WslCommands.RequiresRestart(0, "The most recent version of Windows Subsystem for Linux is already installed."))
    throw new Exception("Incorrect WSL reboot handling.");

var installer = new WslCommands("--install\r\n --distribution, -d\r\n --inbox --no-distribution --no-launch, -n --web-download --list --status --help");
var modern = new WslCommands("--install --no-distribution --no-launch --web-download --update --exec");
var legacy = new WslCommands("--install --no-launch --exec --update");
if (installer.CanUpdate || installer.Bootstrap(true) != "--install --no-distribution --web-download" ||
    installer.Bootstrap(false) != "--install --no-distribution" || modern.Bootstrap(true) != null ||
    !modern.CanUpdate || modern.Debian(true) != "--install -d Debian --no-launch --web-download" ||
    legacy.Debian(true) != "--install -d Debian --no-launch" || new WslCommands("").Debian(true) != null)
    throw new Exception("WSL setup selected incompatible options.");

if (new Settings().AutoUpdateApps ||
    CompanionRelease.ParseVersion("v1.2.3+build") != new Version(1,2,3,0) ||
    CompanionRelease.Repository(new AppEntry("test", "Custom", "custom.exe", "")) != null)
    throw new Exception("Unexpected update defaults, version or repository mapping.");

if (args is ["--deploy-wsl"])
{
    string revision = await ViewerUpdates.LatestAsync();
    Console.WriteLine(await ViewerUpdates.CheckAsync("wsl", "", revision, true));
    return;
}
if (args is ["--refresh-parser"])
{
    var old = """{"tag_name":"v0.1.8","body":"Built from b7f093c."}""";
    var result = ViewerUpdates.ReleaseInfo(await ViewerUpdates.RefreshParserRelease(old));
    if (!(await ViewerUpdates.LatestAsync()).StartsWith(result.Revision, StringComparison.Ordinal))
        throw new Exception("Public and private builds differ.");
    Console.WriteLine(result);
    return;
}
if (args is ["--update-checks"])
{
    string revision = new string('a', 40);
    var command = ViewerUpdates.GuestBuild(revision, @"C:\temp\archive with spaces");
    if (command.UseShellExecute || command.ArgumentList[1] != "Debian" ||
        !command.ArgumentList[7].Contains("microsoft-standard-WSL2") ||
        !command.ArgumentList[7].Contains("sidekick -replace") ||
        command.ArgumentList[9] != revision || command.ArgumentList[7].Contains(revision))
        throw new Exception("Guest boundary failed.");
    try { ViewerUpdates.GuestBuild("main", "bad"); throw new Exception("Accepted a branch name."); }
    catch (ArgumentException) { }
    Console.WriteLine("Deployment checks passed.");
    return;
}
if (args is ["--viewer-versions"])
{
    if (ViewerUpdates.Valid("main") || ViewerUpdates.Valid(new string('a', 40) + "\n"))
        throw new Exception("Invalid revision accepted.");
    var head = await ViewerUpdates.LatestAsync();
    var config = SettingsStore.Load();
    foreach (var source in new[] { "wsl", "production" })
        Console.WriteLine(source + " - " + await ViewerUpdates.CheckAsync(source, config.ProductionAddress, head, false));
    return;
}

if (args is ["--wsl"])
{
    var wslSettings = new Settings();
    var wslManager = new AppManager(wslSettings);
    if (wslManager.Entries().Length != 0) throw new Exception("WSL must be opt-in.");
    wslSettings.Airgetlam = new AirgetlamProfile();
    if (wslManager.Entries().Single() != WslAirgetlam.Entry || wslSettings.Apps.Count != 0)
        throw new Exception("WSL viewer leaked into the Windows executable list.");
    var game = new GameDataSettings(DumpLocation: Path.GetTempPath(), DumpRoot: AppContext.BaseDirectory);
    var paths = wslSettings.Airgetlam.Sources(game);
    if (paths[0] != AppContext.BaseDirectory || paths.Skip(1).Any(x => x != "-"))
        throw new Exception("Dump precedence or seed defaults incorrect.");
    var command = WslAirgetlam.Command("prepare", @"C:\two words\x$test.json");
    if (Path.GetFileName(command.FileName) != "wsl.exe" || command.UseShellExecute ||
        command.ArgumentList[1] != "Debian" || !command.ArgumentList[7].Contains("microsoft-standard-WSL2") ||
        command.ArgumentList[7].Contains("x$test") || command.ArgumentList.Last() != @"C:\two words\x$test.json")
        throw new Exception("Invalid WSL command boundary.");
    try { new AirgetlamProfile("relative.json").Sources(game); throw new Exception("Accepted relative path."); }
    catch (InvalidOperationException) { }
    var launch = WslAirgetlam.Command("launch", "builtin", @"C:\game dump");
    if (launch.ArgumentList[^1] != @"C:\game dump" ||
        !launch.ArgumentList[7].Contains("export GOMAXPROCS=2 GOMEMLIMIT=1536MiB") ||
        !launch.ArgumentList[7].Contains("if [[ $1 == prepare ]]; then mv") ||
        !launch.ArgumentList[7].Contains("-auction-timezone America/Los_Angeles") ||
        !launch.ArgumentList[7].Contains("-data \"$data\""))
        throw new Exception("Missing dump or Pacific auction time zone.");
    if (ViewerUpdates.Sources(new Settings()).Any() ||
        ViewerUpdates.Sources(new Settings { CompanionSource="wsl" }).Single().Key != "wsl" ||
        ViewerUpdates.Sources(new Settings { ProductionConfigured=true }).Single().Key != "production" ||
        ViewerUpdates.ReleaseInfo("""{"tag_name":"v0.1.5","body":"Built from d4359a5."}""").Revision != "d4359a5")
        throw new Exception("Public update routing or release metadata failed");
    var discoveryPeer = new System.Net.IPEndPoint(System.Net.IPAddress.Parse("192.168.1.2"), 8318);
    if (CompanionRouting.ParseReply(discoveryPeer, "AIRGETLAM_SERVICE_V2 8318"u8.ToArray()) != "http://192.168.1.2:8318" ||
        CompanionRouting.ParseReply(discoveryPeer, "AIRGETLAM_SERVICE_V2 8318/path"u8.ToArray()) != null ||
        CompanionRouting.ParseReply(discoveryPeer, "AIRGETLAM_SERVICE_V2 65536"u8.ToArray()) != null)
        throw new Exception("Airgetlam discovery reply validation");
    var wsl = CompanionRouting.Resolve("wsl", wslSettings.ProductionAddress);
    var production = CompanionRouting.Resolve("production", wslSettings.ProductionAddress);
    var remote = CompanionRouting.Resolve("remote", wslSettings.ProductionAddress, "http://other:8317/");
    if (remote.Address != "http://other:8317" || new GameDataSettings().ReleaseRepository != "Root50199/mabi-pack2")
        throw new Exception("Unexpected separate-machine routing or patcher defaults.");
    foreach (var app in new[] { "Looted", "TuanTimer", "MabiStonks", "MabiPartyBuilderCompanion", "MabiCharacterSimulator" })
    {
        var entry = new AppEntry("test", app, app + ".exe", "");
        var info = new ProcessStartInfo(entry.Executable) { UseShellExecute = false };
        info.Environment["ELECTRON_RUN_AS_NODE"] = "1";
        info.Environment["VITE_DEV_SERVER_URL"] = "http://localhost:5173";
        CompanionRouting.Apply(entry, info, wsl);
        foreach (var variable in new[] { "ELECTRON_RUN_AS_NODE", "VITE_DEV_SERVER_URL" })
            if (info.Environment.ContainsKey(variable) != (app != "MabiCharacterSimulator"))
                throw new Exception("Unexpected Electron launch environment for " + app);
        if (info.Environment[CompanionRouting.Variable] != "http://127.0.0.1:18317") throw new Exception(app);
        CompanionRouting.Apply(entry, info, production);
        if (info.Environment[CompanionRouting.Variable] != wslSettings.ProductionAddress) throw new Exception(app);
        CompanionRouting.Apply(entry, info, CompanionRouting.Resolve("default", ""));
        if (info.Environment.ContainsKey(CompanionRouting.Variable)) throw new Exception(app);
        CompanionRouting.Apply(WslAirgetlam.Entry, info, wsl);
        if (info.Environment.ContainsKey(CompanionRouting.Variable)) throw new Exception("Routed server");
    }
    try { CompanionRouting.Resolve("http://other/", ""); throw new Exception("Accepted arbitrary source"); }
    catch (InvalidOperationException) { }
    Console.WriteLine("WSL configuration and companion routing checks passed.");
    return;
}

if (args.Length == 3 && args[0] == "--cards")
{
    string executable = Path.GetFullPath(args[1]);
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        MainWindow? window = null;
        AppManager? manager = null;
        try
        {
            var settings = new Settings
            {
                Token = new string('A', 64),
                Apps = Enumerable.Range(0, 16)
                    .Select(i => new AppEntry(i.ToString(), i == 0 ? "Nuadha fixture" : $"Companion {i}", executable, "")).ToList()
            };
            using (var port = new TcpListener(IPAddress.Loopback, 0))
            {
                port.Start();
                settings.Port = ((IPEndPoint)port.LocalEndpoint).Port;
            }
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=Nuadha cards test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            manager = new AppManager(settings);
            var api = ControlApi.StartAsync(manager, settings, certificate).GetAwaiter().GetResult();
            var application = new System.Windows.Application();
            using var instance = SingleInstance.Start(application)
                ?? throw new Exception("Another Nuadha instance is already running.");
            window = new MainWindow(manager, settings, api);
            window.Show();
            window.UpdateLayout();
            foreach (var state in new[] { System.Windows.WindowState.Normal, System.Windows.WindowState.Maximized })
            {
                window.WindowState = state;
                window.WindowState = System.Windows.WindowState.Minimized;
                if (window.IsVisible) throw new Exception("Minimize did not hide Nuadha.");
                using var duplicate = Process.Start(new ProcessStartInfo(Path.GetFullPath(args[2])) { UseShellExecute = false })
                    ?? throw new Exception("Could not start a duplicate instance.");
                WaitUntil(() => duplicate.HasExited && window.IsVisible && window.WindowState == state,
                    $"A duplicate did not restore the {state} window.");
                if (duplicate.ExitCode != 0) throw new Exception("The duplicate instance failed.");
            }
            window.WindowState = System.Windows.WindowState.Normal;
            var cards = (System.Windows.Controls.ItemsControl)window.FindName("Apps");
            if (cards.Items.Count != 16) throw new Exception("Expected 16 application cards.");
            var first = (System.Windows.DependencyObject)cards.ItemContainerGenerator.ContainerFromIndex(0);
            var buttons = Descendants(first).OfType<System.Windows.Controls.Button>().ToDictionary(b => b.Content.ToString()!);
            if (!buttons["Launch"].IsEnabled || buttons["Close"].IsEnabled || !buttons["Remove"].IsEnabled)
                throw new Exception("Stopped card controls are incorrect.");
            buttons["Launch"].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => manager.Statuses()[0].State == "running", "Card launch did not start the fixture.");
            WaitUntil(() =>
            {
                var container = cards.ItemContainerGenerator.ContainerFromIndex(0);
                return container is not null && Descendants(container).OfType<System.Windows.Controls.Button>()
                    .Any(b => Equals(b.Content, "Close") && b.IsEnabled);
            }, "Running card did not enable Close.");
            int runningPid = manager.Statuses()[0].ProcessIds.Single();
            using var running = Process.GetProcessById(runningPid);
            nint fixtureWindow = 0;
            WaitUntil(() => (fixtureWindow = FixtureWindow(running)) != 0, "The fixture window did not appear.");
            ShowWindow(fixtureWindow, 6);
            WaitUntil(() => IsIconic(fixtureWindow), "The test fixture did not minimize.");
            first = (System.Windows.DependencyObject)cards.ItemContainerGenerator.ContainerFromIndex(0);
            var activate = Descendants(first).OfType<System.Windows.Controls.Button>()
                .Single(b => Equals(b.Content, "Bring to front") && b.IsEnabled);
            activate.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => !IsIconic(fixtureWindow), "Bring to front did not restore the fixture.");
            ShowWindow(fixtureWindow, 0);
            WaitUntil(() => !IsWindowVisible(fixtureWindow), "The test fixture did not hide.");
            WaitUntil(() =>
            {
                var container = cards.ItemContainerGenerator.ContainerFromIndex(0);
                return container is not null && Descendants(container).OfType<System.Windows.Controls.Button>()
                    .Any(b => Equals(b.Content, "Bring to front") && b.IsEnabled);
            }, "Bring to front did not become available again.");
            first = (System.Windows.DependencyObject)cards.ItemContainerGenerator.ContainerFromIndex(0);
            Descendants(first).OfType<System.Windows.Controls.Button>().Single(b => Equals(b.Content, "Bring to front"))
                .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => IsWindowVisible(fixtureWindow), "Bring to front did not restore a tray-hidden window.");
            if (manager.Statuses()[0].ProcessIds.Single() != runningPid)
                throw new Exception("Bring to front replaced the running instance.");
            WaitUntil(() =>
            {
                var container = cards.ItemContainerGenerator.ContainerFromIndex(0);
                return container is not null && Descendants(container).OfType<System.Windows.Controls.Button>()
                    .Any(b => Equals(b.Content, "Close") && b.IsEnabled);
            }, "Close did not become available after restoring the window.");
            first = (System.Windows.DependencyObject)cards.ItemContainerGenerator.ContainerFromIndex(0);
            Descendants(first).OfType<System.Windows.Controls.Button>().Single(b => Equals(b.Content, "Close"))
                .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitUntil(() => manager.Statuses()[0].State == "stopped", "Card close did not stop the fixture.");
            window.Close();
            window = null;
            application.Shutdown();
        }
        catch (Exception ex) { failure = ex; }
        finally
        {
            if (manager is not null && manager.Statuses()[0].State == "running")
            {
                try { Task.Run(() => manager.ControlAsync("0", "stop")).GetAwaiter().GetResult(); }
                catch (Exception ex) { failure = new AggregateException(failure ?? ex, ex); }
            }
            window?.Close();
        }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure is not null) throw new Exception("Card test failed.", failure);
    Console.WriteLine("Nuadha card layout and controls passed.");
    return;
}

static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject parent)
{
    for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
    {
        var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
        yield return child;
        foreach (var descendant in Descendants(child)) yield return descendant;
    }
}

static void WaitUntil(Func<bool> condition, string message)
{
    var deadline = DateTime.UtcNow.AddSeconds(12);
    while (!condition())
    {
        if (DateTime.UtcNow >= deadline) throw new Exception(message);
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }
}

if (args.Length == 1 && args[0] == "--tray")
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var application = new System.Windows.Application();
            var window = new System.Windows.Window { Title = "Nuadha tray test", Width = 400, Height = 300 };
            var tray = new TrayController(window);
            window.Show();
            foreach (var state in new[] { System.Windows.WindowState.Normal, System.Windows.WindowState.Maximized })
            {
                window.WindowState = state;
                window.WindowState = System.Windows.WindowState.Minimized;
                if (window.IsVisible) throw new Exception($"Minimizing from {state} did not hide the window.");
                tray.Restore();
                if (!window.IsVisible || window.WindowState != state)
                    throw new Exception($"Restoring from {state} did not restore visibility and window state.");
            }
            window.Close();
            application.Shutdown();
        }
        catch (Exception ex) { failure = ex; }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure is not null) throw new Exception("Tray test failed.", failure);
    Console.WriteLine("Nuadha tray minimize and restore checks passed.");
    return;
}

if (args.Length == 1 && args[0] == "--probe-running")
{
    var actual = SettingsStore.Load();
    using var actualCertificate = SettingsStore.GetCertificate(actual);
    byte[] actualHash = SHA256.HashData(actualCertificate.RawData);
    using var actualHandler = new HttpClientHandler
    {
        UseProxy = false,
        ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            cert is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), actualHash)
    };
    using var actualClient = new HttpClient(actualHandler) { BaseAddress = new Uri($"https://127.0.0.1:{actual.Port}") };
    if ((await actualClient.GetAsync("/v1/apps")).StatusCode != HttpStatusCode.Unauthorized)
        throw new Exception("The running server accepted an unauthenticated request.");
    actualClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actual.Token);
    var status = await actualClient.GetAsync("/v1/apps");
    if (!status.IsSuccessStatusCode)
        throw new Exception("The running server rejected the authenticated request.");
    using var document = System.Text.Json.JsonDocument.Parse(await status.Content.ReadAsStringAsync());
    if (document.RootElement.GetArrayLength() != actual.Apps.Count + (actual.Airgetlam is null ? 0 : 1))
        throw new Exception("The release did not load all configured companions.");
    Console.WriteLine("Running Nuadha API passed pinning, authentication, and initial configuration checks.");
    return;
}

if (args.Length is < 1 or > 3) throw new ArgumentException("Supply the fixture path, an optional equivalent alias, and an optional export test directory.");
string fixture = Path.GetFullPath(args[0]);
string id = Guid.NewGuid().ToString("N");
var settings = new Settings
{
    Token = new string('A', 64),
    Apps = [new AppEntry(id, "Nuadha fixture", fixture, "")]
};
using (var port = new TcpListener(IPAddress.Loopback, 0))
{
    port.Start();
    settings.Port = ((IPEndPoint)port.LocalEndpoint).Port;
}
using var rsa = RSA.Create(2048);
var request = new CertificateRequest("CN=Nuadha tests", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
var certificate = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx, "test"),
    "test", X509KeyStorageFlags.UserKeySet);
byte[] expected = SHA256.HashData(certificate.RawData);
string diagnostics = Path.Combine(Path.GetTempPath(), $"nuadha-tests-{id}");
var manager = new AppManager(settings, diagnostics);
string export = Path.Combine(args.Length == 3 ? Path.GetFullPath(args[2]) : Path.GetTempPath(), $"nuadha-export-{Guid.NewGuid():N}.json");
try
{
    CredentialExport.Write(export, settings, Convert.ToHexString(expected));
    var file = new FileInfo(export);
    var acl = System.IO.FileSystemAclExtensions.GetAccessControl(file);
    CheckAcl(acl.AreAccessRulesProtected && acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count == 2,
        "Exported credentials must have a protected, restricted ACL.");
    bool refusedOverwrite = false;
    try { CredentialExport.Write(export, settings, Convert.ToHexString(expected)); }
    catch (IOException) { refusedOverwrite = true; }
    CheckAcl(refusedOverwrite, "Credential export must not overwrite an existing file.");
}
finally { if (File.Exists(export)) File.Delete(export); }
static void CheckAcl(bool condition, string message) { if (!condition) throw new Exception(message); }
await using var server = await ControlApi.StartAsync(manager, settings, certificate);
using var handler = new HttpClientHandler
{
    UseProxy = false,
    ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
        cert is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), expected)
};
using var client = new HttpClient(handler) { BaseAddress = new Uri($"https://127.0.0.1:{settings.Port}") };
void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
Check((await client.GetAsync("/v1/apps")).StatusCode == HttpStatusCode.Unauthorized, "Unauthenticated request was accepted.");
Check((await client.PostAsync("/v1/airgetlam/source/wsl", null)).StatusCode == HttpStatusCode.Unauthorized,
    "An unauthenticated source switch was accepted.");
Check((await client.GetAsync($"/v1/apps/{id}/logs")).StatusCode == HttpStatusCode.Unauthorized,
    "An unauthenticated diagnostics request was accepted.");
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('B', 64));
Check((await client.GetAsync("/v1/apps")).StatusCode == HttpStatusCode.Unauthorized, "Invalid token was accepted.");
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
Check((await client.GetAsync("/v1/apps")).IsSuccessStatusCode, "Authenticated status request failed.");
Check((await client.GetStringAsync("/v1/airgetlam/source")).Contains("default"), "Wrong initial source.");
Check((await client.PostAsync("/v1/airgetlam/source/arbitrary", null)).StatusCode == HttpStatusCode.Conflict,
    "An arbitrary source was accepted.");
Check((await client.GetAsync($"/v1/apps/{Guid.NewGuid():N}/logs")).StatusCode == HttpStatusCode.NotFound,
    "Diagnostics exposed an unmanaged app.");
Check((await client.PostAsync($"/v1/apps/{Guid.NewGuid():N}/start", null)).StatusCode == HttpStatusCode.Conflict,
    "An unconfigured application was accepted.");
Check((await client.PostAsync($"/v1/apps/{id}/start", null)).IsSuccessStatusCode, "Start failed.");
Process? child = null;
try
{
    for (int i = 0; i < 80; i++)
    {
        var state = manager.Statuses().Single();
        if (state.ProcessIds.Length == 1)
        {
            child ??= Process.GetProcessById(state.ProcessIds[0]);
            child.Refresh();
            if (FixtureWindow(child) != 0) break;
        }
        await Task.Delay(100);
    }
    Check(child is not null && FixtureWindow(child) != 0, "Fixture did not open.");
    if (args.Length >= 2)
    {
        var alias = new AppManager(new Settings { Apps = [new AppEntry(id, "Fixture", Path.GetFullPath(args[1]), "")] });
        Check(alias.Statuses().Single().State == "running", "An equivalent executable path was not recognized.");
    }
    int firstPid = child!.Id;
    Check((await client.PostAsync($"/v1/apps/{id}/restart", null)).IsSuccessStatusCode, "Restart failed.");
    Check(child.HasExited, "Restart did not close the first process.");
    child.Dispose();
    child = null;
    for (int i = 0; i < 80; i++)
    {
        var state = manager.Statuses().Single();
        if (state.ProcessIds.Length == 1 && state.ProcessIds[0] != firstPid)
        {
            child ??= Process.GetProcessById(state.ProcessIds[0]);
            child.Refresh();
            if (FixtureWindow(child) != 0) break;
        }
        await Task.Delay(100);
    }
    Check(child is not null && FixtureWindow(child) != 0, "Restarted fixture did not open.");
    ShowWindow(FixtureWindow(child!), 0);
    var stopped = await client.PostAsync($"/v1/apps/{id}/stop", null);
    Check(stopped.IsSuccessStatusCode, "Stopping a hidden window failed: " + await stopped.Content.ReadAsStringAsync());
    Check(child!.HasExited && manager.Statuses().Single().State == "stopped", "Stopped process is still running.");
    string trace = "";
    for (int i = 0; i < 20 && !trace.Contains("process-exited", StringComparison.Ordinal); i++)
    {
        trace = await client.GetStringAsync($"/v1/apps/{id}/logs");
        if (!trace.Contains("process-exited", StringComparison.Ordinal)) await Task.Delay(100);
    }
    Check(trace.Contains("process-started", StringComparison.Ordinal) &&
        trace.Contains("process-exited", StringComparison.Ordinal) &&
        trace.Contains("diagnostic fixture stderr", StringComparison.Ordinal),
        "The authenticated diagnostics stream did not contain launch, exit and standard error records.");
    Console.WriteLine("Nuadha authenticated API and process lifecycle checks passed.");
}
finally
{
    if (child is not null)
    {
        if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(); }
        child.Dispose();
    }
    if (Directory.Exists(diagnostics))
    {
        foreach (string path in Directory.EnumerateFiles(diagnostics)) File.Delete(path);
        Directory.Delete(diagnostics);
    }
}

[DllImport("user32.dll")] static extern bool IsIconic(nint window);
[DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
[DllImport("user32.dll")] static extern bool ShowWindow(nint window, int command);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string? className, string title);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint processId);
static nint FixtureWindow(Process process)
{
    nint window = FindWindow(null, "Nuadha fixture");
    GetWindowThreadProcessId(window, out uint pid);
    return pid == process.Id ? window : 0;
}

sealed class CaptureResponses(bool restart) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        bool isRestart = request.RequestUri!.AbsolutePath == "/api/v2/restart";
        return Task.FromResult(isRestart != restart ? new HttpResponseMessage(HttpStatusCode.NotFound) :
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(isRestart
                ? """{"available":true,"pending":false}""" : """{"clients":[{"active":true,"degraded":false}]}""") });
    }
}
