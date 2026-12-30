using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nuadha;

internal sealed record GameDataSettings(string Patcher = "", string InstalledTag = "",
    string ReleaseRepository = "Root50199/mabi-pack2",
    string PackageDirectory = "", string DumpLocation = "", string DumpRoot = "", string GameRoot = "")
{
    internal static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha");
    private static string SettingsPath => Path.Combine(DirectoryPath, "game-data.json");

    internal static GameDataSettings Load() => File.Exists(SettingsPath)
        ? JsonSerializer.Deserialize<GameDataSettings>(File.ReadAllText(SettingsPath)) ?? new()
        : new();

    internal static string NormalizePackage(string? path)
    {
        string folder = path?.Trim() ?? "";
        if (folder.Length == 0) return "";
        string child = Path.Combine(folder, "package");
        return Directory.Exists(child) ? child : folder;
    }

    internal static string BrowseDirectory(string current, string? fallback = null)
    {
        var path = current.Trim().Trim('"');
        if (Directory.Exists(path)) return Path.GetFullPath(path);
        if (Path.GetDirectoryName(path) is string parent && Directory.Exists(parent))
            return Path.GetFullPath(parent);
        return Directory.Exists(fallback) ? fallback : AppContext.BaseDirectory;
    }

    internal void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        string temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, SettingsPath, overwrite: true);
    }

    internal string DisplayVersion => !File.Exists(Patcher) ? "Not installed"
        : !string.IsNullOrWhiteSpace(InstalledTag) ? InstalledTag
        : FileVersionInfo.GetVersionInfo(Patcher).ProductVersion ?? "Unknown";
}

