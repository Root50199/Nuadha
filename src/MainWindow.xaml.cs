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
    private sealed record Placement(double Left, double Top, double Width, double Height, bool Maximized);
    private static readonly string PlacementFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuadha", "window.json");

    private void SavePlacement()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (r.IsEmpty || !double.IsFinite(r.Left + r.Top + r.Width + r.Height)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PlacementFile)!);
            File.WriteAllText(PlacementFile + ".tmp", System.Text.Json.JsonSerializer.Serialize(
                new Placement(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized)));
            File.Move(PlacementFile + ".tmp", PlacementFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(ex.Message);
        }
    }

    private void RestorePlacement()
    {
        if (!File.Exists(PlacementFile)) return;
        try
        {
            var p = System.Text.Json.JsonSerializer.Deserialize<Placement>(File.ReadAllText(PlacementFile));
            if (p == null || p.Width <= 0 || p.Height <= 0 ||
                Math.Abs(p.Left) > 100000 || Math.Abs(p.Top) > 100000 || p.Width > 100000 || p.Height > 100000) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            double x = dpi.DpiScaleX, y = dpi.DpiScaleY;
            var area = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(
                (int)(p.Left*x), (int)(p.Top*y), (int)(p.Width*x), (int)(p.Height*y))).WorkingArea;
            Width = Math.Clamp(p.Width, MinWidth, Math.Max(MinWidth, area.Width/x));
            Height = Math.Clamp(p.Height, MinHeight, Math.Max(MinHeight, area.Height/y));
            Left = Math.Clamp(p.Left, area.Left/x, Math.Max(area.Left/x, area.Right/x - Width));
            Top = Math.Clamp(p.Top, area.Top/y, Math.Max(area.Top/y, area.Bottom/y - Height));
            if (p.Maximized) WindowState = WindowState.Maximized;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            System.Diagnostics.Trace.TraceWarning(ex.Message);
        }
    }
    private readonly Settings settings;
    private readonly ControlApi api;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, CachedIcon> icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly TrayController tray;
    private bool busy;
    private Window? armWindow;

    private double ArmOpacity => checkedAddress != null && checkedAddress == manager.Selection.Address ? 1 : 0.18;

    private void SetConnection(string? address)
    {
        checkedAddress = address;
        InsideArm.Opacity = ArmOpacity;
        if (armWindow is { IsLoaded: true }) armWindow.Opacity = ArmOpacity;
    }

    private void PositionPortrait()
    {
        if (!IsLoaded || !IsVisible || WindowState == WindowState.Minimized)
        {
            armWindow?.Hide();
            return;
        }

        // Leave room for two columns of cards even on a narrow display.
        var scale = Math.Min(Surface.ActualHeight / 512, Math.Max(0, Surface.ActualWidth - 656) / 184);
        if (scale <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(Surface);
        double left = Math.Round(-91 * scale * dpi.DpiScaleX) / dpi.DpiScaleX;
        InsideArm.Width = Portrait.Width = Math.Round(435 * scale * dpi.DpiScaleX) / dpi.DpiScaleX;
        InsideArm.Height = Portrait.Height = Math.Round(512 * scale * dpi.DpiScaleY) / dpi.DpiScaleY;
        InsideArm.Margin = Portrait.Margin = new Thickness(left, 0, 0, 0);
        ControlsPanel.Margin = new Thickness(Math.Max(24, 76 * scale), 24, 24, 24);

        if (armWindow == null)
        {
            // Only the silver armor extends beyond the native window border.
            var armor = new System.Windows.Controls.Image
            {
                Source = Portrait.Source, Width = 435, Height = 512,
                Clip = Geometry.Parse("M42,376 L54,356 68,345 73,351 88,343 101,338 111,343 118,340 144,344 157,357 151,366 158,393 146,397 157,415 149,442 154,459 135,477 125,512 79,512 69,428 56,417 53,395 Z " +
                    "M83,323 L83,301 79,296 81,263 Q68,228 88,190 L96,184 Q124,98 159,57 Q168,58 168,94 L181,81 188,126 201,109 205,116 203,150 215,138 215,153 205,179 224,184 Q257,226 223,291 L210,281 179,276 169,290 163,311 154,313 157,330 147,340 103,339 82,333 Z")
            };
            InsideArm.Child = new System.Windows.Controls.Image
            {
                Source = armor.Source, Width = armor.Width, Height = armor.Height, Clip = armor.Clip
            };
            InsideArm.Opacity = ArmOpacity;
            // Cover the native frame and blend into the same artwork before the cards.
            armor.OpacityMask = new LinearGradientBrush(Colors.White, Colors.Transparent,
                new Point(99, 0), new Point(115, 0))
            {
                MappingMode = BrushMappingMode.Absolute,
                SpreadMethod = GradientSpreadMethod.Pad
            };
            armWindow = new Window
            {
                Owner = this, WindowStyle = WindowStyle.None, AllowsTransparency = true, Opacity = ArmOpacity,
                Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
                ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false,
                Content = new Viewbox { Child = armor, Stretch = Stretch.Fill }
            };
            armWindow.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(armWindow).Handle;
                // WS_EX_TRANSPARENT and WS_EX_NOACTIVATE keep desktop clicks working.
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000020);
            };
        }
        var origin = Surface.PointToScreen(new System.Windows.Point(left, Surface.ActualHeight - Portrait.Height));
        armWindow.Width = Portrait.Width;
        armWindow.Height = Portrait.Height;
        if (!armWindow.IsVisible)
        {
            armWindow.Left = origin.X / dpi.DpiScaleX;
            armWindow.Top = origin.Y / dpi.DpiScaleY;
            armWindow.Show();
        }
        SetWindowPos(new WindowInteropHelper(armWindow).Handle, 0, (int)Math.Round(origin.X),
            (int)Math.Round(origin.Y), (int)Math.Round(Portrait.Width * dpi.DpiScaleX),
            (int)Math.Round(Portrait.Height * dpi.DpiScaleY), 0x14);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hwnd, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hwnd, int index, int value);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, int flags);


    private sealed record CachedIcon(DateTime Modified, long Length, ImageSource? Image, string? Error);
    private sealed record Row(string Id, string Name, string State, string Executable, string? Error,
        ImageSource? Icon, string? IconError, bool Busy, bool IsAdd = false, bool IsInstall = false, string? Description = null, string? CatalogIcon = null)
    {
        public string VersionLabel { get; } = ReadVersion(Executable);
        private static readonly Dictionary<string, (DateTime Stamp, string Label)> Versions = new(StringComparer.OrdinalIgnoreCase);
        private static string ReadVersion(string exe)
        {
            if (string.IsNullOrWhiteSpace(exe)) return "";
            try
            {
                var folder = Path.GetDirectoryName(exe) ?? "";
                var file = Path.GetFileName(exe) switch
                {
                    "MabiCharacterSimulator.exe" => Path.Combine(folder, "resources", "app", "package.json"),
                    "MabiPartyBuilderCompanion.exe" => Path.Combine(folder, "_internal", "assets", "version.txt"),
                    _ => exe
                };
                var info = new FileInfo(file);
                if (!info.Exists) return "";
                lock (Versions)
                {
                    if (Versions.TryGetValue(file, out var entry) && entry.Stamp == info.LastWriteTimeUtc) return entry.Label;
                    string? raw;
                    if (file == exe) raw = System.Diagnostics.FileVersionInfo.GetVersionInfo(file).FileVersion;
                    else if (info.Length > 65536) return "";
                    else if (file.EndsWith(".json"))
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                        raw = doc.RootElement.GetProperty("version").GetString();
                    }
                    else raw = File.ReadAllText(file).Trim();
                    var label = Version.TryParse(raw, out var version)
                        ? "ver. " + (version.Revision == 0 ? version.ToString(3) : version.ToString()) : "";
                    Versions[file] = (info.LastWriteTimeUtc, label);
                    return label;
                }
            }
            catch (Exception) { return ""; }
        }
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
        NuadhaVersion.Text = $"ver. {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        ApplyChrome(this, CaptionButtons);
        SourceInitialized += (_, _) => RestorePlacement();
        Closing += (_, _) => SavePlacement();
        Loaded += (_, _) => PositionPortrait();
        Surface.SizeChanged += (_, _) => PositionPortrait();
        LocationChanged += (_, _) => PositionPortrait();
        IsVisibleChanged += (_, _) => {
            PositionPortrait();
            if (IsVisible && IsLoaded) { Refresh(); RefreshCapture(); }
        };
        StateChanged += (_, _) => PositionPortrait();
        tray = new TrayController(this);

        timer.Tick += (_, _) =>
        {
            if (!busy && Status.Text.Length > 0 && Environment.TickCount64 >= footerExpires)
                Status.Text = "";
            if (IsVisible && !scanningApps) Refresh();
            RefreshCapture();
        };
        RefreshCapture();
        timer.Start();
        Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            captureHttp.Dispose();
            captureStartHttp.Dispose();
            Task.Run(async () => await api.DisposeAsync()).GetAwaiter().GetResult();
        };
    }

    private readonly System.Net.Http.HttpClient captureHttp = new(new System.Net.Http.HttpClientHandler {
        AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 262144 };
    private readonly System.Net.Http.HttpClient captureStartHttp = new(new System.Net.Http.HttpClientHandler {
        AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 262144 };
    private bool checkingCapture, controllingCapture, scanningApps;
    private string? checkedAddress;
    private string? adapterAddress;
    private DateTime nextAdapterRefresh;
    private readonly Dictionary<string,string> adapterLabels = new(StringComparer.Ordinal);

    private async Task RefreshAdapterLabels(string address)
    {
        if (adapterAddress == address && DateTime.UtcNow < nextAdapterRefresh) return;
        if (adapterAddress != address) adapterLabels.Clear();
        adapterAddress = address;
        nextAdapterRefresh = DateTime.UtcNow.AddSeconds(30);
        try
        {
            using var response = System.Text.Json.JsonDocument.Parse(await captureHttp.GetStringAsync(address + "/api/v2/interfaces"));
            var devices = response.RootElement.EnumerateArray().Select(d => (
                Id: d.GetProperty("name").GetString() ?? "",
                Label: d.GetProperty("description").GetString() ?? "")).ToArray();
            deviceIds = devices.Select(d => d.Id).ToArray();
            adapterLabels.Clear();
            foreach (var (id,label) in devices)
                if (label.Length > 0 && devices.Count(d => d.Label == label) == 1)
                    adapterLabels[id] = label;
        }
        catch (Exception) { /* Adapter names are optional. Keep capture controls available. */ }
    }

    private async void RefreshCapture()
    {
        if (checkingCapture || controllingCapture) return;
        checkingCapture = true;
        var source = manager.Selection;
        try
        {
            var address = source.Address;
            PacketReaderSetup.ToolTip = ReaderState() + "\nReconnect Packet Monitor. Shift-click for adapter setup.";
            PacketReaderSetup.Visibility = settings.Airgetlam != null || address?.TrimEnd('/') == WslAirgetlam.Viewer.TrimEnd('/') ? Visibility.Visible : Visibility.Collapsed;
            if (address != checkedAddress) { SetConnection(null); ConnectionEditor.IsEnabled = false; }
            if (address is null)
            {
                CaptureState.Text = "Airgetlam | App defaults";
                CaptureConnection.Text = "Select an Airgetlam source to control capture.";
                CaptureStart.IsEnabled = CaptureStop.IsEnabled = CaptureRestart.IsEnabled = false;
                return;
            }
            using var state = System.Text.Json.JsonDocument.Parse(await captureHttp.GetStringAsync(address + "/api/v2/connection"));
            if (manager.Selection != source || controllingCapture) return;
            var root = state.RootElement;
            var running = root.GetProperty("running").GetBoolean();
            if (source.Source == "wsl")
                await CheckReader(false, running, root.GetProperty("failed").GetBoolean(),
                    root.GetProperty(running ? "settings" : "next").GetProperty("device").GetString() == "pktmon0");
            if (!IsVisible || manager.Selection != source || controllingCapture) return;
            var details = CaptureDetails.Read(captureHttp, address);
            await Task.WhenAll(details, RefreshAdapterLabels(address));
            if (!IsVisible || manager.Selection != source || controllingCapture) return;
            var info = await details;
            var label = running ? "Capturing" : root.GetProperty("failed").GetBoolean() ? "Capture failed" : "Stopped";
            var revision = root.GetProperty("revision").GetString() ?? "";
            var options = root.GetProperty("settings");
            string Field(string key, string fallback) => options.GetProperty(key).GetString() is { Length: > 0 } s ? s : fallback;
            CaptureState.Text = $"Airgetlam ({source.Source})   {label}    {info.Clients}   {ViewerUpdates.VersionLabel(revision)}   Build {revision[..Math.Min(10,revision.Length)]}";
            var adapters = new List<string> { Field("device","No adapter"), Field("monitor_device","") };
            if (options.TryGetProperty("extra_devices", out var extra))
                adapters.AddRange(extra.EnumerateArray().Select(item => item.GetString() ?? ""));
            var names = string.Join(" + ", adapters.Where(id => id.Length > 0).Select((id,i) => adapterLabels.GetValueOrDefault(id, id) + " (" + ModeName(AdapterMode(options,i)) + ")"));
            var next = root.TryGetProperty("next", out var queued) ? queued : options;
            var versionKey = address + "|" + next.GetRawText() + "|" + string.Join("|",deviceIds);
            if (editorVersion != versionKey)
            {
                draftSource = next.Clone();
                EditConnection();
                editorVersion = versionKey;
            }
            if (speechAddress != address)
            {
                speechAddress = address;
                ResetName();
                CharacterSearch.Clear();
            }
            ConnectionEditor.IsEnabled = root.TryGetProperty("editable", out var edit) && edit.GetBoolean();
            var mode = Field("mode","direct");
            var detected = running && adapters.Count(x=>x.Length>0)==1 && mode == "auto" ? " / " + (root.TryGetProperty("detected", out var d) && d.GetString() is { Length: >0 } value ? ModeName(value) : "Waiting for traffic") : "";
            CaptureConnection.Text = $"{names}{detected}   {Field("client_ip","All clients")}   {Field("ports","Default ports")}";
            CaptureConnection.ToolTip = address;
            if (next.GetRawText() != options.GetRawText())
            {
                var id = next.GetProperty("device").GetString() ?? "";
                CaptureConnection.Text += $"   Next capture: {ModeName(next.GetProperty("mode").GetString() ?? "")} on {adapterLabels.GetValueOrDefault(id,id)}";
            }
            if (source.Source == "wsl" && readerProblem != null) CaptureConnection.Text = readerProblem;
            SetConnection(address);
            CaptureStart.IsEnabled = !running && !string.IsNullOrEmpty(next.GetProperty("device").GetString());
            CaptureStop.IsEnabled = running;
            CaptureRestart.IsEnabled = info.Restart;

        }
        catch (Exception ex)
        {
            if (manager.Selection != source || controllingCapture) return;
            ConnectionEditor.IsEnabled = false;
            bool stopped = settings.CompanionSource == "wsl" && settings.Airgetlam != null &&
                ex.GetBaseException() is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused };
            CaptureState.Text = stopped ? "Airgetlam | WSL viewer offline. Select Start to launch it." : "Airgetlam | Status unavailable. Retrying...";
            CaptureConnection.Text = source.Address + "   " + ex.GetBaseException().Message;
            CaptureStop.IsEnabled = CaptureRestart.IsEnabled = false;
            CaptureStart.IsEnabled = stopped;
            SetConnection(null);
            if (stopped) await CheckReader(true, false, false, false);
        }
        finally { checkingCapture = false; }
    }

    private string[] deviceIds = [];
    private System.Text.Json.JsonElement draftSource;
    private static readonly string[] Modes = ["direct","mudfish","exitlag","auto"];
    private static string ModeName(string mode) => mode switch
    {
        "direct" => "Direct (no VPN)", "mudfish" => "Mudfish", "exitlag" => "ExitLag", "auto" => "Auto", _ => mode
    };

    private static string AdapterMode(System.Text.Json.JsonElement settings, int index)
    {
        if (index == 0) return settings.GetProperty("mode").GetString() ?? "auto";
        return settings.TryGetProperty("secondary_modes", out var modes) && modes.GetArrayLength() >= index &&
            modes[index-1].GetString() is { Length: >0 } mode ? mode : "direct";
    }

    private string? editorVersion;
    private void EditConnection()
    {
        DeviceRows.Children.Clear();
        string Read(string key) => draftSource.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";
        AddDevice(Read("device"));
        if (Read("monitor_device") is { Length: >0 } second) AddDevice(second);
        if (draftSource.TryGetProperty("extra_devices", out var extra) && extra.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var item in extra.EnumerateArray()) AddDevice(item.GetString() ?? "");
        ClientBox.Text = Read("client_ip");
        PortsBox.Text = Read("ports");
    }

    private void AppendDevice(object sender, RoutedEventArgs e) => AddDevice("");
    private void AddDevice(string id)
    {
        var box = new ComboBox { Margin = new Thickness(0,2,0,3), SelectedValuePath = "Key", DisplayMemberPath = "Value",
            ItemsSource = deviceIds.Append(id).Where(x => x.Length > 0).Distinct().ToDictionary(x => x,x => adapterLabels.GetValueOrDefault(x,x)), SelectedValue = id };
        var row = new DockPanel();
        row.Children.Add(new TextBlock { Text = DeviceRows.Children.Count == 0 ? "Capture adapter" : $"Capture adapter {DeviceRows.Children.Count+1}", Width = 114, VerticalAlignment = VerticalAlignment.Center });
        if (DeviceRows.Children.Count > 0)
        {
            var remove = new Button { Content = "Remove", Style = (Style)FindResource("CardButton") };
            remove.Click += (_,_) =>
            {
                DeviceRows.Children.Remove(row);
                for (int i=1; i<DeviceRows.Children.Count; i++)
                    ((TextBlock)((DockPanel)DeviceRows.Children[i]).Children[0]).Text = $"Capture adapter {i+1}";
            };
            DockPanel.SetDock(remove,Dock.Right);
            row.Children.Add(remove);
        }
        var index = DeviceRows.Children.Count;
        var modeBox = new ComboBox { Width = 136, Margin = new Thickness(6,2,4,3), ToolTip = "Connection type",
            ItemsSource = Modes.Select(ModeName), SelectedIndex = Array.IndexOf(Modes, id == "" ? "auto" : AdapterMode(draftSource,index)) };
        DockPanel.SetDock(modeBox,Dock.Right);
        row.Children.Add(modeBox);
        row.Children.Add(box);
        DeviceRows.Children.Add(row);
    }

    private async void ApplyConnection(object sender, RoutedEventArgs e)
    {
        if (checkedAddress is not string address || address != manager.Selection.Address || !ConnectionEditor.IsEnabled) return;
        var ids = DeviceRows.Children.Cast<DockPanel>().Select(row => ((ComboBox)row.Children[row.Children.Count-1]).SelectedValue as string).ToArray();
        var modes = DeviceRows.Children.Cast<DockPanel>().Select(row => row.Children.OfType<ComboBox>().First().SelectedIndex).ToArray();
        if (ids.Any(string.IsNullOrEmpty) || ids.Distinct().Count() != ids.Length || modes.Any(i => i < 0))
        { FooterMessage = "Choose distinct adapters and a connection type."; return; }
        var body = new { device = ids[0], monitor_device = ids.ElementAtOrDefault(1) ?? "", extra_devices = ids.Skip(2).ToArray(),
            mode = Modes[modes[0]], client_ip = ClientBox.Text.Trim(), ports = PortsBox.Text.Trim() };
        if (controllingCapture) return;
        var button = (Button)sender;
        button.IsEnabled = false;
        controllingCapture = true;
        var failure = "Could not apply connection settings. ";
        try
        {
            using var current = System.Text.Json.JsonDocument.Parse(await captureHttp.GetStringAsync(address + "/api/v2/connection"));
            var root = current.RootElement;
            var running = root.GetProperty("running").GetBoolean();
            var selected = root.GetProperty(running ? "settings" : "next");
            var extras = selected.TryGetProperty("extra_devices", out var extra)
                ? extra.EnumerateArray().Select(x => x.GetString()).ToArray() : [];
            var secondary = modes.Skip(1).Select(i => Modes[i]).ToArray();
            var supportsModes = selected.TryGetProperty("secondary_modes", out _);
            if (!supportsModes && secondary.Any(m => m != "direct"))
            { FooterMessage = "Update Airgetlam to choose a different connection type on additional adapters."; return; }
            if (secondary.Select((m,i) => m == AdapterMode(selected,i+1)).All(same => same) &&
                selected.GetProperty("device").GetString() == body.device &&
                selected.GetProperty("monitor_device").GetString() == body.monitor_device &&
                selected.GetProperty("mode").GetString() == body.mode &&
                selected.GetProperty("client_ip").GetString() == body.client_ip &&
                selected.GetProperty("ports").GetString() == body.ports &&
                extras.SequenceEqual(body.extra_devices) &&
                root.GetProperty("next").GetRawText() == selected.GetRawText())
            {
                FooterMessage = "No connection changes.";
                return;
            }
            if (running && MessageBox.Show(this, $"Apply changes and restart capture on {address}? Packets may be missed briefly.",
                "Restart capture", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            if (manager.Selection.Address != address) return;
            using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Put,address + "/api/v2/connection");
            request.Headers.Add("X-Airgetlam-Connection","1");
            var payload = System.Text.Json.JsonSerializer.SerializeToNode(body)!.AsObject();
            if (supportsModes) payload["secondary_modes"] = System.Text.Json.JsonSerializer.SerializeToNode(secondary);
            request.Content = new System.Net.Http.StringContent(payload.ToJsonString(),System.Text.Encoding.UTF8,"application/json");
            using var response = await captureHttp.SendAsync(request);
            response.EnsureSuccessStatusCode();
            editorVersion = null;
            FooterMessage = "Connection settings saved.";
            if (!running) return;
            failure = "Settings saved. Could not confirm capture stopped. ";
            using var stop = await captureHttp.DeleteAsync(address + "/api/v2/capture");
            stop.EnsureSuccessStatusCode();
            failure = "Settings saved. Check capture and press Start if stopped. ";
            for (int attempt = 0; ; attempt++)
            {
                using var check = System.Text.Json.JsonDocument.Parse(await captureHttp.GetStringAsync(address + "/api/v2/connection"));
                if (!check.RootElement.GetProperty("running").GetBoolean()) break;
                if (attempt >= 30) throw new TimeoutException("Capture is still stopping.");
                await Task.Delay(150);
            }
            using var start = await captureStartHttp.PostAsync(address + "/api/v2/capture", null);
            start.EnsureSuccessStatusCode();
            FooterMessage = "Capture restart requested.";
        }
        catch (Exception ex) { FooterMessage = failure + ex.Message; }
        finally { controllingCapture = false; button.IsEnabled = true; RefreshCapture(); }
    }

    private sealed record Speaker(string Id, string Name, string Sound);
    private Speaker? speaker;
    private string? speechAddress;
    private int searchVersion;
    private bool picking;
    private object? voice;
    private readonly SemaphoreSlim speechWrites = new(1);
    private void ResetName()
    {
        searchVersion++;
        speaker = null;
        Speech.Clear();
        Speech.IsEnabled = Listen.IsEnabled = Results.IsOpen = false;
    }

    private void BrowseNames(object sender, RoutedEventArgs e)
    {
        CharacterSearch.Focus();
        CharacterSearch.SelectAll();
        SearchNames("");
    }
    private void FindNames(object sender, TextChangedEventArgs e)
    {
        if (picking) return;
        ResetName();
        if (CharacterSearch.Text.Trim().Length > 0) SearchNames(CharacterSearch.Text.Trim());
    }
    private async void SearchNames(string query)
    {
        int ticket = ++searchVersion;
        if (speechAddress is not string address || address != manager.Selection.Address) return;
        try
        {
            await Task.Delay(220);
            if (ticket != searchVersion) return;
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,
                address + "/api/v2/players?q=" + Uri.EscapeDataString(query));
            using var response = await captureHttp.SendAsync(req,System.Net.Http.HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            using var limit = new CancellationTokenSource(5000);
            await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
            var choices = new List<Speaker>();
            await foreach (var player in System.Text.Json.JsonSerializer.DeserializeAsyncEnumerable<System.Text.Json.JsonElement>(stream, cancellationToken:limit.Token))
            {
                if (ticket != searchVersion) return;
                var name = player.GetProperty("name").GetString();
                var id = player.GetProperty("id").GetString();
                if (string.IsNullOrEmpty(name) || !name.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrEmpty(id) || !id.All(char.IsAsciiDigit)) continue;
                choices.Add(new(id,name,player.TryGetProperty("tts_phonetics", out var t) ? t.GetString() ?? "" : ""));
                if (choices.Count >= 100) break;
            }
            if (ticket != searchVersion || !CharacterSearch.IsKeyboardFocusWithin || address != manager.Selection.Address) return;
            Names.ItemsSource = choices.OrderByDescending(c => c.Name.Equals(query,StringComparison.OrdinalIgnoreCase))
                .ThenBy(c => c.Name,StringComparer.OrdinalIgnoreCase).ToArray();
            Results.IsOpen = choices.Count > 0;
            FooterMessage = choices.Count == 0 ? "No matching characters." : "";
        }
        catch (Exception ex) { if (ticket == searchVersion) FooterMessage = "Character search failed. " + ex.Message; }
    }
    private void SearchKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!Results.IsOpen) return;
        if (e.Key == System.Windows.Input.Key.Escape) Results.IsOpen = false;
        if (e.Key == System.Windows.Input.Key.Enter && Names.Items.Count > 0) Names.SelectedIndex = 0;
    }
    private void ChooseName(object sender, SelectionChangedEventArgs e)
    {
        if (Names.SelectedItem is not Speaker choice) return;
        picking = true;
        searchVersion++;
        Results.IsOpen = false;
        speaker = choice;
        CharacterSearch.Text = choice.Name;
        Speech.Text = choice.Sound;
        Speech.IsEnabled = Listen.IsEnabled = true;
        picking = false;
    }
    private void SpeechKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) CharacterSearch.Focus();
    }
    private static bool Plain(string text) => !text.Any(c => char.IsControl(c) || c is '<' or '>');
    private async void StoreSpeech(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        var value = Speech.Text.Trim();
        if (speaker is not Speaker target || target.Sound == value || speechAddress is not string address ||
            address != manager.Selection.Address) return;
        if (!Plain(value)) { FooterMessage = "Use plain text for phonetics."; return; }
        await speechWrites.WaitAsync();
        try
        {
            using var body = new System.Net.Http.StringContent(System.Text.Json.JsonSerializer.Serialize(new { tts_phonetics = value }),
                System.Text.Encoding.UTF8, "application/json");
            using var response = await captureHttp.PutAsync(address + "/api/v2/players/" + target.Id + "/phonetics",body);
            response.EnsureSuccessStatusCode();
            if (speaker?.Id == target.Id && speechAddress == address) speaker = target with { Sound = value };
            FooterMessage = $"Saved pronunciation for {target.Name}.";
        }
        catch (Exception ex) { FooterMessage = $"Could not save pronunciation for {target.Name}. " + ex.Message; }
        finally { speechWrites.Release(); }
    }
    private void SpeakName(object sender, RoutedEventArgs e)
    {
        if (speaker == null) return;
        var text = Speech.Text.Trim();
        if (text.Length == 0) text = speaker.Name;
        if (!Plain(text)) { FooterMessage = "Use plain text for phonetics."; return; }
        try
        {
            voice ??= Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice",true)!)!;
            ((dynamic)voice).Speak(text, 1 | 2 | 16); // asynchronous, replace pending preview, plain text
        }
        catch (Exception ex) { FooterMessage = "Windows voice preview failed. " + ex.Message; }
    }

    private async void OpenPacketReader(object sender, RoutedEventArgs e)
    {
        if (controllingCapture) return;
        if (!LocalFeed || System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
        {
            ShowInstallWizard(this,"wsl-feed");
            return;
        }
        readerDenied = false;
        readerProblem = null;
        settings.ReaderStopped = false;
        SettingsStore.Save(settings);
        await RepairReader(checkedAddress != manager.Selection.Address, CaptureStop.IsEnabled, true);
        if (readerProblem != null) FooterMessage = readerProblem;
        RefreshCapture();
    }

    private async void CaptureAction(object sender, RoutedEventArgs e)
    {
        if (controllingCapture || sender is not Button { Tag: string action }) return;
        controllingCapture = true;
        try
        {
            var address = manager.Selection.Address ?? throw new InvalidOperationException("Choose an Airgetlam source first.");
            if (action == "open")
            {
                var viewer = new UriBuilder(address);
                if (viewer.Port == 8318) viewer.Port = 8317;
                if (viewer.Scheme != "http" || viewer.UserName != "" || viewer.Password != "") throw new InvalidOperationException("Invalid viewer address.");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(viewer.Uri.AbsoluteUri) { UseShellExecute = true });
                return;
            }
            if (action == "start" && LocalFeed)
            {
                readerDenied = false;
                retryReader = DateTime.MinValue;
                readerProblem = null;
                settings.ReaderStopped = false;
                SettingsStore.Save(settings);
                if (checkedAddress != address || draftSource.TryGetProperty("device", out var device) && device.GetString() == "pktmon0")
                {
                    controllingCapture = false;
                    await RepairReader(checkedAddress != address, false, true);
                    if (readerProblem != null) FooterMessage = readerProblem;
                    return;
                }
            }
            if (action == "start") CaptureStart.IsEnabled = false;
            if (action == "start" && checkedAddress != address && settings.CompanionSource == "wsl" && settings.Airgetlam != null)
            {
                CaptureState.Text = "Starting WSL viewer...";
                var viewerStatus = await manager.ControlAsync(WslAirgetlam.Id, "start");
                FooterMessage = viewerStatus.Error ?? "WSL viewer started.";
                return;
            }
            if (checkedAddress != address) throw new InvalidOperationException("Waiting for the selected viewer.");
            if (action != "start" && MessageBox.Show(this, $"Confirm {action} on {address}? Capture may be interrupted.", "Airgetlam", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            using var request = new System.Net.Http.HttpRequestMessage(action=="stop" ? System.Net.Http.HttpMethod.Delete : System.Net.Http.HttpMethod.Post,
                address + (action=="restart" ? "/api/v2/restart" : "/api/v2/capture"));
            if (action=="restart") request.Headers.Add("X-Airgetlam-Restart", "1");
            using var result = await (action == "start" ? captureStartHttp : captureHttp).SendAsync(request);
            if(result.StatusCode==System.Net.HttpStatusCode.Conflict)throw new InvalidOperationException(await result.Content.ReadAsStringAsync());
            result.EnsureSuccessStatusCode();
            if (settings.CompanionSource == "wsl" && action is "stop" or "restart")
            {
                settings.ReaderStopped = action == "stop";
                SettingsStore.Save(settings);
            }
            FooterMessage = $"Airgetlam {action} requested.";
        }
        catch (Exception ex) { FooterMessage = ex.Message; }
        finally { controllingCapture = false; RefreshCapture(); }
    }

    private long footerExpires;
    private string FooterMessage
    {
        set
        {
            Status.Text = value;
            footerExpires = Environment.TickCount64 + 10000;
        }
    }

    private int refreshVersion;
    private async void Refresh()
    {
        SourceButton.IsEnabled = !busy;
        SourceButton.Content = settings.CompanionSource switch
        {
            "wsl" => "Source · WSL 2  ▾",
            "remote" => "Source - Separate machine",
            "production" => "Source · Production VM  ▾",
            _ => "Source · App defaults  ▾"
        };
        int version = ++refreshVersion;
        if (scanningApps) return;
        scanningApps = true;
        try { await RefreshRows(version); }
        finally
        {
            scanningApps = false;
            if (version != refreshVersion && IsVisible) Refresh();
        }
    }

    private async Task RefreshRows(int version)
    {
        var entries = manager.Entries().ToDictionary(a => a.Id);
        var statuses = await Task.Run(manager.CompanionStatuses);
        if (version != refreshVersion) return;
        var rows = statuses.Select(s =>
        {
            string path = entries.TryGetValue(s.Id, out var entry) ? entry.Executable : "";
            var icon = GetIcon(path);
            return new Row(s.Id, s.Name, s.State, path, s.Error, icon.Image, icon.Error, busy);
        }).Concat(CompanionRelease.Manifest
            .Where(item => !entries.Values.Any(app => CompanionRelease.Repository(app) == item.Repository))
            .Select(item => new Row("", item.Name, "", "", null, null, null, busy, true, true,
                item.Description, $"/Nuadha;component/CompanionIcons/{item.Name}.ico")))
          .Append(new Row("", "Add application", "", "", null, null, null, busy, true)).ToArray();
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

    private async void AddClicked(object sender, RoutedEventArgs e)
    {
        if (busy || updatingViewers) return;
        if (sender is Button { DataContext: Row { IsInstall: true } card })
        {
            await InstallNewCompanion(card.Name);
            return;
        }
        var menu = new ContextMenu { PlacementTarget = (Button)sender };
        var existing = new MenuItem { Header = "Add existing application..." };
        existing.Click += (_, _) => AddExisting();
        menu.Items.Add(existing);
        menu.Items.Add(new Separator());
        foreach (string name in CompanionRelease.Manifest.Select(item => item.Name))
        {
            var item = new MenuItem { Header = "Install " + name + "...",
                IsEnabled = !manager.Entries().Any(a => string.Equals(Path.GetFileName(a.Executable), name + ".exe", StringComparison.OrdinalIgnoreCase)) };
            item.Click += async (_, _) => await InstallNewCompanion(name);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task InstallNewCompanion(string name)
    {
        var folder = CompanionRelease.DefaultFolder(name);
        var location = new TextBlock { Text = folder, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,12) };
        var browse = new Button { Content = "Choose another folder..." };
        var install = new Button { Content = "Install", IsDefault = true, Margin = new Thickness(0,8,0,0) };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Install " + name + " in" });
        panel.Children.Add(location);
        panel.Children.Add(browse);
        panel.Children.Add(install);
        var editor = new Window { Owner = this, Title = "Install " + name, Width = 480,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
        ThemeSettings(editor);
        browse.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog { Title = "Choose installation folder for " + name };
            if (picker.ShowDialog(editor) == true) location.Text = picker.FolderName;
        };
        install.Click += (_, _) => editor.DialogResult = true;
        if (editor.ShowDialog() != true || busy || updatingViewers) return;
        busy = true;
        try
        {
            Refresh();
            FooterMessage = "Installing " + name + "...";
            var path = Path.Combine(location.Text, name + ".exe");
            if (File.Exists(path)) throw new IOException("This file already exists. Use Add existing application or choose another folder.");
            ViewerUpdates.ClearCache();
            var release = await CompanionRelease.Find(new AppEntry("", name, path, ""), newInstall: true)
                ?? throw new IOException("No public release is available for " + name + ". You can still add an existing executable.");
            await release.InstallNew(manager);
            FooterMessage = name + " installed.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cannot install " + name, MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { busy = false; Refresh(); }
    }

    private void AddExisting()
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
        var editor = new Window { Owner = this, Title = "Add application", Width = 460, Height = 290, MinWidth = 360, MinHeight = 270,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel, ResizeMode = ResizeMode.CanResize };
        ThemeSettings(editor);
        save.Click += (_, _) =>
        {
            try { manager.Add(name.Text, dialog.FileName, arguments.Text); editor.DialogResult = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            { MessageBox.Show(editor, ex.Message, "Cannot add application", MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        if (editor.ShowDialog() == true) { FooterMessage = "Application added."; Refresh(); }
    }

    private void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (busy || (sender as Button)?.DataContext is not Row row) return;
        try { manager.Remove(row.Id); FooterMessage = "Application removed from Nuadha; it was not closed."; Refresh(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { FooterMessage = ex.Message; }
    }

    private async Task Control(object sender, string action)
    {
        if (busy || (sender as Button)?.DataContext is not Row row) return;
        busy = true;
        Refresh();
        try
        {
            FooterMessage = "";
            var result = await manager.ControlAsync(row.Id, action);
            FooterMessage = result.Error is null ? "" : $"{result.Name}: {result.Error}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { FooterMessage = ex.Message; }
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
                FooterMessage = "Opened the local Airgetlam viewer.";
                return;
            }
            FooterMessage = await manager.BringToFrontAsync(row.Id) ? $"{row.Name}: window is in front." :
                $"{row.Name}: window restored. Windows declined keyboard focus.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        { FooterMessage = ex.Message; }
        finally { busy = false; Refresh(); }
    }
    private async void StopClicked(object sender, RoutedEventArgs e) => await Control(sender, "stop");
    private async void RestartClicked(object sender, RoutedEventArgs e) => await Control(sender, "restart");

    private void ExportApiCredentials(Window owner)
    {
        var dialog = new SaveFileDialog { FileName = "nuadha-control.json", Filter = "JSON files (*.json)|*.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), OverwritePrompt = false };
        if (dialog.ShowDialog(owner) != true) return;
        try
        {
            CredentialExport.Write(dialog.FileName, settings, api.Fingerprint);
            MessageBox.Show(owner, "Credentials exported with access limited to your Windows account and SYSTEM. " +
                "Keep the file private. Anyone with a copy can control your apps.",
                "Nuadha", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.SecurityException or System.Net.Sockets.SocketException)
        { MessageBox.Show(owner, ex.Message, "Credential export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
