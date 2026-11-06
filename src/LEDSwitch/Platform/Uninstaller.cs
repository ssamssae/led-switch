using System;
using System.IO;
using LEDSwitch.State;

namespace LEDSwitch.Platform;

public enum UninstallOutcome { Done, Cancelled }

public sealed class Uninstaller
{
    private readonly ITaskScheduler tasks;
    private readonly IElevation elevation;
    private readonly ILog log;
    private readonly Action<string> runHidden;
    private readonly Action stopServer;
    private readonly Action acknowledgeRemoval;
    public Uninstaller(ITaskScheduler ts, IElevation elevation, ILog log, Action<string> runHidden, Action? stopServer = null, Action? acknowledgeRemoval = null)
    { tasks = ts; this.elevation = elevation; this.log = log; this.runHidden = runHidden; this.stopServer = stopServer ?? (() => { }); this.acknowledgeRemoval = acknowledgeRemoval ?? (() => { }); }
    public UninstallOutcome Run(AppState state, string installDir, string exePath, bool programFilesInstalled = false)
    {
        try
        {
            var folder = Path.GetFullPath(installDir).TrimEnd('\\', '/');
            // This command may remove only this user's installation. Reject shell expansion
            // characters before elevation, task deletion, or closing the running app.
            if (!folder.Equals(AppPaths.InstallDir, StringComparison.OrdinalIgnoreCase)
                || !Path.GetFullPath(exePath).Equals(Path.Combine(folder, "LEDSwitch.exe"), StringComparison.OrdinalIgnoreCase)
                || folder.IndexOfAny(new[] { '%', '!', '"', '\r', '\n' }) >= 0)
                return UninstallOutcome.Cancelled;
            if (state.AdminStep == AdminStepState.Done || programFilesInstalled)
            {
                var elevated = elevation.Run(exePath, "--uninstall-admin");
                log.Info("uninstall-admin · exit " + elevated.ExitCode);
                if (elevated.Result != ElevationResult.Succeeded) return UninstallOutcome.Cancelled;
            }
            if (tasks.Exists("LED Switch")) tasks.Delete("LED Switch");
            stopServer();
            // The modal acknowledgement keeps the tray visible. Start deferred
            // deletion only after it closes, so an open dialog cannot hold the exe.
            acknowledgeRemoval();
            runHidden("cmd.exe /d /v:off /c \"ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + folder + "\"\"");
            log.Info("uninstall · removal-scheduled");
            return UninstallOutcome.Done;
        }
        catch (Exception error)
        { log.Info("uninstall-error · " + error.GetType().Name); return UninstallOutcome.Cancelled; }
    }
}
