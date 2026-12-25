using Microsoft.Win32;
using System.IO;

namespace Nuadha;

internal static class InstallPreferences
{
    private const string Key = @"Software\Nuadha\Install";
    private static RegistryKey? Open(bool write = false)
    {
        var key = Registry.CurrentUser.OpenSubKey(Key, write);
        if (key?.GetValue("Directory") is string folder &&
            string.Equals(Path.TrimEndingDirectorySeparator(folder),
                Path.GetDirectoryName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase))
            return key;
        key?.Dispose();
        return null;
    }

    internal static int? Read(string name)
    {
        using var key = Open();
        return key?.GetValue(name) as int?;
    }

    internal static void Write(string name, bool value)
    {
        using var key = Open(true) ?? throw new IOException("Installation preferences unavailable.");
        key.SetValue(name, value ? 1 : 0);
    }

    internal static void ApplyUpdates(Settings settings)
    {
        using var key = Open(true);
        if (key?.GetValue("Updates") is not int enabled) return;
        settings.AutoUpdateApps = enabled == 1;
        SettingsStore.Save(settings);
        key.DeleteValue("Updates", false);
    }
}
