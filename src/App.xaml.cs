using System.Windows;
using System.IO;

namespace Nuadha;

public partial class App : Application
{
    private IDisposable? diagnostics;
    private SingleInstance? instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (!Nuadha.MainWindow.IsAdministrator && InstallPreferences.Read("Admin") == 1)
        {
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                    { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(Environment.ProcessPath!)! };
                foreach (var arg in e.Args) start.ArgumentList.Add(arg);
                System.Diagnostics.Process.Start(start);
                Shutdown();
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                if (MessageBox.Show("Start without administrator access this time?", "Nuadha",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) { Shutdown(); return; }
            }
        }
        diagnostics = Diagnostics.Start();
        base.OnStartup(e);
        try
        {
            string? resume = null;
            if (e.Args is ["--admin-setup", "hyper" or "wsl" or "wsl-debian" or "wsl-feed" or "vm-linux" or "vm-windows", var pid]
                && int.TryParse(pid, out var previous) && previous > 0 && previous != Environment.ProcessId)
            {
                if (!Nuadha.MainWindow.IsAdministrator) throw new InvalidOperationException("Setup requires administrator access.");
                // Wait for the old instance to release its mutex, settings and API port.
                try
                {
                    using var parent = System.Diagnostics.Process.GetProcessById(previous);
                    if (!parent.WaitForExit(15000)) throw new InvalidOperationException("The previous Nuadha instance is still closing. Please reopen Nuadha.");
                }
                catch (ArgumentException) { /* Already exited. */ }
                resume = e.Args[1];
            }
            instance = SingleInstance.Start(this);
            if (instance is null) { Shutdown(); return; }
            bool firstRun = !File.Exists(Path.Combine(SettingsStore.DirectoryPath, "settings.json"));
            var settings = SettingsStore.Load();
            InstallPreferences.ApplyUpdates(settings);
            var manager = new AppManager(settings);
            var api = await ControlApi.StartAsync(manager, settings, SettingsStore.GetCertificate(settings));
            var window = new MainWindow(manager, settings, api);
            MainWindow = window;
            window.StartViewerUpdates();
            window.Show();
            if (resume != null) window.OpenAdminSetup(resume);
            else if (firstRun || settings.PendingSetup != null || e.Args.Contains("--setup")) window.ShowInstallWizard(window);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or System.Net.Sockets.SocketException)
        {
            Diagnostics.Report(ex);
            MessageBox.Show("Nuadha could not start. No settings were overwritten.\n\n" + ex.Message,
                "Nuadha", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        diagnostics?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
