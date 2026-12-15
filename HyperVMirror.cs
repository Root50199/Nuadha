using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Nuadha;

public partial class MainWindow
{
    private const string MirrorFeatureId = "776e0ba7-94a1-41c8-8f28-951f524251b5";

    private sealed record MirrorAdapter(string Vm, string Adapter, string Switch, bool Source, string Destination)
    {
        public string Display => $"{Vm} / {Adapter} on {Switch} — " +
            (Source && Destination == "Destination" ? "mirror configured" :
                $"external source {(Source ? "enabled" : "missing")}, VM port {Destination}");
    }

    private static async Task<MirrorAdapter[]> GetMirrorAdaptersAsync(bool elevated)
    {
        string script = $$"""
            $ErrorActionPreference = 'Stop'
            $rows = @(foreach ($switch in Get-VMSwitch | Where-Object SwitchType -eq External) {
                $feature = Get-VMSwitchExtensionPortFeature -ExternalPort -SwitchName $switch.Name -FeatureId '{{MirrorFeatureId}}' | Select-Object -First 1
                foreach ($adapter in Get-VM | Get-VMNetworkAdapter | Where-Object SwitchName -eq $switch.Name) {
                    [pscustomobject]@{ Vm = [string]$adapter.VMName; Adapter = [string]$adapter.Name;
                        Switch = [string]$switch.Name; Source = ($null -ne $feature -and $feature.SettingData.MonitorMode -eq 2);
                        Destination = [string]$adapter.PortMirroring }
                }
            })
            ConvertTo-Json -InputObject $rows -Compress
            """;
        if (!elevated)
            return JsonSerializer.Deserialize<MirrorAdapter[]>(await RunWindowsPowerShellAsync(script)) ?? [];

        string result = Path.GetTempFileName();
        try
        {
            string escaped = result.Replace("'", "''");
            string wrapped = "try { $json = & {" + Environment.NewLine + script + Environment.NewLine +
                "}; [IO.File]::WriteAllText('" + escaped +
                "', $json); exit 0 } catch { [IO.File]::WriteAllText('" + escaped +
                "', $_.Exception.Message); exit 1 }";
            int exit = await RunElevatedHyperVAsync(wrapped);
            string output = await File.ReadAllTextAsync(result);
            if (exit != 0)
                throw new IOException(string.IsNullOrWhiteSpace(output) ? "Windows could not read the Hyper-V settings." : output);
            return JsonSerializer.Deserialize<MirrorAdapter[]>(output) ?? [];
        }
        finally { File.Delete(result); }
    }

    private static async Task ConfigureMirrorAsync(MirrorAdapter target)
    {
        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(target)));
        string script = $$"""
            $ErrorActionPreference = 'Stop'
            try {
                $target = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{{payload}}')) | ConvertFrom-Json
                $switch = @(Get-VMSwitch | Where-Object { $_.Name -eq $target.Switch -and $_.SwitchType -eq 'External' })
                $vm = @(Get-VM | Where-Object Name -eq $target.Vm)
                if ($switch.Count -ne 1 -or $vm.Count -ne 1) { throw 'The selected external switch or VM is no longer available.' }
                $adapter = @($vm[0] | Get-VMNetworkAdapter | Where-Object { $_.Name -eq $target.Adapter -and $_.SwitchName -eq $target.Switch })
                if ($adapter.Count -ne 1) { throw 'The selected VM adapter changed or is ambiguous.' }
                if ($adapter[0].PortMirroring -eq 'Source') { throw 'The selected VM adapter is already a mirror source.' }

                $feature = @(Get-VMSwitchExtensionPortFeature -ExternalPort -SwitchName $switch[0].Name -FeatureId '{{MirrorFeatureId}}')
                if ($feature.Count -gt 1) { throw 'The switch has ambiguous port security settings.' }
                if ($feature.Count -eq 0) {
                    $default = @(Get-VMSystemSwitchExtensionPortFeature -FeatureId '{{MirrorFeatureId}}')
                    if ($default.Count -ne 1) { throw 'The switch port security feature is unavailable.' }
                    $default[0].SettingData.MonitorMode = 2
                    Add-VMSwitchExtensionPortFeature -ExternalPort -SwitchName $switch[0].Name -VMSwitchExtensionFeature $default[0] | Out-Null
                } elseif ($feature[0].SettingData.MonitorMode -ne 2) {
                    $feature[0].SettingData.MonitorMode = 2
                    Set-VMSwitchExtensionPortFeature -ExternalPort -SwitchName $switch[0].Name -VMSwitchExtensionFeature $feature[0] | Out-Null
                }
                if ($adapter[0].PortMirroring -ne 'Destination') {
                    Set-VMNetworkAdapter -VMNetworkAdapter $adapter[0] -PortMirroring Destination
                }
                exit 0
            } catch { exit 1 }
            """;
        if (await RunElevatedHyperVAsync(script) != 0)
            throw new IOException("Windows could not apply both mirror settings. Check the current settings again.");
    }

    private static async Task<int> RunElevatedHyperVAsync(string script)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var start = new ProcessStartInfo(WindowsPowerShell)
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encoded}"
        };
        using var process = Process.Start(start) ?? throw new IOException("Could not open elevated Windows PowerShell.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}

