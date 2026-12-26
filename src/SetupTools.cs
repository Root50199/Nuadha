using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Windows.Shell;
using System.Windows.Automation;

namespace Nuadha;

public partial class MainWindow
{
    private void ApplyChrome(Window window, StackPanel buttons)
    {
        window.WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = window == this ? 54 : 38, GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(5), CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });
        WindowChrome.SetIsHitTestVisibleInChrome(buttons, true);
        Button Add(string name, string glyph, Action action)
        {
            var button = new Button { Style = (Style)FindResource("ActionButton"), Content = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, ToolTip = name,
                Width = 38, Height = 30, Padding = new Thickness(0), Background = Brushes.Transparent };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => action();
            buttons.Children.Add(button);
            return button;
        }
        Add("Minimize", "\uE921", () => window.WindowState = WindowState.Minimized);
        var maximize = Add("Maximize", "\uE922", () => window.WindowState =
            window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        Add("Close", "\uE8BB", window.Close);
        window.StateChanged += (_, _) =>
        {
            bool full = window.WindowState == WindowState.Maximized;
            maximize.Content = full ? "\uE923" : "\uE922";
            maximize.ToolTip = full ? "Restore" : "Maximize";
            AutomationProperties.SetName(maximize, (string)maximize.ToolTip);
            window.BorderThickness = new Thickness(full ? SystemParameters.WindowResizeBorderThickness.Left + 4 : 0);
        };
    }

    private void ThemeSettings(Window window)
    {
        var content = (UIElement)window.Content;
        window.Content = null;
        var frame = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(16, 7, 7, 3) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        header.Children.Add(new TextBlock { Text = window.Title, Foreground = Foreground,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis });
        DockPanel.SetDock(header, Dock.Top);
        frame.Children.Add(header);
        frame.Children.Add(content);
        window.Content = frame;
        ApplyChrome(window, buttons);
        window.Background = Background;
        window.Foreground = Foreground;
        window.Resources[typeof(Button)] = (Style)FindResource("ActionButton");
        foreach (var type in new[]{ typeof(TextBox), typeof(Expander), typeof(CheckBox) })
        {
            var style = new Style(type);
            style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, Foreground));
            if (type == typeof(TextBox))
            {
                style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(24,35,54))));
                style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(57,76,105))));
                style.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(7,6,7,6)));
                style.Setters.Add(new Setter(TextBox.CaretBrushProperty, Brushes.White));
            }
            if (type == typeof(Expander))
            {
                style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(25,36,55))));
                style.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(8)));
            }
            window.Resources[type] = style;
        }
    }

    private void AddSetupTools(StackPanel panel, Window window)
    {
        var body = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(new Expander { Header = "Setup", Content = body, Margin = new Thickness(0,10,0,0) });
        var wizard = new Button { Content = "Installation wizard", Margin = new Thickness(0,0,0,8) };
        wizard.Click += (_, _) =>
        {
            window.Close();
            Dispatcher.BeginInvoke(new Action(() => ShowInstallWizard(this)));
        };
        body.Children.Add(wizard);
        var hyper = new Button { Content = "Hyper-V setup..." };
        hyper.Click += HyperVSetupClicked;
        body.Children.Add(hyper);
        var wsl = new Button { Content = "Check and register WSL 2 viewer", Margin = new Thickness(0,8,0,0) };
        body.Children.Add(wsl);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6,0,6) };
        body.Children.Add(status);
        wsl.Click += async (_, _) =>
        {
            wsl.IsEnabled = false;
            status.Text = "Checking Debian...";
            try
            {
                var start = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "wsl.exe"))
                    { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true };
                foreach (var arg in new[] { "-d","Debian","-u","root","--exec","/bin/bash","-c",
                    "[[ $(uname -r) == *microsoft-standard-WSL2* && -x /opt/airgetlam/airgetlam ]]" })
                    start.ArgumentList.Add(arg);
                using var check = Process.Start(start) ?? throw new InvalidOperationException("WSL is unavailable.");
                var errors = check.StandardError.ReadToEndAsync();
                await check.WaitForExitAsync();
                if (check.ExitCode != 0) throw new InvalidOperationException("Install Debian under WSL 2 with Airgetlam at /opt/airgetlam/airgetlam. " + await errors);
                if (settings.Airgetlam == null) manager.ConfigureAirgetlam(new AirgetlamProfile());
                Refresh();
                status.Text = "Debian viewer registered. Use Source to select WSL 2.";
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { wsl.IsEnabled = true; }
        };
        body.Children.Add(new TextBlock { Text = "Separate machine - enter the viewer URL on your trusted network, then choose Separate machine under Source.", TextWrapping = TextWrapping.Wrap });
        var row = new DockPanel { Margin = new Thickness(0,6,0,0) };
        var url = new TextBox { Text = settings.RemoteAddress, ToolTip = "http://computer:8317" };
        var test = new Button { Content = "Test connection", Margin = new Thickness(6,0,0,0) };
        DockPanel.SetDock(test,Dock.Right);
        row.Children.Add(test);
        row.Children.Add(url);
        body.Children.Add(row);
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        body.Children.Add(result);
        void Persist()
        {
            string prior = settings.RemoteAddress;
            try
            {
                var value = url.Text.Trim();
                if (value == prior) return;
                if (settings.CompanionSource == "remote") throw new InvalidOperationException("Switch to another source before editing the active connection.");
                settings.RemoteAddress = value == "" ? "" : CompanionRouting.Resolve("remote","",value).Address!;
                SettingsStore.Save(settings);
                result.Text = "";
            }
            catch (Exception ex) { settings.RemoteAddress = prior; result.Text = ex.Message; }
        }
        url.IsReadOnly = settings.CompanionSource == "remote";
        body.Children.Add(new TextBlock { Text = "Remote updates (optional) — install nuadha-update on the other computer and verify SSH key access first. Clear the username to disable.", TextWrapping = TextWrapping.Wrap });
        var login = new TextBox { Text = settings.RemoteUpdateUser, ToolTip = "Remote SSH username" };
        body.Children.Add(login);
        var applyRemote = new Button { Content = "Save SSH update access for this address" };
        body.Children.Add(applyRemote);
        applyRemote.Click += (_, _) =>
        {
            var user = login.Text.Trim();
            var address = settings.RemoteAddress;
            if (user != "" && (url.Text.Trim().TrimEnd('/') != address.TrimEnd('/') ||
                !ViewerUpdates.RemoteEnabled(new Settings { RemoteAddress = address, RemoteUpdateAddress = address, RemoteUpdateUser = user }, address)))
            {
                result.Text = "Enter a valid remote viewer address and SSH username.";
                return;
            }
            var old = (settings.RemoteUpdateUser,settings.RemoteUpdateAddress);
            settings.RemoteUpdateUser = user;
            settings.RemoteUpdateAddress = user == "" ? "" : address;
            try
            {
                SettingsStore.Save(settings);
                result.Text = user == "" ? "Remote updates disabled." : "Remote updates enabled for " + address;
            }
            catch (Exception ex)
            {
                (settings.RemoteUpdateUser,settings.RemoteUpdateAddress) = old;
                result.Text = ex.Message;
            }
        };
        url.LostKeyboardFocus += (_, _) => Persist();
        window.Closing += (_, _) => Persist();
        test.Click += async (_, _) =>
        {
            test.IsEnabled = url.IsEnabled = false;
            try
            {
                await CompanionRouting.VerifyAsync(CompanionRouting.Resolve("remote","",url.Text.Trim()));
                result.Text = "Airgetlam connected.";
            }
            catch (Exception ex) { result.Text = ex.Message; }
            finally { test.IsEnabled = url.IsEnabled = true; }
        };
    }
}
