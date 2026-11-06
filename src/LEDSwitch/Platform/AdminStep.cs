using System;
using System.IO;

namespace LEDSwitch.Platform;

public static class AdminExit
{
    public const int Ok = 0;
    public const int NotAllowed = 3;
    public const int Copy = 10;
    public const int PawnIoInstall = 11;
    public const int PawnIoMissing = 12;
    public const int ServiceTask = 13;
    public const int ServiceStart = 14;
    public const int TaskDelete = 20;
    public const int FolderDelete = 21;
    public static int For(string? step) => step switch
    {
        "copy" => Copy,
        "pawnio-install" => PawnIoInstall,
        "pawnio-missing" => PawnIoMissing,
        "service-task" => ServiceTask,
        "service-start" => ServiceStart,
        _ => 1
    };
}

public sealed record AdminStepResult(bool Ok, string? FailedStep)
{
    public int ExitCode => Ok ? AdminExit.Ok : AdminExit.For(FailedStep);
}

public sealed class AdminStep
{
    public const string ServiceTaskName = "LED Switch Service";
    private readonly IFileSystem files;
    private readonly ITaskScheduler tasks;
    private readonly IPawnIo pawnIo;
    private readonly ILog log;
    private readonly bool pawnIoBundled;

    public AdminStep(IFileSystem fs, ITaskScheduler ts, IPawnIo pawnIo, ILog log, bool pawnIoBundled)
    {
        files = fs; tasks = ts; this.pawnIo = pawnIo; this.log = log; this.pawnIoBundled = pawnIoBundled;
    }

    public static string SetupPath(string sourceAppDir) => Path.Combine(sourceAppDir, "PawnIO", "PawnIO_setup.exe");

    public AdminStepResult Run(string sourceAppDir, string userStatePath, bool dryRun)
    {
        if (dryRun) log.Info("admin-step · dry-run");
        var destination = AppPaths.ProgramFilesDir;
        var copied = false;
        var registered = false;
        log.Info("admin-step · copy · " + sourceAppDir + " · " + destination);
        if (!dryRun)
        {
            copied = true;
            try { files.CopyProduct(sourceAppDir, destination); }
            catch (Exception error) { return Fail("copy", error, copied, registered, destination); }
        }

        if (!pawnIo.IsInstalled())
        {
            if (!pawnIoBundled)
            {
                log.Info("admin-step · pawnio-missing");
                return Fail("pawnio-missing", null, copied, registered, destination);
            }
            var setup = SetupPath(sourceAppDir);
            log.Info("admin-step · pawnio-install · " + setup + " · " + PawnIoInstaller.SilentArguments);
            if (!dryRun && !pawnIo.Install(setup)) return Fail("pawnio-install", null, copied, registered, destination);
        }
        else log.Info("admin-step · pawnio-skip");

        var exe = Path.Combine(destination, "LEDSwitch.exe");
        log.Info("admin-step · service-task · " + exe + " · " + userStatePath);
        if (!dryRun)
        {
            try { tasks.Register(ServiceTaskName, TaskXml.ServiceTask(exe, userStatePath)); registered = true; }
            catch (Exception error) { return Fail("service-task", error, copied, registered, destination); }
        }
        log.Info("admin-step · service-start · " + ServiceTaskName);
        if (!dryRun)
        {
            try { tasks.Run(ServiceTaskName); }
            catch (Exception error) { return Fail("service-start", error, copied, registered, destination); }
        }
        log.Info("admin-step · done");
        return new AdminStepResult(true, null);
    }

    private AdminStepResult Fail(string step, Exception? error, bool copied, bool registered, string destination)
    {
        log.Info("admin-step · failed · " + step + (error == null ? "" : " · " + error.GetType().Name));
        if (registered)
        {
            log.Info("admin-step · rollback · task");
            try { tasks.Delete(ServiceTaskName); }
            catch (Exception rollback) { log.Info("admin-step · rollback-failed · task · " + rollback.GetType().Name); }
        }
        if (copied)
        {
            log.Info("admin-step · rollback · copy");
            try { files.DeleteDirectory(destination); }
            catch (Exception rollback) { log.Info("admin-step · rollback-failed · copy · " + rollback.GetType().Name); }
        }
        return new AdminStepResult(false, step);
    }
}
