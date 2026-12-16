using System.Windows;
using System.IO;

namespace Nuadha;

public partial class App : Application
{
    private SingleInstance? instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            instance = SingleInstance.Start(this);
            if (instance is null) { Shutdown(); return; }
            var settings = SettingsStore.Load();
            var manager = new AppManager(settings);
            var api = await ControlApi.StartAsync(manager, settings, SettingsStore.GetCertificate(settings));
            var window = new MainWindow(manager, settings, api);
            MainWindow = window;
            window.StartViewerUpdates();
            window.Show();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or System.Net.Sockets.SocketException)
        {
            MessageBox.Show("Nuadha could not start. No settings were overwritten.\n\n" + ex.Message,
                "Nuadha", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
