using System;
using System.ComponentModel;
using System.IO;
using LEDSwitch.Core;

namespace LEDSwitch.Platform;

public enum InstallOutcome { AlreadyInstalled, Installed, Failed }

public sealed class SelfInstaller
{
    private readonly IFileSystem fs;
    private readonly ITaskScheduler ts;
    private readonly ILog log;
    private readonly Func<TimeSpan, bool> quitRunningInstalledAndWait;
    private readonly IClock clock;
    public SelfInstaller(IFileSystem fs, ITaskScheduler ts, ILog log, Func<TimeSpan, bool> quitRunningInstalledAndWait, IClock? clock = null)
    { this.fs = fs; this.ts = ts; this.log = log; this.quitRunningInstalledAndWait = quitRunningInstalledAndWait; this.clock = clock ?? new SystemClock(); }
    public InstallOutcome EnsureInstalled(string currentAppDir, string userId)
    {
        try
        {
            var same = Path.GetFullPath(currentAppDir).TrimEnd('\\', '/').Equals(AppPaths.InstallDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            if (!same)
            {
                if (!quitRunningInstalledAndWait(TimeSpan.FromSeconds(10)))
                { log.Info("install-error · running-copy-did-not-quit"); return InstallOutcome.Failed; }
                for (var retry = 0; ; retry++)
                {
                    try { fs.CopyDirectory(currentAppDir, AppPaths.InstallDir); break; }
                    catch (IOException error) when (retry < 6 && (error.HResult & 0xFFFF) is 32 or 33)
                    { clock.Sleep(TimeSpan.FromMilliseconds(500)); }
                }
            }
            if (!same || !ts.Exists("LED Switch"))
                ts.Register("LED Switch", TaskXml.UserTask(userId, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")));
            return same ? InstallOutcome.AlreadyInstalled : InstallOutcome.Installed;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or TimeoutException)
        { log.Info("install-error · " + error.GetType().Name); return InstallOutcome.Failed; }
    }
}
