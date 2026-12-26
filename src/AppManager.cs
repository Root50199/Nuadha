using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nuadha;

internal sealed record AppStatus(string Id, string Name, string State, int[] ProcessIds, string? Error);

internal sealed partial class AppManager(Settings settings, string? diagnosticsDirectory = null)
{
    private readonly object gate = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    internal AppDiagnostics Diagnostics { get; } = new(diagnosticsDirectory);

    internal void SetAutoUpdates(bool enabled)
    {
        lock (gate)
        {
            bool previous = settings.AutoUpdateApps;
            settings.AutoUpdateApps = enabled;
            try { SettingsStore.Save(settings); }
            catch { settings.AutoUpdateApps = previous; throw; }
        }
    }

    internal AppEntry[] Entries()
    {
        lock (gate) return settings.Airgetlam is null ? settings.Apps.ToArray() : [.. settings.Apps, WslAirgetlam.Entry];
    }

    internal async Task MaintainHistoryAsync(string role, string? file, Action<string>? report = null)
    {
        report?.Invoke("Waiting for database access...");
        await operations.WaitAsync();
        try
        {
            AirgetlamProfile profile;
            lock (gate) profile = settings.Airgetlam ?? throw new InvalidOperationException("Add the WSL viewer first.");
            await WslAirgetlam.MaintainAsync(role, file, profile, Diagnostics, report);
        }
        finally { operations.Release(); }
    }

    internal void ConfigureAirgetlam(AirgetlamProfile? profile)
    {
        lock (gate)
        {
            var previous = settings.Airgetlam;
            settings.Airgetlam = profile;
            try { SettingsStore.Save(settings); }
            catch { settings.Airgetlam = previous; throw; }
        }
    }

