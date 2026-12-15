using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Nuadha;

public partial class MainWindow : Window
{
    private readonly AppManager manager;
    private readonly Settings settings;
    private readonly ControlApi api;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, CachedIcon> icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly TrayController tray;
    private bool busy;

    private sealed record CachedIcon(DateTime Modified, long Length, ImageSource? Image, string? Error);
    private sealed record Row(string Id, string Name, string State, string Executable, string? Error,
        ImageSource? Icon, string? IconError, bool Busy)
    {
        public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
        public string StatusLabel => State switch { "running" => "Running", "stopped" => "Stopped", _ => "Status unavailable" };
        public bool HasIcon => Icon is not null;
        public string OpenLabel => State != "running" ? "Launch" : Id == WslAirgetlam.Id ? "Viewer" : "Bring to front";
        public bool CanOpen => !Busy && State is "stopped" or "running";
        public bool CanStop => !Busy && State == "running";
        public bool CanRemove => !Busy;
    }

    internal MainWindow(AppManager manager, Settings settings, ControlApi api)
    {
        this.manager = manager;
        this.settings = settings;
        this.api = api;
        InitializeComponent();
        RefreshPatcherVersion();
        tray = new TrayController(this);
        ApiStatus.Text = $"Authenticated HTTPS API: port {settings.Port}. Allow only trusted clients through the firewall.";
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            Task.Run(async () => await api.DisposeAsync()).GetAwaiter().GetResult();
        };
    }

    private int refreshVersion;
    private async void Refresh()
    {
        SourceButton.IsEnabled = !busy;
        SourceButton.Content = settings.CompanionSource switch
        {
            "wsl" => "Source · WSL 2  ▾",
            "production" => "Source · Production VM  ▾",
            _ => "Source · App defaults  ▾"
        };
        int version = ++refreshVersion;
        var entries = manager.Entries().ToDictionary(a => a.Id);
        var statuses = settings.Airgetlam is null ? manager.Statuses() : await Task.Run(manager.Statuses);
        if (version != refreshVersion) return;
        var rows = statuses.Select(s =>
        {
            string path = entries.TryGetValue(s.Id, out var entry) ? entry.Executable : "";
            if (s.Id == WslAirgetlam.Id)
                return new Row(s.Id, s.Name, s.State, path, s.Error, null, null, busy);
            var icon = GetIcon(path);
            return new Row(s.Id, s.Name, s.State, path, s.Error, icon.Image, icon.Error, busy);
        }).ToArray();
        if (Apps.ItemsSource is not Row[] previous || !previous.SequenceEqual(rows))
            Apps.ItemsSource = rows;
    }

    private CachedIcon GetIcon(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("Executable not found.", path);
            if (icons.TryGetValue(path, out var cached) &&
                cached.Modified == file.LastWriteTimeUtc && cached.Length == file.Length) return cached;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) throw new InvalidOperationException("The executable has no associated icon.");
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return icons[path] = new CachedIcon(file.LastWriteTimeUtc, file.Length, image, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or Win32Exception or System.Security.SecurityException)
        {
            icons.Remove(path);
            return new CachedIcon(default, 0, null, "Icon unavailable: " + ex.Message);
        }
    }

    internal void RestoreFromTray() => tray.Restore();

    private void AddClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Applications (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        var name = new TextBox { Text = Path.GetFileNameWithoutExtension(dialog.FileName), Margin = new Thickness(0, 4, 0, 12) };
        var arguments = new TextBox { Margin = new Thickness(0, 4, 0, 12) };
        var save = new Button { Content = "Add", IsDefault = true, Padding = new Thickness(14, 5, 14, 5), HorizontalAlignment = HorizontalAlignment.Right };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "Name" }); panel.Children.Add(name);
        panel.Children.Add(new TextBlock { Text = "Arguments (optional)" }); panel.Children.Add(arguments);
        panel.Children.Add(save);
        var editor = new Window { Owner = this, Title = "Add application", Width = 430, Height = 220,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel, ResizeMode = ResizeMode.NoResize };
        save.Click += (_, _) =>
        {
            try { manager.Add(name.Text, dialog.FileName, arguments.Text); editor.DialogResult = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { MessageBox.Show(editor, ex.Message, "Cannot add application", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        if (editor.ShowDialog() == true) { Status.Text = "Application added."; Refresh(); }
    }

    private void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (busy || (sender as Button)?.DataContext is not Row row) return;
        try { manager.Remove(row.Id); Status.Text = "Application removed from Nuadha; it was not closed."; Refresh(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { Status.Text = ex.Message; }
    }

    private async Task Control(object sender, string action)
    {
        if (busy || (sender as Button)?.DataContext is not Row row) return;
        busy = true;
        Refresh();
        try
        {
            var result = await manager.ControlAsync(row.Id, action);
            Status.Text = $"{result.Name}: {result.State}" + (result.Error is null ? "" : " - " + result.Error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { Status.Text = ex.Message; }
        finally { busy = false; Refresh(); }
    }

    private async void OpenClicked(object sender, RoutedEventArgs e)
    {
        if (busy || (sender as Button)?.DataContext is not Row row) return;
        if (row.State != "running")
        {
            await Control(sender, "start");
            return;
        }
        busy = true;
        Refresh();
        try
        {
            if (row.Id == WslAirgetlam.Id)
            {
                await manager.BringToFrontAsync(row.Id);
                Status.Text = "Opened the local Airgetlam viewer.";
                return;
            }
            Status.Text = await manager.BringToFrontAsync(row.Id) ? $"{row.Name}: window is in front." :
                $"{row.Name}: window restored. Windows declined keyboard focus.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { Status.Text = ex.Message; }
        finally { busy = false; Refresh(); }
    }
    private async void StopClicked(object sender, RoutedEventArgs e) => await Control(sender, "stop");
    private async void RestartClicked(object sender, RoutedEventArgs e) => await Control(sender, "restart");

    private void ApiDetailsClicked(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "Use HTTPS and verify this SHA-256 certificate fingerprint:", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBox { Text = api.Fingerprint, IsReadOnly = true, Margin = new Thickness(0, 6, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Bearer token (treat as a password):" });
        panel.Children.Add(new TextBox { Text = settings.Token, IsReadOnly = true, Margin = new Thickness(0, 6, 0, 12) });
        panel.Children.Add(new TextBlock { Text = $"Endpoint: https://<this-computer-ip>:{settings.Port}/v1/apps", TextWrapping = TextWrapping.Wrap });
        var export = new Button { Content = "Export restricted credentials...", Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(export);
        var details = new Window { Owner = this, Title = "Nuadha API connection", Width = 650, Height = 310,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
        export.Click += (_, _) =>
        {
            var dialog = new SaveFileDialog { FileName = "nuadha-control.json", Filter = "JSON files (*.json)|*.json",
                InitialDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..")), OverwritePrompt = false };
            if (dialog.ShowDialog(details) != true) return;
            try
            {
                CredentialExport.Write(dialog.FileName, settings, api.Fingerprint);
                MessageBox.Show(details, "Credentials exported with access limited to your Windows account and SYSTEM. " +
                    "Only export to a trusted location; a remote computer must connect using the same account.",
                    "Nuadha", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
                System.Security.SecurityException or System.Net.Sockets.SocketException)
            { MessageBox.Show(details, ex.Message, "Credential export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        details.ShowDialog();
    }
}
