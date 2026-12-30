using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nuadha;

internal static class FirewallAccess
{
    internal static async Task Request(Window owner, Button button, int port)
    {
        const string app = "Nuadha";
        string? exe = Environment.ProcessPath;
        if (port is < 1 or > 65535 || !string.Equals(Path.GetFileName(exe), app + ".exe", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(owner, $"Launch {app}.exe with a valid port to request access.", "Windows Firewall");
            return;
        }
        if (MessageBox.Show(owner,
            $"Allow devices on your local subnet to reach {app} on TCP port {port} on private networks?\n\nThe Nuadha API still requires its access token. This rule only covers Nuadha.\n\nWindows may ask for administrator approval.",
            "Windows Firewall", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        button.IsEnabled = false;
        try
        {
            var encodedPath = Convert.ToBase64String(Encoding.Unicode.GetBytes(exe!));
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $program = [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('{{encodedPath}}'))
                $name = '{{app}}-LocalSubnet-TCP'
                $rule = @{
                    Name = $name
                    Direction = 'Inbound'
                    Action = 'Allow'
                    Enabled = 'True'
                    Program = $program
                    Protocol = 'TCP'
                    LocalPort = {{port}}
                    RemoteAddress = 'LocalSubnet'
                    Profile = 'Private'
                }
                if (Get-NetFirewallRule -Name $name -ErrorAction SilentlyContinue) {
                    Set-NetFirewallRule @rule
                } else {
                    New-NetFirewallRule @rule -DisplayName '{{app}} - Private LAN'
                }
                """;
            var command = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -EncodedCommand " + command)
            {
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Environment.SystemDirectory
            };
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Windows PowerShell.");
            await process.WaitForExitAsync();
            MessageBox.Show(owner, process.ExitCode == 0
                ? $"Private LAN rule saved for {app} on TCP {port}. Existing block rules still take precedence."
                : "Windows could not save the rule. Check Windows Defender Firewall and administrator permissions.", "Windows Firewall");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(owner, ex.Message, "Windows Firewall");
        }
        finally { button.IsEnabled = true; }
    }
}
