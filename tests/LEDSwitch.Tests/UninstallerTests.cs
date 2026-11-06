using System;
using System.Collections.Generic;
using System.IO;
using LEDSwitch.Platform;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class UninstallerTests
{
    private sealed class Log : ILog { public void Info(string s) { } }
    private sealed class Elevation : IElevation
    {
        public ElevationResult Result; public int ExitCode = 1; public readonly List<(string Exe, string Args)> Calls = new();
        public ElevationOutcome Run(string exe, string args)
        {
            Calls.Add((exe, args));
            return new ElevationOutcome(Result, Result == ElevationResult.Succeeded ? 0 : ExitCode);
        }
    }
    [Fact]
    public void Uninstall_acknowledges_before_scheduling_removal_and_exit()
    {
        var actions = new List<string>(); var ts = new FakeTaskScheduler(); ts.Tasks["LED Switch"] = "user";
        var uninstall = new Uninstaller(ts, new Elevation(), new Log(), _ => actions.Add("schedule"),
            () => actions.Add("stop"), () => { Assert.Empty(ts.Tasks); actions.Add("acknowledge"); });
        Assert.Equal(UninstallOutcome.Done, uninstall.Run(new AppState(), AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")));
        actions.Add("exit");
        Assert.Equal(new[] { "stop", "acknowledge", "schedule", "exit" }, actions);
    }
    [Fact]
    public void Uninstall_without_admin_step_skips_elevation()
    {
        var ts = new FakeTaskScheduler(); ts.Tasks["LED Switch"] = "user"; var elevation = new Elevation(); var closed = false; var scheduled = false;
        var uninstall = new Uninstaller(ts, elevation, new Log(), _ => { Assert.True(closed); Assert.Empty(ts.Tasks); scheduled = true; }, () => closed = true);
        Assert.Equal(UninstallOutcome.Done, uninstall.Run(new AppState(), AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")));
        Assert.Empty(elevation.Calls); Assert.True(scheduled);
    }
    [Theory]
    [InlineData(ElevationResult.Declined)] [InlineData(ElevationResult.Failed)]
    public void Uninstall_with_admin_step_stops_if_declined(ElevationResult outcome)
    {
        var ts = new FakeTaskScheduler(); ts.Tasks["LED Switch"] = "user"; var elevation = new Elevation { Result = outcome };
        var uninstall = new Uninstaller(ts, elevation, new Log(), _ => Assert.Fail("Must not delete"), () => Assert.Fail("Must not stop server"));
        Assert.Equal(UninstallOutcome.Cancelled, uninstall.Run(new AppState { AdminStep = AdminStepState.Done }, AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")));
        Assert.Single(ts.Tasks); Assert.Empty(ts.Calls); Assert.Equal("--uninstall-admin", Assert.Single(elevation.Calls).Args);
    }
    [Fact]
    public void Uninstall_calls_admin_uninstall_when_program_files_install_exists()
    {
        var ts = new FakeTaskScheduler(); ts.Tasks["LED Switch"] = "user"; var elevation = new Elevation();
        var uninstall = new Uninstaller(ts, elevation, new Log(), _ => { }, () => { });
        Assert.Equal(UninstallOutcome.Done, uninstall.Run(new AppState(), AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"), true));
        Assert.Equal("--uninstall-admin", Assert.Single(elevation.Calls).Args);
        Assert.Contains(ts.Calls, call => call == "delete:LED Switch");
    }
    [Fact]
    public void Uninstall_stops_when_admin_uninstall_fails()
    {
        var lines = new List<string>();
        var ts = new FakeTaskScheduler();
        ts.Tasks["LED Switch"] = "user";
        var elevation = new Elevation { Result = ElevationResult.Failed, ExitCode = AdminExit.TaskDelete };
        var scheduled = false;
        var uninstall = new Uninstaller(ts, elevation, new ListLog(lines), _ => scheduled = true, () => Assert.Fail("Must not stop"));
        Assert.Equal(UninstallOutcome.Cancelled, uninstall.Run(new AppState { AdminStep = AdminStepState.Done },
            AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")));
        Assert.False(scheduled);
        Assert.Contains(ts.Tasks, pair => pair.Key == "LED Switch");
        Assert.Contains(lines, line => line.Contains("uninstall-admin · exit 20"));
    }

    private sealed class ListLog : ILog { private readonly List<string> lines; public ListLog(List<string> lines) => this.lines = lines; public void Info(string message) => lines.Add(message); }
    [Fact]
    public void Uninstall_schedules_exact_folder_delete_command()
    {
        string? command = null;
        var uninstall = new Uninstaller(new FakeTaskScheduler(), new Elevation(), new Log(), c => command = c);
        uninstall.Run(new AppState(), AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"));
        Assert.Equal("cmd.exe /d /v:off /c \"ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + AppPaths.InstallDir + "\"\"", command);
    }
    [Fact]
    public void Uninstall_rejects_an_unrelated_folder_before_any_effect()
    {
        var ts = new FakeTaskScheduler(); ts.Tasks["LED Switch"] = "user"; var elevation = new Elevation();
        var uninstall = new Uninstaller(ts, elevation, new Log(), _ => Assert.Fail("Must not delete"));
        Assert.Equal(UninstallOutcome.Cancelled, uninstall.Run(new AppState { AdminStep = AdminStepState.Done }, Path.GetTempPath(), "other.exe"));
        Assert.Empty(ts.Calls); Assert.Empty(elevation.Calls);
    }
}
