using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using LEDSwitch.Service;

namespace LEDSwitch.Platform;

public sealed class AdminUninstall
{
    private readonly ITaskScheduler tasks;
    private readonly IFileSystem files;
    private readonly IServiceSignals signals;
    private readonly ILog log;
    private readonly Action<string> killProcessesUnder;
    private readonly Action<TimeSpan> wait;

    public AdminUninstall(ITaskScheduler ts, IFileSystem fs, IServiceSignals signals, ILog log, Action<string> killProcessesUnder, Action<TimeSpan>? wait = null)
    {
        tasks = ts; files = fs; this.signals = signals; this.log = log;
        this.killProcessesUnder = killProcessesUnder; this.wait = wait ?? (delay => Thread.Sleep(delay));
    }

    public int Run()
    {
        try { signals.Signal(InstanceSignal.Quit); log.Info("admin-uninstall · quit"); }
        catch (Exception error) when (error is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        { log.Info("admin-uninstall · signal-denied · " + error.GetType().Name); }
        wait(TimeSpan.FromSeconds(10));
        killProcessesUnder(AppPaths.ProgramFilesDir);
        log.Info("admin-uninstall · processes");
        var code = 0;
        try
        {
            if (tasks.Exists(AdminStep.ServiceTaskName)) tasks.Delete(AdminStep.ServiceTaskName);
            log.Info("admin-uninstall · task");
        }
        catch (Exception error)
        {
            log.Info("admin-uninstall-error · task · " + error.GetType().Name);
            code = AdminExit.TaskDelete;
        }
        try
        {
            files.DeleteDirectory(AppPaths.ProgramFilesDir);
            log.Info("admin-uninstall · program-files");
        }
        catch (Exception error)
        {
            log.Info("admin-uninstall-error · program-files · " + error.GetType().Name);
            if (code == 0) code = AdminExit.FolderDelete;
        }
        if (code == 0) log.Info("admin-uninstall · done");
        return code;
    }

    public static void KillProcessesUnder(string directory)
    {
        var prefix = Path.GetFullPath(directory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var self = Process.GetCurrentProcess().Id;
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.Id == self) continue;
                string? path;
                try { path = process.MainModule?.FileName; }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                { continue; }
                if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            catch (Exception) { }
            finally { process.Dispose(); }
        }
    }
}
