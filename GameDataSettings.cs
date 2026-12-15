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
    string ReleaseRepository = "shaggyze/mabi-pack2",
    string GameRoot = "", string DumpLocation = "", string DumpRoot = "")
{
    internal static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha");
    private static string SettingsPath => Path.Combine(DirectoryPath, "game-data.json");

    internal static GameDataSettings Load() => File.Exists(SettingsPath)
        ? JsonSerializer.Deserialize<GameDataSettings>(File.ReadAllText(SettingsPath)) ?? new()
        : new();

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
    private void RefreshPatcherVersion() =>
        PatcherVersion.Text = $"mabi-patcher installed version: {GameDataSettings.Load().DisplayVersion}";

    private static string? DetectMabinogiRoot()
    {
        string systemRoot = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\";
        string programFiles = Environment.GetEnvironmentVariable("ProgramFiles(x86)")
            ?? Environment.GetEnvironmentVariable("ProgramFiles")
            ?? Path.Combine(systemRoot, "Program Files (x86)");
        string[] candidates =
        [
            Path.Combine(systemRoot, "Nexon", "Library", "mabinogi", "appdata"),
            Path.Combine(programFiles, "Steam", "steamapps", "common", "Mabinogi", "appdata")
        ];
        return candidates.FirstOrDefault(root => Directory.Exists(Path.Combine(root, "package")));
    }

    private void GameDataSettingsClicked(object sender, RoutedEventArgs e)
    {
        var config = GameDataSettings.Load();
        var panel = new StackPanel { Margin = new Thickness(16) };
        var window = new Window
        {
            Owner = this, Title = "Settings — MabiPatcher and game data", Width = 640,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel
        };

        TextBox Field(string label, string value, Func<string?>? browse = null)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 2) });
            var row = new DockPanel();
            var box = new TextBox { Text = value };
            if (browse is not null)
            {
                var button = new Button { Content = "Browse…", Margin = new Thickness(6, 0, 0, 0) };
                DockPanel.SetDock(button, Dock.Right);
                button.Click += (_, _) => { if (browse() is string path) box.Text = path; };
                row.Children.Add(button);
            }
            row.Children.Add(box);
            panel.Children.Add(row);
            return box;
        }

        string? PickFile(string filter)
        {
            var dialog = new OpenFileDialog { Filter = filter };
            return dialog.ShowDialog(window) == true ? dialog.FileName : null;
        }
        string? PickFolder()
        {
            var dialog = new OpenFolderDialog();
            return dialog.ShowDialog(window) == true ? dialog.FolderName : null;
        }

        var patcher = Field("MabiPatcher executable", config.Patcher, () => PickFile("MabiPatcher|mabi-patcher.exe"));
        var repo = Field("GitHub release repository (owner/repo)", config.ReleaseRepository);
        string? detectedRoot = DetectMabinogiRoot();
        var useDetected = new CheckBox
        {
            Content = "Use detected install",
            IsChecked = detectedRoot is not null && string.IsNullOrWhiteSpace(config.GameRoot),
            Margin = new Thickness(0, 8, 0, 0)
        };
        if (detectedRoot is not null)
            panel.Children.Add(useDetected);

        string manualRoot = config.GameRoot;
        var packages = Field("Mabinogi appdata folder", manualRoot, PickFolder);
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
        var dump = Field("Dump location (defaults to GameDump beside Nuadha)", config.DumpLocation, PickFolder);
        var output = new TextBlock { Text = config.DumpRoot, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(output);

        GameDataSettings Read() => config with
        {
            Patcher = patcher.Text.Trim(),
            InstalledTag = string.Equals(config.Patcher, patcher.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                ? config.InstalledTag : "",
            ReleaseRepository = repo.Text.Trim(),
            GameRoot = useDetected.IsChecked == true ? "" : packages.Text.Trim(), DumpLocation = dump.Text.Trim()
        };

        void Action(string label, Func<GameDataSettings, Task<GameDataSettings>> operation)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 6, 0, 0) };
            button.Click += async (_, _) =>
            {
                panel.IsEnabled = false;
                output.Text = "Working…";
                try
                {
                    config = await operation(Read());
                    config.Save();
                    patcher.Text = config.Patcher;
                    output.Text = string.IsNullOrEmpty(config.DumpRoot) ? "Settings saved." : config.DumpRoot;
                    RefreshPatcherVersion();
                }
                catch (Exception error) { output.Text = error.Message; }
                finally { panel.IsEnabled = true; }
            };
            panel.Children.Add(button);
        }

        Action("Save", Task.FromResult);
        Action("Install or update MabiPatcher", InstallPatcherAsync);
        Action("Check and update game dump", UpdateDumpAsync);
        var hyperV = new Button { Content = "Hyper-V setup…", Margin = new Thickness(0, 6, 0, 0) };
        hyperV.Click += HyperVSetupClicked;
        panel.Children.Add(hyperV);
        window.ShowDialog();
    }

    private static async Task<GameDataSettings> InstallPatcherAsync(GameDataSettings settings)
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
        string tag = release.RootElement.GetProperty("tag_name").GetString()!;
        try
        {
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
            File.Move(temporary, target, overwrite: true);
        }
        finally { File.Delete(temporary); }
        return settings with { Patcher = target, InstalledTag = tag };
    }

    private static async Task<GameDataSettings> UpdateDumpAsync(GameDataSettings settings)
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
            "-Patcher", settings.Patcher })
            start.ArgumentList.Add(arg);
        if (settings.GameRoot.Length > 0)
        {
            start.ArgumentList.Add("-GameRoot");
            start.ArgumentList.Add(settings.GameRoot);
        }
        if (settings.DumpLocation.Length > 0)
        {
            start.ArgumentList.Add("-DumpLocation");
            start.ArgumentList.Add(settings.DumpLocation);
        }

        using var process = Process.Start(start) ?? throw new IOException("Could not start the game dump updater.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException((await errors).Trim());
        string root = (await output).Trim();
        if (!Directory.Exists(Path.Combine(root, "data")))
            throw new IOException("The game dump updater did not return a valid dump location.");
        return settings with { DumpRoot = root };
    }
}

