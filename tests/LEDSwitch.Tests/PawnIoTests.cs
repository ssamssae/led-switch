using System;
using System.IO;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class PawnIoTests
{
    private sealed class Hanging : IInstallProcess
    {
        private readonly Action<TimeSpan> waited;
        private readonly Action killed;
        public Hanging(Action<TimeSpan> waited, Action killed) { this.waited = waited; this.killed = killed; }
        public int ExitCode => 1;
        public bool WaitForExit(TimeSpan timeout) { waited(timeout); return false; }
        public void Kill() => killed();
        public void Dispose() { }
    }

    [Fact]
    public void PawnIo_install_times_out()
    {
        var setup = Path.GetTempFileName();
        var killed = false;
        var waited = TimeSpan.Zero;
        try
        {
            Assert.Equal(TimeSpan.FromMinutes(5), PawnIoInstaller.InstallTimeout);
            var installer = new PawnIoInstaller(_ => new Hanging(limit => waited = limit, () => killed = true), PawnIoInstaller.InstallTimeout, _ => true);
            Assert.False(installer.Install(setup));
            Assert.Equal(TimeSpan.FromMinutes(5), waited);
            Assert.True(killed);
        }
        finally { File.Delete(setup); }
    }

    [Fact]
    public void PawnIo_install_refuses_modified_setup()
    {
        var setup = Path.GetTempFileName();
        File.WriteAllText(setup, "modified");
        var started = false;
        try
        {
            var installer = new PawnIoInstaller(_ => { started = true; return null; }, PawnIoInstaller.InstallTimeout);
            Assert.False(installer.Install(setup));
            Assert.False(started);
        }
        finally { File.Delete(setup); }
    }

    [Fact]
    public void PawnIo_install_returns_false_when_hash_check_throws()
    {
        var setup = Path.GetTempFileName();
        var started = false;
        try
        {
            var installer = new PawnIoInstaller(_ => { started = true; return null; }, PawnIoInstaller.InstallTimeout,
                _ => throw new IOException("locked"));
            Assert.False(installer.Install(setup));
            Assert.False(started);
        }
        finally { File.Delete(setup); }
    }

    [Fact]
    public void PawnIo_setup_hash_matches_lock_file()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "LEDSwitch.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var json = File.ReadAllText(Path.Combine(dir!.FullName, "build", "pawnio.lock.json"));
        Assert.Contains(PawnIoInstaller.SetupSha256, json);
    }
}