    internal void Add(string name, string executable, string arguments)
    {
        name = name.Trim();
        executable = Path.GetFullPath(executable.Trim());
        if (Path.GetFileName(executable).Equals("airgetlam.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use Airgetlam (WSL 2) in Settings. Windows execution is disabled.");
        if (name.Length == 0 || !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(executable))
            throw new InvalidOperationException("Choose an existing executable and enter a name.");
        lock (gate)
        {
            if (settings.Apps.Any(a => a.Executable.Equals(executable, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("That executable is already configured.");
            var entry = new AppEntry(Guid.NewGuid().ToString("N"), name, executable, arguments);
            settings.Apps.Add(entry);
            try { SettingsStore.Save(settings); }
            catch { settings.Apps.Remove(entry); throw; }
        }
    }

    internal void Remove(string id)
    {
        if (id == WslAirgetlam.Id) { ConfigureAirgetlam(null); return; }
        lock (gate)
        {
            var entry = settings.Apps.FirstOrDefault(a => a.Id == id)
                ?? throw new InvalidOperationException("Application not found.");
            int index = settings.Apps.IndexOf(entry);
            settings.Apps.RemoveAt(index);
            try { SettingsStore.Save(settings); }
            catch { settings.Apps.Insert(index, entry); throw; }
        }
    }

    internal AppStatus[] CompanionStatuses() => Entries().Where(entry => entry.Id != WslAirgetlam.Id).Select(Status).ToArray();

    internal AppStatus[] Statuses() => Entries().Select(entry => entry.Id == WslAirgetlam.Id
        ? WslAirgetlam.StatusAsync().GetAwaiter().GetResult() : Status(entry)).ToArray();

    private static AppStatus Status(AppEntry entry)
    {
        var (processes, error) = FindProcesses(entry);
        try
        {
            return new(entry.Id, entry.Name, error is not null ? "unknown" : processes.Count > 0 ? "running" : "stopped",
                processes.Select(p => p.Id).ToArray(), error);
        }
        finally { processes.ForEach(p => p.Dispose()); }
    }

    internal static string UpdateState(AppEntry entry) => Status(entry).State;

    internal async Task InstallReleaseAsync(AppEntry entry, string stage, bool restartApproved)
    {
        await operations.WaitAsync();
        try
        {
            if (!Entries().Contains(entry) || CompanionRelease.Repository(entry) == null)
                throw new InvalidOperationException("Application configuration changed.");
            var state = Status(entry).State;
            if (state != "stopped" && !(state == "running" && restartApproved))
                throw new InvalidOperationException("Close the app before updating.");
            bool resume = state == "running";
            string backup = entry.Executable + ".previous";
            if (resume) await ControlLockedAsync(entry.Id, "stop");
            try
            {
                if (Status(entry).State != "stopped") throw new IOException("App is still running.");
                File.Replace(stage, entry.Executable, backup);
            }
            catch
            {
                if (resume) await ControlLockedAsync(entry.Id, "start");
                throw;
            }
            if (!resume) return;
            try
            {
                await ControlLockedAsync(entry.Id, "start");
                await Task.Delay(1800);
                var check = Status(entry);
                if (check.Error != null) throw new IOException("Could not verify the updated app. " + check.Error);
                if (check.State != "running") throw new IOException("Updated app did not stay open.");
            }
            catch
            {
                if (Status(entry).State == "stopped")
                {
                    File.Replace(backup, entry.Executable, null);
                    await ControlLockedAsync(entry.Id, "start");
                }
                throw;
            }
        }
        finally { operations.Release(); }
    }

    internal async Task<AppStatus> ControlAsync(string id, string action)
    {
        await operations.WaitAsync();
        try { return await ControlLockedAsync(id, action); }
        finally { operations.Release(); }
    }

    private async Task<AppStatus> ControlLockedAsync(string id, string action)
    {
            var entry = Entries().FirstOrDefault(a => a.Id == id)
                ?? throw new InvalidOperationException("Application not found.");
            if (action is not ("start" or "stop" or "restart"))
                throw new InvalidOperationException("Unknown action.");
            Diagnostics.Record(entry, "control-request", action);
            if (id == WslAirgetlam.Id)
            {
                AirgetlamProfile profile;
                lock (gate) profile = settings.Airgetlam ?? throw new InvalidOperationException("WSL viewer is not configured.");
                try { return await WslAirgetlam.ControlAsync(action, profile, Diagnostics); }
                catch (Exception e)
                {
                    Diagnostics.Record(entry, "control-failed", e.Message);
                    throw new InvalidOperationException(e.Message, e);
                }
            }
            if (Path.GetFileName(entry.Executable).Equals("airgetlam.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use the WSL 2 viewer instead of a Windows executable.");
            var (processes, error) = FindProcesses(entry);
            try
            {
                if (error is not null) throw new InvalidOperationException(error);
                if (action is "stop" or "restart")
                {
                    foreach (var process in processes)
                    {
                        if (!RequestClose(process, entry.Name))
                            throw new InvalidOperationException($"{entry.Name} has no closable window; it was not terminated.");
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        try { await process.WaitForExitAsync(timeout.Token); }
                        catch (OperationCanceledException)
                        {
                            throw new InvalidOperationException($"{entry.Name} did not close. Check for an unsaved-changes prompt.");
                        }
                    }
                }
                if ((action == "start" && processes.Count == 0) || action == "restart")
                {
                    if (!File.Exists(entry.Executable)) throw new FileNotFoundException("Executable not found.", entry.Executable);
                    var start = new ProcessStartInfo(entry.Executable, entry.Arguments)
                    {
                        UseShellExecute = false,
                        RedirectStandardError = true,
                        WorkingDirectory = Path.GetDirectoryName(entry.Executable)!
                    };
                    CompanionRouting.Apply(entry, start, Selection);
                    var started = Process.Start(start) ?? throw new InvalidOperationException("The application did not start.");
                    Diagnostics.Observe(entry, started);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
            {
                Diagnostics.Record(entry, "control-failed", failure.ToString());
                throw;
            }
            finally { processes.ForEach(p => p.Dispose()); }
            return Status(entry);
    }

    internal async Task<bool> BringToFrontAsync(string id)
    {
        if (id == WslAirgetlam.Id && settings.Airgetlam is not null)
        {
            Process.Start(new ProcessStartInfo(WslAirgetlam.Viewer) { UseShellExecute = true })?.Dispose();
            return true;
        }
        var entry = Entries().FirstOrDefault(app => app.Id == id)
            ?? throw new InvalidOperationException("Application not found.");
        var (processes, error) = FindProcesses(entry);
        try
        {
            if (error is not null) throw new InvalidOperationException(error);
            if (processes.Count == 0) throw new InvalidOperationException($"{entry.Name} is no longer running.");
            if (processes.Count > 1) throw new InvalidOperationException($"{entry.Name} has multiple running instances.");
            var process = processes[0];
            var window = FindMainWindow(process, entry.Name);
            if (window == 0) throw new InvalidOperationException($"{entry.Name} has no restorable window.");
            if (GetProp(window, "Root50199.Companion.MainWindow") != 0 && restoreMessage != 0)
            {
                AllowSetForegroundWindow((uint)process.Id);
                if (PostMessage(window, restoreMessage, 0, 0) && await WaitForRestore(window))
                    return IsForeground(process) || SetForegroundWindow(window);
            }
            var exeName = Path.GetFileNameWithoutExtension(entry.Executable);
            if (exeName is "TuanTimer" or "Looted" or "MabiStonks")
            {
                const uint eventModifyState = 0x0002;
                using var activation = OpenEvent(eventModifyState, false, $@"Global\Root50199.Companion.{exeName}.Activate");
                if (!activation.IsInvalid)
                {
                    AllowSetForegroundWindow((uint)process.Id);
                    if (SetEvent(activation) && await WaitForRestore(window))
                        return IsForeground(process) || SetForegroundWindow(window);
                }
            }
            if (IsIconic(window)) ShowWindowAsync(window, 9);
            else if (!IsWindowVisible(window)) ShowWindowAsync(window, 5);
            if (!await WaitForRestore(window))
                throw new InvalidOperationException($"{entry.Name}'s window did not restore.");
            return IsForeground(process) || SetForegroundWindow(window);
        }
        finally { processes.ForEach(process => process.Dispose()); }
    }

    private static async Task<bool> WaitForRestore(nint window)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (IsWindowVisible(window) && !IsIconic(window)) return true;
            await Task.Delay(50);
        }
        return IsWindowVisible(window) && !IsIconic(window);
    }

    private static bool IsForeground(Process process)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        return pid == process.Id;
    }

    private static (List<Process>, string?) FindProcesses(AppEntry entry)
    {
        var found = new List<Process>();
        string? error = null;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(entry.Executable)))
        {
            try
            {
                if (MatchesExecutable(process, entry.Executable))
                {
                    found.Add(process);
                    continue;
                }
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception ex)
            {
                error = $"Cannot verify {entry.Name} (PID {process.Id}, Windows error {ex.NativeErrorCode}). Close that copy or run both apps with the same permissions. {ex.Message}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { error = "Cannot compare a process's executable path: " + ex.Message; }
            finally { if (!found.Contains(process)) process.Dispose(); }
        }
        if (Path.GetFileNameWithoutExtension(entry.Executable).Equals("MabiCharacterSimulator",
            StringComparison.OrdinalIgnoreCase) && found.Count > 1)
        {
            // Electron starts its renderer and GPU subprocesses from the same executable.
            var browser = found.OrderBy(process => process.Id).FirstOrDefault(process => process.MainWindowHandle != 0);
            if (browser != null)
            {
                foreach (var process in found.Where(process => process != browser)) process.Dispose();
                return ([browser], null);
            }
        }
        return (found, found.Count > 0 ? null : error);
    }

    internal static bool MatchesExecutable(Process process, string executable)
    {
        string path;
        try { path = ProcessImagePath(process); }
        catch (Win32Exception ex)
        {
            // Windows may still enumerate a process during teardown.
            if (process.HasExited) return false;
            if (ex.NativeErrorCode != 31) throw;
            var modulePath = process.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(modulePath)) throw;
            path = modulePath;
        }
        return SameFile(path, executable) && !process.HasExited;
    }

    private static string ProcessImagePath(Process process)
    {
        const uint queryLimitedInformation = 0x1000;
        using var handle = OpenProcess(queryLimitedInformation, false, (uint)process.Id);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var path = new StringBuilder(32768);
        uint length = (uint)path.Capacity;
        if (!QueryFullProcessImageName(handle, 0, path, ref length))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return path.ToString();
    }

    private static bool SameFile(string first, string second)
    {
        if (Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase)) return true;
        using var a = File.Open(first, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var b = File.Open(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (!GetFileInformationByHandle(a.SafeFileHandle, out var firstInfo) ||
            !GetFileInformationByHandle(b.SafeFileHandle, out var secondInfo))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return firstInfo.VolumeSerialNumber == secondInfo.VolumeSerialNumber &&
            firstInfo.FileIndexHigh == secondInfo.FileIndexHigh && firstInfo.FileIndexLow == secondInfo.FileIndexLow;
    }

    private static bool RequestClose(Process process, string applicationName)
    {
        if (process.HasExited) return true;
        var window = FindMainWindow(process, applicationName);
        return window != 0 && PostMessage(window, 0x0010, 0, 0);
    }

    private static nint FindMainWindow(Process process, string applicationName)
    {
        var candidates = new List<nint>();
        var named = new List<nint>();
        string normalizedName = Normalize(applicationName);
        nint registeredWindow = 0;
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == process.Id && GetProp(handle, "Root50199.Companion.MainWindow") != 0)
            {
                registeredWindow = handle;
                return false;
            }
            if (pid != process.Id) return true;
            int length = GetWindowTextLength(handle);
            if (length <= 0) return true;
            var title = new StringBuilder(length + 1);
            GetWindowText(handle, title, title.Capacity);
            if (Normalize(title.ToString()) == normalizedName) named.Add(handle);
            else if (GetWindow(handle, 4) == 0 && (GetWindowLong(handle, -16) & 0x00C80000) == 0x00C80000)
                candidates.Add(handle);
            return true;
        }, 0);
        if (registeredWindow != 0) return registeredWindow;
        if (named.Count > 1 || named.Count == 0 && candidates.Count > 1)
            throw new InvalidOperationException("The application has multiple possible main windows.");
        return named.Count == 1 ? named[0] : candidates.Count == 1 ? candidates[0] : 0;
    }

    private static string Normalize(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private delegate bool EnumWindowsProc(nint window, nint parameter);
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeWaitHandle OpenEvent(uint access, bool inheritHandle, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetEvent(SafeWaitHandle handle);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint window, int command);
    private static readonly uint restoreMessage = RegisterWindowMessage("Root50199.Companion.RestoreWindow");
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint GetProp(nint window, string name);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
