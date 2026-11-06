using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using LEDSwitch.Platform;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class AdminStepTests
{
    private const string Source = @"C:\apps\LED Switch";
    private const string StatePath = @"C:\Users\a b\AppData\Local\LEDSwitch\state.json";
    private sealed class Log : ILog
    {
        public List<string> Lines { get; } = new();
        public void Info(string message) => Lines.Add(message);
    }
    private sealed class Pawn : IPawnIo
    {
        public bool Installed;
        public bool InstallOk = true;
        public List<string> Installs { get; } = new();
        public bool IsInstalled() => Installed;
        public bool Install(string setupExe) { Installs.Add(setupExe); return InstallOk; }
    }
    private static string[] Markers(IEnumerable<string> lines) => lines
        .Select(line => line.Split(new[] { " · " }, StringSplitOptions.None)[1])
        .ToArray();

    [Fact]
    public void AdminStep_copies_installs_pawnio_registers_and_runs_service()
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn(); var log = new Log();
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, false);
        Assert.True(result.Ok); Assert.Null(result.FailedStep);
        Assert.Equal((Source, AppPaths.ProgramFilesDir), Assert.Single(fs.Copies));
        Assert.Equal(Path.Combine(Source, "PawnIO", "PawnIO_setup.exe"), Assert.Single(pawn.Installs));
        Assert.Equal(new[] { "register:LED Switch Service", "run:LED Switch Service" }, tasks.Calls);
        var xml = XDocument.Parse(tasks.Tasks["LED Switch Service"]);
        var ns = (XNamespace)"http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("S-1-5-18", xml.Descendants(ns + "UserId").Single().Value);
        Assert.Equal("HighestAvailable", xml.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("PT30S", xml.Descendants(ns + "BootTrigger").Single().Element(ns + "Delay")!.Value);
        Assert.Equal("PT15S", xml.Descendants(ns + "EventTrigger").Single().Element(ns + "Delay")!.Value);
        Assert.Equal("5", xml.Descendants(ns + "Priority").Single().Value);
        Assert.Equal(Path.Combine(AppPaths.ProgramFilesDir, "LEDSwitch.exe"), xml.Descendants(ns + "Command").Single().Value);
        Assert.Contains("--service --state", xml.Descendants(ns + "Arguments").Single().Value);
        Assert.Contains(StatePath, xml.Descendants(ns + "Arguments").Single().Value);
        Assert.Contains("-install -silent", string.Join("\n", log.Lines));
        Assert.Equal(new[] { "copy", "pawnio-install", "service-task", "service-start", "done" }, Markers(log.Lines));
    }

    [Fact]
    public void AdminStep_skips_pawnio_when_installed()
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn { Installed = true }; var log = new Log();
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, false);
        Assert.True(result.Ok); Assert.Empty(pawn.Installs);
        Assert.Equal(new[] { "register:LED Switch Service", "run:LED Switch Service" }, tasks.Calls);
        Assert.Equal(new[] { "copy", "pawnio-skip", "service-task", "service-start", "done" }, Markers(log.Lines));
        Assert.Single(fs.Copies);
    }

    [Fact]
    public void AdminStep_reports_pawnio_missing_when_not_bundled()
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn(); var log = new Log();
        var result = new AdminStep(fs, tasks, pawn, log, false).Run(Source, StatePath, false);
        Assert.False(result.Ok); Assert.Equal("pawnio-missing", result.FailedStep);
        Assert.Single(fs.Copies); Assert.Empty(pawn.Installs); Assert.Empty(tasks.Calls);
        Assert.Equal(AppPaths.ProgramFilesDir, Assert.Single(fs.Deletes));
        Assert.Equal(new[] { "copy", "pawnio-missing", "failed", "rollback" }, Markers(log.Lines));
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("pawnio-install")]
    [InlineData("service-task")]
    [InlineData("service-start")]
    public void AdminStep_stops_at_first_failure(string step)
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn(); var log = new Log();
        if (step == "copy") fs.OnCopy = () => throw new IOException("disk full");
        if (step == "pawnio-install") pawn.InstallOk = false;
        if (step == "service-task") tasks.OnRegister = _ => throw new IOException("schtasks denied");
        if (step == "service-start") tasks.OnRun = _ => throw new IOException("schtasks run failed");
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, false);
        Assert.False(result.Ok); Assert.Equal(step, result.FailedStep);
        Assert.DoesNotContain("done", Markers(log.Lines));
        Assert.Equal(step == "copy" ? 0 : 1, pawn.Installs.Count);
        if (step is "copy" or "pawnio-install") Assert.Empty(tasks.Calls);
        else Assert.Contains(tasks.Calls, call => call.StartsWith("register:", StringComparison.Ordinal));
        if (step == "service-start") Assert.Contains(tasks.Calls, call => call.StartsWith("run:", StringComparison.Ordinal));
        else Assert.DoesNotContain(tasks.Calls, call => call.StartsWith("run:", StringComparison.Ordinal));
    }

    [Fact]
    public void AdminStep_dry_run_changes_nothing()
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn(); var log = new Log();
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, true);
        Assert.True(result.Ok); Assert.Null(result.FailedStep);
        Assert.Empty(fs.Copies); Assert.Empty(fs.Deletes); Assert.Empty(pawn.Installs); Assert.Empty(tasks.Calls);
        Assert.Equal("dry-run", Markers(log.Lines)[0]);
        Assert.Equal(new[] { "dry-run", "copy", "pawnio-install", "service-task", "service-start", "done" }, Markers(log.Lines));
        Assert.Contains("-install -silent", string.Join("\n", log.Lines));
    }

    [Fact]
    public void Admin_step_failure_rolls_back_task_and_copy()
    {
        var fs = new FakeFileSystem(); var tasks = new FakeTaskScheduler(); var pawn = new Pawn { Installed = true }; var log = new Log();
        tasks.OnRun = _ => throw new IOException("service did not start");
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, false);
        Assert.False(result.Ok); Assert.Equal("service-start", result.FailedStep);
        Assert.Equal(AdminExit.ServiceStart, result.ExitCode);
        Assert.Contains("register:LED Switch Service", tasks.Calls);
        Assert.Contains("delete:LED Switch Service", tasks.Calls);
        Assert.False(tasks.Exists("LED Switch Service"));
        Assert.Equal(AppPaths.ProgramFilesDir, Assert.Single(fs.Deletes));
        Assert.Contains("admin-step · rollback · task", log.Lines);
        Assert.Contains("admin-step · rollback · copy", log.Lines);
    }

    [Fact]
    public void Partial_copy_failure_rolls_back()
    {
        var fs = new FakeFileSystem();
        fs.OnCopy = () => throw new IOException("openrgb locked");
        var tasks = new FakeTaskScheduler();
        var pawn = new Pawn { Installed = true };
        var log = new Log();
        var result = new AdminStep(fs, tasks, pawn, log, true).Run(Source, StatePath, false);
        Assert.False(result.Ok);
        Assert.Equal("copy", result.FailedStep);
        Assert.Equal(AppPaths.ProgramFilesDir, Assert.Single(fs.Deletes));
        Assert.Empty(tasks.Calls);
    }

    [Fact]
    public void Failed_admin_step_leaves_no_program_files_log()
    {
        var before = File.Exists(AppPaths.AdminStepLogFile);
        var fs = new FakeFileSystem();
        fs.OnCopy = () => throw new IOException("partial");
        var log = new Log();
        var code = Program.RunAdminStep(new ProgramArgs(ProgramMode.AdminStep, Path.Combine(Path.GetTempPath(), "led-unused-state.json"), null, false),
            () => true, log, fs, new FakeTaskScheduler(), new Pawn { Installed = true });
        Assert.Equal(AdminExit.Copy, code);
        Assert.Contains(log.Lines, line => line.Contains("admin-step · failed · copy"));
        Assert.Equal(before, File.Exists(AppPaths.AdminStepLogFile));
        Assert.Equal(AppPaths.ProgramFilesDir, Assert.Single(fs.Deletes));
    }
}
