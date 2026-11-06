using System;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using LEDSwitch.Core;

namespace LEDSwitch.Platform;

internal static class InstalledProcess
{
    internal interface IProcess : IDisposable
    {
        int Id { get; }
        int SessionId { get; }
        string? ExecutablePath { get; }
    }

    private sealed class ProcessHandle : IProcess
    {
        private readonly Process process;
        public ProcessHandle(Process process) => this.process = process;
        public int Id => process.Id;
        public int SessionId => process.SessionId;
        public string? ExecutablePath => process.MainModule?.FileName;
        public void Dispose() => process.Dispose();
    }

    public static bool QuitAndWait(string exePath, TimeSpan timeout, ILog log)
    {
        using var self = Process.GetCurrentProcess();
        var unreadable = new HashSet<int>();
        return WaitForExit(() => IsRunning(exePath, self.Id, self.SessionId,
            () => Process.GetProcessesByName("LEDSwitch").Select(p => (IProcess)new ProcessHandle(p)).ToArray(), log, unreadable),
            () => SingleInstance.Signal(InstanceSignal.Quit), timeout, new SystemClock());
    }

    internal static bool IsRunning(string exePath, int selfId, int sessionId,
        Func<IReadOnlyList<IProcess>> enumerate, ILog log, ISet<int> unreadable)
    {
        void WarnUnreadable(int id)
        {
            if (unreadable.Add(id))
                try { log.Info("installed-process-unreadable · " + id); } catch (Exception) { }
        }
        var processes = enumerate();
        try
        {
            foreach (var process in processes)
            {
                if (process.Id == selfId) continue;
                try
                {
                    if (process.SessionId != sessionId) continue;
                    var path = process.ExecutablePath;
                    if (path == null) WarnUnreadable(process.Id);
                    else if (string.Equals(path, exePath, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (InvalidOperationException) { /* Exited between the two queries. */ }
                catch (Exception error) when (error is Win32Exception or UnauthorizedAccessException)
                {
                    // A service or elevated process is not our per-session install.
                    // Report each inaccessible PID once across the whole wait.
                    WarnUnreadable(process.Id);
                }
            }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal static bool WaitForExit(Func<bool> isRunning, Action quit, TimeSpan timeout, IClock clock)
    {
        var deadline = clock.Now + timeout;
        while (isRunning())
        {
            if (clock.Now >= deadline) return false;
            quit(); clock.Sleep(TimeSpan.FromMilliseconds(100));
        }
        return true;
    }
}