public partial class MainWindow
{
    internal static string? DetectPackageDirectory()
    {
        var roots = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
            .Select(d => d.Name).Prepend(Path.GetPathRoot(Environment.SystemDirectory)!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var steam = new List<string>();
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string path
                && Path.IsPathFullyQualified(path)) steam.Add(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        foreach (var root in roots)
            foreach (var folder in new[] { @"Program Files (x86)\Steam", @"Program Files\Steam", "Steam", "SteamLibrary" })
                steam.Add(Path.Combine(root, folder));
        return FindPackages(roots, steam);
    }

    internal static string? FindPackages(IEnumerable<string> roots, IEnumerable<string> steam)
    {
        static bool HasArchives(string folder)
        {
            try { return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.it").Any(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
        foreach (var root in roots)
            foreach (var relative in new[] { @"Nexon\Library\Mabinogi", @"Nexon\Mabinogi", "Mabinogi",
                @"Program Files (x86)\Nexon\Library\Mabinogi", @"Program Files\Nexon\Library\Mabinogi" })
                foreach (var suffix in new[] { @"appdata\package", "package" })
                {
                    var folder = Path.Combine(root, relative, suffix);
                    if (HasArchives(folder)) return folder;
                }
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in steam)
        {
            if (!Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]") || !Directory.Exists(path)) continue;
            libraries.Add(path);
            var manifest = Path.Combine(path, "steamapps", "libraryfolders.vdf");
            try
            {
                if (!File.Exists(manifest)) continue;
                foreach (var line in File.ReadLines(manifest))
                {
                    var match = Regex.Match(line, "^\\s*\"path\"\\s+\"([a-zA-Z]:[\\\\/][^\"]*)\"", RegexOptions.IgnoreCase);
                    if (match.Success) libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        foreach (var path in libraries)
        {
            var folder = Path.Combine(path, @"steamapps\common\Mabinogi\package");
            if (HasArchives(folder)) return Path.GetFullPath(folder);
        }
        return null;
    }

    private void GameDataSettingsClicked(object sender, RoutedEventArgs e)
    {
        var config = GameDataSettings.Load();
        if (string.IsNullOrWhiteSpace(config.ReleaseRepository) || config.ReleaseRepository.Equals("shaggyze/mabi-pack2", StringComparison.OrdinalIgnoreCase))
            config = config with { ReleaseRepository = new GameDataSettings().ReleaseRepository };
        var panel = new StackPanel { Margin = new Thickness(16) };
        var window = new Window
        {
            Owner = sender as Window ?? this, Title = "Settings — Game data and Airgetlam", Width = 720,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            MaxHeight = SystemParameters.WorkArea.Height,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };

        bool dumpOnly = sender is Window;
        if (dumpOnly) window.Title = "Set up game data";
        ThemeSettings(window);
        if (!dumpOnly)
        {
            var automatic = new CheckBox { Content = "Automatically update Airgetlam and companion apps",
                IsChecked = settings.AutoUpdateApps, Margin = new Thickness(0,0,0,5) };
            automatic.Click += (_,_) =>
            {
                try
                {
                    manager.SetAutoUpdates(automatic.IsChecked == true);
                    if (InstallPreferences.Read("UpdateChoice") != null)
                        InstallPreferences.Write("UpdateChoice", settings.AutoUpdateApps);
                }
                catch (Exception ex)
                {
                    automatic.IsChecked = settings.AutoUpdateApps;
                    MessageBox.Show(window, ex.Message, "Could not save update preference");
                }
            };
            panel.Children.Add(automatic);
            void Preference(string key, string label)
            {
                if (InstallPreferences.Read(key) is not int current) return;
                var box = new CheckBox { Content = label, IsChecked = current == 1 };
                box.Click += (_,_) =>
                {
                    try { InstallPreferences.Write(key, box.IsChecked == true); }
                    catch (Exception ex) { box.IsChecked = box.IsChecked != true; MessageBox.Show(window, ex.Message); }
                };
                panel.Children.Add(box);
            }
            Preference("Reports", "Send anonymous Nuadha error reports to Sentry (next start)");
            Preference("Admin", "Always run as administrator (next start)");
            panel.Children.Add(new TextBlock { Text = "Airgetlam updates can briefly interrupt capture on both guests. Running companions ask before restarting. Closed apps update in place.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) });
        }
        var version = new TextBlock { Margin = new Thickness(0,4,0,4) };
        void RefreshPatcherVersion() => version.Text = $"mabi-patcher installed version: {config.DisplayVersion}";
        RefreshPatcherVersion();
        panel.Children.Add(new TextBlock { Text = "Game data", FontSize = 20, FontWeight = FontWeights.SemiBold });
        System.Action? onBrowse = null;
        TextBox Field(string label, string value, Func<string,string?>? browse = null)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 10, 0, 4) });
            var row = new DockPanel();
            var box = new TextBox { Text = value };
            if (browse is not null)
            {
                var button = new Button { Content = "Browse…", Margin = new Thickness(6, 0, 0, 0) };
                DockPanel.SetDock(button, Dock.Right);
                button.Click += (_, _) => { if (browse(box.Text) is string path) { box.Text = path; onBrowse?.Invoke(); } };
                row.Children.Add(button);
            }
            row.Children.Add(box);
            panel.Children.Add(row);
            return box;
        }

        string? PickFile(string current)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "MabiPatcher|mabi-patcher.exe",
                InitialDirectory = GameDataSettings.BrowseDirectory(current,
                    Path.Combine(GameDataSettings.DirectoryPath, "Utilities", "MabiPatcher"))
            };
            return dialog.ShowDialog(window) == true ? dialog.FileName : null;
        }
        string? PickFolder(string current, string? fallback)
        {
            var dialog = new OpenFolderDialog { InitialDirectory = GameDataSettings.BrowseDirectory(current, fallback) };
            return dialog.ShowDialog(window) == true ? dialog.FolderName : null;
        }

        var patcher = Field("MabiPatcher executable", config.Patcher, PickFile);
        var repo = Field("GitHub release repository (owner/repo)", config.ReleaseRepository);
        string manualRoot = GameDataSettings.NormalizePackage(string.IsNullOrWhiteSpace(config.PackageDirectory)
            ? config.GameRoot : config.PackageDirectory);
        string? detectedRoot = DetectPackageDirectory();
        var useDetected = new CheckBox
        {
            Content = "Use detected install",
            IsChecked = detectedRoot is not null && manualRoot.Length == 0,
            Margin = new Thickness(0, 8, 0, 0)
        };
        if (detectedRoot is not null)
            panel.Children.Add(useDetected);

        var packages = Field("Mabinogi package folder (contains .it files)", manualRoot, current => PickFolder(current, detectedRoot));
        var packageRow = (DockPanel)packages.Parent;
        void ShowInstallPath()
        {
            bool automatic = useDetected.IsChecked == true;
            packageRow.IsEnabled = !automatic;
            packages.Text = automatic ? $"{detectedRoot} (detected)" : manualRoot;
        }
        useDetected.Checked += (_, _) =>
        {
            manualRoot = packages.Text;
            ShowInstallPath();
        };
        useDetected.Unchecked += (_, _) => ShowInstallPath();
        ShowInstallPath();
        var dump = Field("Dump location (defaults to GameDump beside Nuadha)", config.DumpLocation, current => PickFolder(current, config.DumpRoot));
        var rowDump = (DockPanel)dump.Parent;
        rowDump.Children.Remove(dump);
        var holder = new Grid();
        holder.Children.Add(dump);
        var hint = new TextBlock { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9,0,9,0), Foreground = System.Windows.Media.Brushes.SlateGray, TextTrimming = TextTrimming.CharacterEllipsis };
        holder.Children.Add(hint);
        rowDump.Children.Add(holder);
        void ShowDump()
        {
            hint.Text = string.IsNullOrEmpty(config.DumpRoot) ? Path.Combine(AppContext.BaseDirectory, "GameDump") : config.DumpRoot;
            dump.ToolTip = hint.Text;
            hint.Visibility = dump.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        dump.TextChanged += (_, _) => ShowDump();
        ShowDump();
        var output = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(output);
        var progress = new ProgressBar { Height = 10, Margin = new Thickness(0, 10, 0, 4), Visibility = Visibility.Collapsed };
        panel.Children.Add(progress);
        bool running = false;
        window.Closing += (_, args) => args.Cancel |= running;

        async Task<GameDataSettings> UpdateWithProgress(GameDataSettings settings)
        {
            string message = "Starting game dump updater";
            var elapsed = Stopwatch.StartNew();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            void Display() => output.Text = $"{message}   |   Elapsed {elapsed.Elapsed:hh\\:mm\\:ss}";
            timer.Tick += (_, _) => Display();
            progress.Visibility = Visibility.Visible;
            progress.IsIndeterminate = true;
            Display();
            timer.Start();
            try
            {
                return await UpdateDumpAsync(settings, (stage, done, total, archive) =>
                {
                    progress.IsIndeterminate = total <= 0;
                    progress.Maximum = Math.Max(1, total);
                    progress.Value = done;
                    message = total > 0 ? $"{stage}   {done:N0} / {total:N0} ({100.0 * done / total:F1}%)   {archive}" : stage;
                    Display();
                });
            }
            finally
            {
                timer.Stop();
                progress.Visibility = Visibility.Collapsed;
            }
        }

        GameDataSettings Read() => config with
        {
            Patcher = patcher.Text.Trim(),
            InstalledTag = string.Equals(config.Patcher, patcher.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                ? config.InstalledTag : "",
            ReleaseRepository = string.IsNullOrWhiteSpace(repo.Text) ? new GameDataSettings().ReleaseRepository : repo.Text.Trim(),
            GameRoot = "",
            PackageDirectory = useDetected.IsChecked == true ? "" : GameDataSettings.NormalizePackage(packages.Text),
            DumpLocation = dump.Text.Trim(),
            DumpRoot = string.Equals(dump.Text.Trim(), config.DumpLocation, StringComparison.OrdinalIgnoreCase)
                ? config.DumpRoot : ""
        };

        var install = new Button { Margin = new Thickness(6,0,0,0), MinWidth = 84 };
        DockPanel.SetDock(install, Dock.Right);
        ((DockPanel)repo.Parent).Children.Insert(0, install);
        void UpdateLabel() => install.Content = File.Exists(patcher.Text.Trim()) ? "Update" : "Install";
        UpdateLabel();
        patcher.TextChanged += (_, _) => UpdateLabel();
        void Persist()
        {
            if (running) return;
            try
            {
                var next = Read();
                next.Save();
                config = next;
                ShowDump();
                RefreshPatcherVersion();
            }
            catch (Exception error) { output.Text = "Could not save settings. " + error.Message; }
        }
        foreach (var field in new[] { patcher, repo, packages, dump })
            field.LostKeyboardFocus += (_, _) => Persist();
        onBrowse = Persist;
        useDetected.Click += (_, _) => Persist();
        window.Closing += (_, _) => Persist();
        void Action(string label, Func<GameDataSettings, Task<GameDataSettings>> operation, Button? existing = null)
        {
            var button = existing ?? new Button { Content = label, Margin = new Thickness(0, 6, 0, 0) };
            button.Click += async (_, _) =>
            {
                running = true;
                foreach (UIElement control in panel.Children)
                    if (control != progress && control != output) control.IsEnabled = false;
                output.Text = "Working…";
                try
                {
                    config = await operation(Read());
                    config.Save();
                    patcher.Text = config.Patcher;
                    repo.Text = config.ReleaseRepository;
                    if (useDetected.IsChecked != true) packages.Text = manualRoot = config.PackageDirectory;
                    ShowDump();
                    output.Text = existing == null ? "Game dump is up to date." : $"MabiPatcher {config.DisplayVersion} installed.";
                    RefreshPatcherVersion();
                }
                catch (Exception error) { output.Text = error.Message; }
                finally
                {
                    running = false;
                    foreach (UIElement control in panel.Children) control.IsEnabled = true;
                    manualRoot = config.PackageDirectory;
                    ShowInstallPath();
                }
            };
            if (existing == null) panel.Children.Add(button);
        }

        Action("", options => InstallPatcherAsync(options, window), install);
        Action("Check and update game dump", UpdateWithProgress);
        ((Button)panel.Children[panel.Children.Count - 1]).Style = (Style)FindResource("PrimaryButton");
        panel.Children.Add(version);
        if (dumpOnly)
        {
            var done = new Button { Content = "Return to wizard", Margin = new Thickness(0,8,0,0) };
            done.Click += (_, _) => window.Close();
            panel.Children.Add(done);
            window.ShowDialog();
            return;
        }
        AddSetupTools(panel, window);

        var advanced = new StackPanel { Margin = new Thickness(8) };
        advanced.Children.Add(new TextBlock { Text = $"Authenticated HTTPS API on port {settings.Port}. Allow only trusted clients through the firewall.", TextWrapping = TextWrapping.Wrap });
        var firewall = new Button { Content = "Request Nuadha firewall access", Margin = new Thickness(0, 8, 0, 0) };
        firewall.Click += async (_, _) => await FirewallAccess.Request(window, firewall, settings.Port);
        panel.Children.Add(firewall);
        AddAirgetlamSettings(panel, window, advanced);
        advanced.Children.Add(new TextBlock
        {
            Text = "Export a JSON file with Nuadha's address, certificate fingerprint and access token. " +
                   "A trusted script or remote tool can use it to check, start, stop or restart your apps. " +
                   "Keep it private like a password.",
            TextWrapping = TextWrapping.Wrap
        });
        var export = new Button { Content = "Export API credentials...", Margin = new Thickness(0, 8, 0, 0) };
        export.Click += (_, _) => ExportApiCredentials(window);
        advanced.Children.Add(export);
        panel.Children.Add(new Expander { Header = "Advanced", Content = advanced, Margin = new Thickness(0, 10, 0, 0) });
        var footer = new TextBlock { Margin = new Thickness(0, 16, 0, 4), FontSize = 12 };
        footer.Inlines.Add("By ROOT50199    ");
        const string repositoryUrl = "https://github.com/Root50199/Nuadha";
        var repoLink = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("GitHub repository"))
        {
            Foreground = System.Windows.Media.Brushes.LightSkyBlue,
            ToolTip = repositoryUrl
        };
        repoLink.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(repositoryUrl) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(window, "Open this address in your browser:\n" + repositoryUrl, "Nuadha");
            }
        };
        footer.Inlines.Add(repoLink);
        panel.Children.Add(footer);
        window.ShowDialog();
    }

    private static async Task<GameDataSettings> InstallPatcherAsync(GameDataSettings settings, Window owner)
    {
        string repo = settings.ReleaseRepository;
        if (!Regex.IsMatch(repo, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z") ||
            repo.Split('/').Any(part => part is "." or ".."))
            throw new InvalidOperationException("Enter the GitHub repository as owner/repo.");
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Nuadha");
        using var release = JsonDocument.Parse(await http.GetStringAsync(
            $"https://api.github.com/repos/{repo}/releases/latest"));
        var asset = release.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(
            item => item.GetProperty("name").GetString() == "mabi-patcher.exe");
        bool zipped = asset.ValueKind == JsonValueKind.Undefined;
        if (zipped)
            asset = release.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(item =>
                Regex.IsMatch(item.GetProperty("name").GetString() ?? "", @"^mabi-patcher-[\w.-]+-windows-x64\.zip$", RegexOptions.IgnoreCase));
        if (asset.ValueKind == JsonValueKind.Undefined)
            throw new InvalidOperationException("The release has no portable mabi-patcher.exe asset.");
        var url = new Uri(asset.GetProperty("browser_download_url").GetString()!);
        if (url.Scheme != "https" || url.Host != "github.com" ||
            !url.AbsolutePath.StartsWith($"/{repo}/releases/download/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The executable download is outside the selected GitHub repository.");

        string directory = Path.Combine(GameDataSettings.DirectoryPath, "Utilities", "MabiPatcher");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "mabi-patcher.exe");
        string temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        string extracted = temporary + ".exe";
        static Version? Numeric(string value) => Version.TryParse(Regex.Match(value, @"\d+\.\d+\.\d+").Value, out var v) ? v : null;
        string tag = release.RootElement.GetProperty("tag_name").GetString()!;
        try
        {
            if (File.Exists(settings.Patcher) && Numeric(tag) < Numeric(settings.DisplayVersion) &&
                MessageBox.Show(owner, $"The repository offers {tag}. Your current version is {settings.DisplayVersion}. Switch to the older release?",
                    "MabiPatcher", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                throw new OperationCanceledException("Current MabiPatcher kept.");
            await using (var stream = await http.GetStreamAsync(url))
            await using (var file = File.Create(temporary))
                await stream.CopyToAsync(file);
            if (asset.TryGetProperty("digest", out var digest) &&
                digest.GetString() is string expected && expected.StartsWith("sha256:", StringComparison.Ordinal))
            {
                await using var file = File.OpenRead(temporary);
                var actual = Convert.ToHexString(await SHA256.HashDataAsync(file));
                if (!actual.Equals(expected[7..], StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The downloaded executable did not match its release hash.");
            }
            if (zipped)
            {
                using var archive = System.IO.Compression.ZipFile.OpenRead(temporary);
                var entry = archive.GetEntry("mabi-patcher.exe") ?? throw new InvalidDataException("Missing patcher executable.");
                if (entry.Length is 0 or > 268435456) throw new InvalidDataException("Unexpected patcher size.");
                System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, extracted);
            }
            File.Move(zipped ? extracted : temporary, target, overwrite: true);
        }
        finally { File.Delete(temporary); File.Delete(extracted); }
        return settings with { Patcher = target, InstalledTag = tag };
    }

    private static async Task<GameDataSettings> UpdateDumpAsync(GameDataSettings settings, Action<string, int, int, string> report)
    {
        if (!File.Exists(settings.Patcher))
            throw new InvalidOperationException("Select MabiPatcher first.");
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "RemoteSigned", "-File",
            Path.Combine(AppContext.BaseDirectory, "Update-GameDump.ps1"),
            "-ReportProgress", "-Patcher", settings.Patcher })
            start.ArgumentList.Add(arg);
        var packageFolder = string.IsNullOrWhiteSpace(settings.PackageDirectory)
            ? DetectPackageDirectory() ?? throw new IOException("Select the Mabinogi package folder containing .it files.")
            : settings.PackageDirectory;
        start.ArgumentList.Add("-PackageDirectory");
        start.ArgumentList.Add(packageFolder);
        if (settings.DumpLocation.Length > 0)
        {
            start.ArgumentList.Add("-DumpLocation");
            start.ArgumentList.Add(settings.DumpLocation);
        }

        using var process = Process.Start(start) ?? throw new IOException("Could not start the game dump updater.");
        string root = "";
        var errors = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            string[] parts = line.Split('|');
            if (parts is ["NUADHA", var stage, var completed, var count, var archive] &&
                int.TryParse(completed, out int done) && int.TryParse(count, out int total))
                report(stage, done, total, archive);
            else if (!string.IsNullOrWhiteSpace(line)) root = line.Trim();
        }
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException((await errors).Trim());
        if (!Path.IsPathFullyQualified(root)) throw new IOException("The updater returned no dump path.");
        if (!Directory.Exists(Path.Combine(root, "data")))
            throw new IOException("The game dump updater did not return a valid dump location.");
        return settings with { DumpRoot = root };
    }
}

