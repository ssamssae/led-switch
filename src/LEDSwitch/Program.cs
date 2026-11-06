using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using LEDSwitch.Apply;
using LEDSwitch.Cli;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.Service;
using LEDSwitch.State;
using LEDSwitch.UI;

namespace LEDSwitch;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = ProgramArgs.Parse(args);
        if (options.Mode == ProgramMode.RenderScreens)
        {
            try
            {
                ScreenRenderer.RenderAll(Path.Combine(options.OutDir!, "ko"), new CultureInfo("ko-KR"));
                ScreenRenderer.RenderAll(Path.Combine(options.OutDir!, "en"), new CultureInfo("en-US"));
                return 0;
            }
            catch (Exception error)
            {
                try { new FileLog(AppPaths.LogFile).Info("render-error · " + error.GetType().Name); }
                catch (Exception) { }
                return 2;
            }
        }
        if (options.Mode is ProgramMode.Ui or ProgramMode.Startup) return RunUi(options.Mode);
        if (options.Mode == ProgramMode.Service) return RunService(options);
        if (options.Mode == ProgramMode.AdminStep) return RunAdminStep(options);
        if (options.Mode == ProgramMode.UninstallAdmin) return RunUninstallAdmin();
        if (options.Mode is not (ProgramMode.CliOff or ProgramMode.CliOn)) return 3;
        ILog? log = null;
        try
        {
            var appDir = AppContext.BaseDirectory;
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LEDSwitch");
            var clock = new SystemClock();
            log = new FileLog(Path.Combine(dataDir, "led-switch.log"));
            var launch = new OpenRgbLaunch(Path.Combine(appDir, "OpenRGB", "OpenRGB.exe"), AppPaths.OpenRgbConfigDir);
            var env = new CliEnvironment(appDir, new StateStore(Path.Combine(dataDir, "state.json"), clock),
                () => new OwnServerHost(launch, log, clock, TimeSpan.FromSeconds(90)),
                () => LegacyTaskPresent(log), log, clock);
            return CliRunner.Run(options.Mode, env);
        }
        catch (Exception error)
        {
            try { log?.Info("cli-error · " + error.GetType().Name); }
            catch (Exception) { /* A logging failure must not turn a CLI error into a CLR crash. */ }
            return 2;
        }
    }

    private static int RunUi(ProgramMode mode)
    {
        var text = Strings.For(CultureInfo.CurrentUICulture);
        var log = new FileLog(AppPaths.LogFile);
        try
        {
            var appDir = AppContext.BaseDirectory;
            var fs = new FileSystem();
            // Integration checks use a unique task name without touching an existing
            // installation's task. Normal launches retain the product task name.
            var testTask = Environment.GetEnvironmentVariable("LEDSWITCH_TEST_TASK_NAME");
            if (testTask != null && (!testTask.StartsWith("LED Switch Test ", StringComparison.Ordinal) || testTask.Length > 200))
                throw new ArgumentException("Invalid test task name.");
            var tasks = new Schtasks(testTask ?? "LED Switch");
            var check = CheckStartup(mode, appDir, log, message => MessageBox.Show(message, text["app.name"]));
            if (check.HasValue) return check.Value;
            if (mode == ProgramMode.Ui)
            {
                using var identity = WindowsIdentity.GetCurrent();
                var installed = new SelfInstaller(fs, tasks, log, timeout => QuitInstalledAndWait(timeout, log))
                    .EnsureInstalled(appDir, identity.User!.Value);
                if (installed == InstallOutcome.Failed)
                { MessageBox.Show(text["startup.installFailed"], text["app.name"]); return 2; }
                if (installed == InstallOutcome.Installed)
                {
                    using var launched = Process.Start(new ProcessStartInfo(Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"))
                    { UseShellExecute = false, WorkingDirectory = AppPaths.InstallDir });
                    return launched == null ? 2 : 0;
                }
            }
            using var instance = SingleInstance.TryAcquire();
            if (instance == null)
                return SingleInstance.Signal(mode == ProgramMode.Ui ? InstanceSignal.Activate : InstanceSignal.Reapply) ? 0 : 2;

            System.Windows.Forms.Application.EnableVisualStyles();
            var app = new App(); app.InitializeComponent();
            var clock = new SystemClock();
            TrayIcon? tray = null;
            void Dispatch(Action action)
            {
                if (app.Dispatcher.HasShutdownStarted) return;
                if (app.Dispatcher.CheckAccess()) action();
                else app.Dispatcher.BeginInvoke(action);
            }
            var launch = new OpenRgbLaunch(AppPaths.OpenRgbExeIn(appDir), AppPaths.OpenRgbConfigDir);
            using var controller = new AppController(new StateStore(AppPaths.StateFile, clock),
                state => state.AdminStep == AdminStepState.Done
                    ? new ExistingServerHost("127.0.0.1", 26742, log, clock, TimeSpan.FromSeconds(60))
                    : new OwnServerHost(launch, log, clock, TimeSpan.FromSeconds(90)),
                tasks, new RunasElevation(), log, clock,
                message => UserDialogs.ConfirmRemoval(text, message),
                message => Dispatch(() => tray?.Notify(message)), RunHidden, Dispatch,
                message => UserDialogs.Acknowledge(text, message),
                confirmAdmin: message => UserDialogs.ConfirmAdmin(text, message),
                programFilesInstalled: () => File.Exists(AppPaths.ProgramFilesExe));
            using var main = new MainViewModel(controller, text);
            using var scan = controller.State.FirstRunDone ? null : new ScanViewModel(controller, text);
            var window = new MainWindow(main, scan);
            var exiting = false;
            void Exit()
            {
                if (exiting) return; exiting = true;
                try { controller.Dispose(); }
                finally { tray?.Dispose(); window.CloseForExit(); app.Shutdown(); }
            }
            using (tray = new TrayIcon(controller, main, text, window.Open, Exit))
            {
                controller.ExitRequested += Exit;
                instance.Received += signal => Dispatch(() =>
                {
                    if (exiting) return;
                    if (signal == InstanceSignal.Quit) Exit();
                    else if (signal == InstanceSignal.Activate) window.Open();
                    else controller.StartUp(ApplyReason.Wake);
                });
                app.DispatcherUnhandledException += (_, e) =>
                {
                    try { log.Info("ui-error · " + e.Exception.GetType().Name); } catch (Exception) { }
                    e.Handled = true; Exit();
                };
                if (mode == ProgramMode.Ui) window.Open();
                log.Info("app-start · " + mode);
                StartController(controller);
                try { return app.Run(); }
                finally { controller.Dispose(); if (!exiting) window.CloseForExit(); }
            }
        }
        catch (Exception error)
        {
            try { log.Info("ui-start-error · " + error.GetType().Name); }
            catch (Exception) { }
            return 2;
        }
    }

    internal static void StartController(AppController controller) => controller.StartUp(ApplyReason.Startup);

    internal static int? CheckStartup(ProgramMode mode, string appDir, ILog log, Action<string> showDialog)
    {
        if (StartupChecks.Check(appDir) == null) return null;
        try { log.Info("startup-error · not-unzipped"); } catch (Exception) { }
        if (mode == ProgramMode.Ui) showDialog(Strings.For(CultureInfo.CurrentUICulture)["startup.notUnzipped"]);
        return 4;
    }

    internal static int RunService(ProgramArgs options, Func<bool>? isSystem = null, ILog? log = null)
    {
        if (!(isSystem ?? ProcessIdentity.IsSystem)())
        {
            Note(log, "service-refused · not-system");
            return AdminExit.NotAllowed;
        }
        var serviceLog = log ?? new FileLog(AppPaths.ServiceLogFile);
        try
        {
            var clock = new SystemClock();
            var launch = new OpenRgbLaunch(AppPaths.OpenRgbExeIn(AppPaths.ProgramFilesDir), AppPaths.ServiceOpenRgbConfigDir);
            using var signals = new ServiceSignals();
            var store = new StateStore(options.StatePath!, clock);
            AppState Read()
            {
                if (store.TryReadOnly(out var state, out var problem)) return state;
                serviceLog.Info("state-error · " + problem);
                throw new InvalidOperationException(problem);
            }
            return new ServiceMode(
                () => new OwnServerHost(launch, serviceLog, clock, TimeSpan.FromSeconds(90)),
                Read, serviceLog, clock, signals,
                () => OpenRgbConfigCleaner.Clear(AppPaths.ServiceOpenRgbConfigDir)).Run(CancellationToken.None);
        }
        catch (Exception error)
        {
            try { serviceLog.Info("service-error · " + error.GetType().Name); }
            catch (Exception) { }
            return 2;
        }
    }

    internal static int RunUninstallAdmin(Func<bool>? isAdministrator = null, ILog? log = null)
    {
        if (!(isAdministrator ?? ProcessIdentity.IsAdministrator)())
        {
            Note(log, "uninstall-admin-refused · not-administrator");
            return AdminExit.NotAllowed;
        }
        try
        {
            return new AdminUninstall(new Schtasks(), new FileSystem(), new ServiceSignals(), log ?? new NullLog(), AdminUninstall.KillProcessesUnder).Run();
        }
        catch (Exception error)
        {
            Note(log, "admin-uninstall-error · " + error.GetType().Name);
            return 1;
        }
    }

    internal static int RunAdminStep(ProgramArgs options, Func<bool>? isAdministrator = null, ILog? log = null,
        IFileSystem? files = null, ITaskScheduler? tasks = null, IPawnIo? pawn = null)
    {
        var administrator = (isAdministrator ?? ProcessIdentity.IsAdministrator)();
        if (!options.DryRun && !administrator)
        {
            Note(log, "admin-step-refused · not-administrator");
            return AdminExit.NotAllowed;
        }
        var buffer = new MemoryLog();
        var stepLog = log ?? buffer;
        try
        {
            var source = AppContext.BaseDirectory;
            var bundled = File.Exists(AdminStep.SetupPath(source));
            var result = new AdminStep(files ?? new FileSystem(), tasks ?? new Schtasks(), pawn ?? new PawnIoInstaller(), stepLog, bundled)
                .Run(source, options.StatePath!, options.DryRun);
            if (log == null && result.Ok)
                buffer.Flush(new FileLog(options.DryRun ? AppPaths.LogFile : AppPaths.AdminStepLogFile));
            return result.ExitCode;
        }
        catch (Exception error)
        {
            try { stepLog.Info("admin-step-error · " + error.GetType().Name); }
            catch (Exception) { }
            return 1;
        }
    }

    private sealed class MemoryLog : ILog
    {
        private readonly List<string> lines = new();
        public void Info(string message) => lines.Add(message);
        public void Flush(ILog target) { foreach (var line in lines) target.Info(line); }
    }

    private static void RunHidden(string command)
    {
        const string prefix = "cmd.exe ";
        if (!command.StartsWith(prefix, StringComparison.Ordinal)) throw new ArgumentException("Unexpected removal command.");
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), command.Substring(prefix.Length))
        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        if (process == null) throw new IOException("Could not schedule removal.");
    }

    private static void Note(ILog? log, string message)
    {
        try { (log ?? new FileLog(AppPaths.LogFile)).Info(message); }
        catch (Exception) { }
    }

    private sealed class NullLog : ILog { public void Info(string message) { } }

    private static bool QuitInstalledAndWait(TimeSpan timeout, ILog log) =>
        InstalledProcess.QuitAndWait(Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"), timeout, log);

    private static bool LegacyTaskPresent(ILog log)
    {
        try
        {
            using var query = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe"),
                Arguments = "/Query /TN \"LED Off (OpenRGB)\"", UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            if (query == null) return true;
            query.BeginOutputReadLine(); query.BeginErrorReadLine();
            if (!query.WaitForExit(5000))
            {
                query.Kill(); query.WaitForExit();
                log.Info("legacy-task-query-timeout");
                return true;
            }
            return query.ExitCode == 0;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            log.Info("legacy-task-query-failed");
            return true;
        }
    }
}
