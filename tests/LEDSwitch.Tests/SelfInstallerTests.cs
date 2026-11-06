using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using LEDSwitch.Platform;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class SelfInstallerTests
{
    private sealed class Log : ILog
    {
        public readonly List<string> Lines = new();
        public void Info(string message) => Lines.Add(message);
    }
    private sealed class FakeProcess : InstalledProcess.IProcess
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public Func<string?> ReadPath = () => null;
        public string? ExecutablePath => ReadPath();
        public bool Disposed;
        public void Dispose() => Disposed = true;
    }
    [Fact]
    public void Installed_process_check_skips_other_sessions_and_unreadable_processes()
    {
        const string installed = @"C:\user\LEDSwitch.exe";
        var log = new Log(); var unreadable = new HashSet<int>();
        var otherSession = new FakeProcess { Id = 2, SessionId = 0, ReadPath = () => throw new Exception("Must not read another session's path.") };
        var denied = new FakeProcess { Id = 3, SessionId = 1, ReadPath = () => throw new Win32Exception(5) };
        var self = new FakeProcess { Id = 1, SessionId = 1, ReadPath = () => installed };
        var different = new FakeProcess { Id = 4, SessionId = 1, ReadPath = () => @"C:\download\LEDSwitch.exe" };
        var match = new FakeProcess { Id = 5, SessionId = 1, ReadPath = () => installed.ToUpperInvariant() };
        bool Running(params FakeProcess[] processes) => InstalledProcess.IsRunning(installed, 1, 1, () => processes, log, unreadable);
        Assert.False(Running(otherSession, denied, self, different));
        Assert.False(Running(denied)); Assert.Single(log.Lines);
        Assert.True(Running(otherSession, denied, match));
        Assert.Single(log.Lines);
        Assert.All(new[] { otherSession, denied, self, different, match }, p => Assert.True(p.Disposed));
    }
    [Fact]
    public void SelfInstaller_waits_for_old_process_and_retries_copy()
    {
        var fs = new FakeFileSystem(); var ts = new FakeTaskScheduler(); var clock = new FakeClock();
        var queries = 0; var quits = 0; var copies = 0; var exited = false;
        fs.OnCopy = () =>
        {
            Assert.True(exited, "A released mutex is not evidence that the process has exited.");
            if (++copies < 3) throw new IOException("sharing violation", unchecked((int)0x80070020));
        };
        var installer = new SelfInstaller(fs, ts, new Log(), timeout => InstalledProcess.WaitForExit(
            () => { Assert.Empty(fs.Copies); exited = ++queries > 3; return !exited; }, () => quits++, timeout, clock), clock);
        Assert.Equal(InstallOutcome.Installed, installer.EnsureInstalled(@"C:\download", "user"));
        Assert.Equal(3, quits); Assert.Equal(3, copies);
        Assert.Equal(2, clock.Sleeps.Count(s => s == TimeSpan.FromMilliseconds(500)));
        Assert.Single(ts.Tasks);
    }
    [Theory]
    [InlineData(32, 7)] [InlineData(33, 7)] [InlineData(5, 1)]
    public void SelfInstaller_limits_sharing_retries_and_does_not_retry_other_errors(int code, int attempts)
    {
        var fs = new FakeFileSystem { OnCopy = () => throw new IOException("copy failed", unchecked((int)0x80070000) | code) };
        var ts = new FakeTaskScheduler();
        Assert.Equal(InstallOutcome.Failed, new SelfInstaller(fs, ts, new Log(), _ => true, new FakeClock()).EnsureInstalled(@"C:\download", "user"));
        Assert.Equal(attempts, fs.Copies.Count); Assert.Empty(ts.Tasks);
    }
    [Fact]
    public void Installed_process_wait_stops_after_ten_seconds()
    {
        var clock = new FakeClock(); var start = clock.Now; var quits = 0;
        Assert.False(InstalledProcess.WaitForExit(() => true, () => quits++, TimeSpan.FromSeconds(10), clock));
        Assert.Equal(TimeSpan.FromSeconds(10), clock.Now - start); Assert.Equal(100, quits);
    }
    [Fact]
    public void SelfInstaller_copies_registers_and_asks_relaunch()
    {
        var fs = new FakeFileSystem(); var ts = new FakeTaskScheduler(); var stopped = false;
        var installer = new SelfInstaller(fs, ts, new Log(), timeout =>
        { Assert.Equal(TimeSpan.FromSeconds(10), timeout); Assert.Empty(fs.Copies); stopped = true; return true; });
        Assert.Equal(InstallOutcome.Installed, installer.EnsureInstalled(@"C:\download\LED Switch", "user"));
        Assert.True(stopped);
        Assert.Equal((@"C:\download\LED Switch", AppPaths.InstallDir), Assert.Single(fs.Copies));
        Assert.Equal(TaskXml.UserTask("user", Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe")), ts.Tasks["LED Switch"]);
    }
    [Fact]
    public void SelfInstaller_reregisters_missing_task_only()
    {
        var fs = new FakeFileSystem(); var ts = new FakeTaskScheduler();
        var installer = new SelfInstaller(fs, ts, new Log(), _ => throw new Exception("must not stop itself"));
        Assert.Equal(InstallOutcome.AlreadyInstalled, installer.EnsureInstalled(AppPaths.InstallDir + "\\", "user"));
        Assert.Single(ts.Calls);
        Assert.Equal(InstallOutcome.AlreadyInstalled, installer.EnsureInstalled(AppPaths.InstallDir.ToUpperInvariant(), "user"));
        Assert.Single(ts.Calls); Assert.Empty(fs.Copies);
    }
    [Fact]
    public void SelfInstaller_does_not_overwrite_running_copy_after_quit_timeout()
    {
        var fs = new FakeFileSystem(); var ts = new FakeTaskScheduler();
        Assert.Equal(InstallOutcome.Failed, new SelfInstaller(fs, ts, new Log(), _ => false).EnsureInstalled(@"C:\download", "user"));
        Assert.Empty(fs.Copies); Assert.Empty(ts.Calls);
    }
}
