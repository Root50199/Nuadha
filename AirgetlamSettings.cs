using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nuadha;

public partial class MainWindow
{
    private void AirgetlamSettingsClicked(object sender, RoutedEventArgs e)
    {
        var profile = settings.Airgetlam ?? new AirgetlamProfile();
        var panel = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window
        {
            Owner = this, Title = "Airgetlam · Debian WSL 2", Width = 640,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel
        };
        void Note(string text) => panel.Children.Add(new TextBlock
            { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 5) });
        TextBox Field(string label, string value, string filter)
        {
            Note(label);
            var row = new DockPanel();
            var box = new TextBox { Text = value, VerticalContentAlignment = VerticalAlignment.Center };
            var pick = new Button { Content = "Browse…", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 3, 8, 3) };
            pick.Click += (_, _) =>
            {
                var file = new OpenFileDialog { Filter = filter };
                if (file.ShowDialog(dialog) == true) box.Text = file.FileName;
            };
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(pick);
            row.Children.Add(box);
            panel.Children.Add(row);
            return box;
        }
        var game = GameDataSettings.Load();
        string dump = string.IsNullOrWhiteSpace(game.DumpRoot) ? game.DumpLocation : game.DumpRoot;
        Note("Nuadha runs /opt/airgetlam/airgetlam inside Debian. The local viewer uses port 18317. " +
             "Launch or restart the viewer to apply saved changes.");
        Note("Leave the catalog blank to use the game dump with icons. JSON catalogs omit icons.\n" +
             (string.IsNullOrWhiteSpace(dump) ? "No game dump configured." : dump));
        var data = Field("Compiled game catalog override (.json) or game dump folder", profile.Catalog, "Game catalog|*.json");
        var ops = Field("Opcode catalog (optional)", profile.Opcodes, "Opcode list|*.txt");
        Note("Debian stores private and general history separately in /var/lib/nuadha-airgetlam. " +
             "Blank fields create empty databases on first use. Standalone snapshots only seed missing files. Existing history is never replaced.");
        var me = Field("Private seed for me.sqlite", profile.PrivateSeed, "SQLite snapshot|*.sqlite;*.db");
        var general = Field("General seed for general.sqlite", profile.GeneralSeed, "SQLite snapshot|*.sqlite;*.db");
        var pairing = Field("Airgetlam export pairing file", settings.AirgetlamExportPairing, "Airgetlam pairing|*.json");
        var exports = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var role in new[] { "private", "general" })
        {
            var export = new Button { Content = $"Export {role} database", Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(8, 4, 8, 4) };
            export.Click += async (_, _) =>
            {
                var saveFile = new SaveFileDialog { FileName = AirgetlamDatabaseExport.FileName(role),
                    AddExtension = true, DefaultExt = ".sqlite", Filter = "SQLite snapshot|*.sqlite" };
                if (saveFile.ShowDialog(dialog) != true) return;
                exports.IsEnabled = false;
                try
                {
                    string configured = pairing.Text.Trim();
                    await AirgetlamDatabaseExport.SaveAsync(AirgetlamDatabaseExport.PairingPath(configured),
                        role, saveFile.FileName, CancellationToken.None);
                    settings.AirgetlamExportPairing = configured;
                    SettingsStore.Save(settings);
                    MessageBox.Show(dialog, "Database snapshot saved.", "Airgetlam export");
                }
                catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Airgetlam export failed"); }
                finally { exports.IsEnabled = true; }
            };
            exports.Children.Add(export);
        }
        panel.Children.Add(exports);
        var resume = new CheckBox { Content = "Start capture with the viewer’s saved interface (requires a running feed)",
            IsChecked = profile.ResumeCapture, Margin = new Thickness(0, 16, 0, 12) };
        panel.Children.Add(resume);
        var save = new Button { Content = settings.Airgetlam is null ? "Add WSL viewer" : "Save settings",
            Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
        save.Click += (_, _) =>
        {
            try
            {
                var next = new AirgetlamProfile(data.Text.Trim(), ops.Text.Trim(), me.Text.Trim(),
                    general.Text.Trim(), resume.IsChecked == true);
                next.Sources(game);
                manager.ConfigureAirgetlam(next);
                dialog.DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Cannot save Airgetlam settings"); }
        };
        panel.Children.Add(save);
        if (dialog.ShowDialog() == true)
        {
            Status.Text = "Airgetlam settings saved. Launch or restart the WSL viewer to apply.";
            Refresh();
        }
    }
}
