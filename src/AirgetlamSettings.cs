using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nuadha;

public partial class MainWindow
{
    private void AddAirgetlamSettings(StackPanel panel, Window dialog, StackPanel advanced)
    {
        StackPanel Section(string title, StackPanel? parent = null)
        {
            var body = new StackPanel { Margin = new Thickness(8) };
            (parent ?? panel).Children.Add(new Expander { Header = title, Content = body, Margin = new Thickness(0, 10, 0, 0) });
            return body;
        }
        void Note(StackPanel body, string text) => body.Children.Add(new TextBlock
            { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) });
        var profile = settings.Airgetlam ?? new AirgetlamProfile();
        var general = Section("General - Airgetlam (WSL 2)");
        var resume = new CheckBox { Content = "Start capture automatically when the WSL viewer starts", IsChecked = profile.ResumeCapture };
        general.Children.Add(resume);
        var selected = manager.Selection;
        bool remote = selected.Source is "production" or "remote";
        string target = remote ? selected.Address! : selected.Source == "wsl" ? "WSL 2 (Debian)" : "Select a source first";
        var backup = Section("Backup & Restore - " + target);
        var account = new TextBox();
        if (remote)
        {
            Note(backup, "Guest SSH username (requires a trusted SSH key and Airgetlam 0.1.33 or later on the guest PATH, see README). For forwarded addresses select the guest directly by LAN address.");
            backup.Children.Add(account);
        }
        if (selected.Address == null) { Note(backup, target); backup.IsEnabled = false; }
        Note(backup, "Export saves a snapshot. Merge adds missing records and uses newer observations. Private snapshots require the matching installation key. Use only trusted files.");
        Note(backup, remote ? "Stop the guest viewer before merging, updating or purging. Restart it manually afterward. Export a backup first." : "Merge and purge briefly stop a running WSL viewer. Capture may miss packets. Export a backup first.");
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var progress = new ProgressBar { Height = 8, Margin = new Thickness(0, 6, 0, 4), Visibility = Visibility.Collapsed };
        bool busy = false;
        dialog.Closing += (_, e) => e.Cancel |= busy;
        foreach (string role in new[] { "private", "general" })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            backup.Children.Add(row);
            row.Children.Add(new TextBlock { Text = role == "private" ? "Private history" : "General history", Width = 140, VerticalAlignment = VerticalAlignment.Center });
            foreach (string action in role == "general" ? new[] { "Export", "Merge", "Update", "Purge" } : new[] { "Export", "Merge", "Purge" })
            {
                var button = new Button { Content = action + "...", Margin = new Thickness(3), MinWidth = 90, Padding = new Thickness(6,4,6,4) };
                row.Children.Add(button);
                button.Click += async (_, _) =>
                {
                    string? file = null;
                    if (action == "Export")
                    {
                        var picker = new SaveFileDialog { FileName = AirgetlamDatabaseExport.FileName(role), DefaultExt = ".sqlite", Filter = "SQLite snapshot|*.sqlite" };
                        if (picker.ShowDialog(dialog) != true) return;
                        file = picker.FileName;
                    }
                    else
                    {
                        bool purge = action == "Purge";
                        if (!purge && action != "Update")
                        {
                            var picker = new OpenFileDialog { Filter = "SQLite snapshot|*.sqlite;*.db" };
                            if (picker.ShowDialog(dialog) != true) return;
                            file = picker.FileName;
                        }
                        string question = purge
                            ? $"Permanently delete ALL current {role} history on {target}? This cannot be undone. " +
                              (role == "private" ? "This includes inventory, auctions and saved game state." : "Public profiles may reappear from private history.")
                            : action == "Update" ? $"Download the general database from Airgetlam Releases and merge newer observations into {target}? Existing newer records are kept."
                            : $"Merge this file into {role} history on {target}?\n{file}";
                        if (MessageBox.Show(dialog, question + (remote ? "\n\nThe guest viewer must be stopped." : "\n\nA running viewer will restart and may miss packets."),
                            action + " " + role + " history", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    }
                    busy = true;
                    var locked = panel.Children.Cast<UIElement>()
                        .Where(c => c.IsEnabled && (c as Expander)?.Content != backup)
                        .Concat(backup.Children.OfType<StackPanel>()).ToList();
                    foreach (var control in locked) control.IsEnabled = false;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    string stage = $"{action} in progress for {role} history...";
                    void Render() => result.Text = $"{stage}    |    Elapsed {(int)clock.Elapsed.TotalMinutes:00}:{clock.Elapsed.Seconds:00}";
                    void Report(string message, double? percent)
                    {
                        stage = message;
                        progress.IsIndeterminate = percent == null;
                        progress.Value = percent ?? 0;
                        Render();
                    }
                    void Step(string message) => Report(message, null);
                    progress.Visibility = Visibility.Visible;
                    Step(stage);
                    timer.Tick += (_, _) => Render();
                    timer.Start();
                    result.BringIntoView();
                    try
                    {
                        if (manager.Selection != selected || selected.Address == null)
                            throw new InvalidOperationException("Source changed. Reopen settings.");
                        if (remote)
                        {
                            var user = account.Text.Trim();
                            if (action == "Update")
                                file = (await ParserRelease.GeneralSeed(Report) ?? throw new System.IO.IOException("No general database available.")).File;
                            Step($"{action} on {target} via SSH...");
                            await RemoteHistory.RunAsync(new Uri(target), user, role, action == "Update" ? "Merge" : action, file);
                        }
                        else if (action == "Export")
                            await AirgetlamDatabaseExport.SaveAsync(AirgetlamDatabaseExport.PairingPath(settings.AirgetlamExportPairing), role, file!, CancellationToken.None);
                        else if (action == "Update")
                        {
                            var seed = await ParserRelease.GeneralSeed(Report)
                                ?? throw new System.IO.IOException("This release has no general database.");
                            await manager.MaintainHistoryAsync("general", seed.File, Step);
                        }
                        else await manager.MaintainHistoryAsync(role, file, Step);
                        Step($"{action} complete for {role} history.");
                    }
                    catch (Exception ex) { result.Text = ex.Message; }
                    finally
                    {
                        timer.Stop();
                        progress.IsIndeterminate = false;
                        progress.Visibility = Visibility.Collapsed;
                        foreach (var control in locked) control.IsEnabled = true;
                        busy = false;
                        Refresh();
                    }
                };
            }
        }
        backup.Children.Add(progress);
        backup.Children.Add(result);
        var developer = Section("Developer settings", advanced);
        Note(developer, "Leave blank to use the game dump, built-in opcodes and automatic export pairing.");
        TextBox Field(string title, string value)
        {
            Note(developer, title);
            var box = new TextBox { Text = value };
            developer.Children.Add(box);
            return box;
        }
        var catalog = Field("Game catalog or dump folder", profile.Catalog);
        var ops = Field("Opcode catalog", profile.Opcodes);
        var pairing = Field("Export pairing file", settings.AirgetlamExportPairing);
        void Persist()
        {
            var prior = settings.AirgetlamExportPairing;
            try
            {
                var next = (settings.Airgetlam ?? profile) with { Catalog = catalog.Text.Trim(), Opcodes = ops.Text.Trim(), ResumeCapture = resume.IsChecked == true };
                if (next == (settings.Airgetlam ?? profile) && prior == pairing.Text.Trim()) return;
                if (next.Catalog != (settings.Airgetlam ?? profile).Catalog || next.Opcodes != (settings.Airgetlam ?? profile).Opcodes)
                {
                    AirgetlamProfile.Local(next.Catalog, true);
                    AirgetlamProfile.Local(next.Opcodes);
                }
                settings.AirgetlamExportPairing = pairing.Text.Trim();
                manager.ConfigureAirgetlam(next);
                Refresh();
            }
            catch (Exception ex)
            {
                settings.AirgetlamExportPairing = prior;
                MessageBox.Show(dialog, ex.Message, "Could not save viewer settings");
            }
        }
        resume.Click += (_, _) => Persist();
        foreach (var field in new[] { catalog, ops, pairing })
            field.LostKeyboardFocus += (_, _) => Persist();
        dialog.Closing += (_, _) => Persist();
    }
}
