using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.Service;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class ServiceModeTests
{
    private sealed class Log : ILog
    {
        public readonly List<string> Lines = new();
        public void Info(string message) => Lines.Add(message);
    }
    private sealed class Host : IServerHost
    {
        public readonly FakeRgbClient Client;
        public bool Disposed;
        public Host(FakeRgbClient client) => Client = client;
        public IRgbClient Connect() => Client;
        public void Dispose() { Disposed = true; Client.Dispose(); }
    }
    private sealed class Signals : IServiceSignals
    {
        public bool Acquired = true;
        public readonly List<InstanceSignal> Sent = new();
        public readonly Queue<InstanceSignal?> Incoming = new();
        public string? AcquireFailure => null;
        public ServiceClaim TryAcquireService() => Acquired ? ServiceClaim.Acquired : ServiceClaim.AlreadyRunning;
        public void Signal(InstanceSignal signal) => Sent.Add(signal);
        public InstanceSignal? Wait(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Incoming.Count == 0 ? null : Incoming.Dequeue();
        }
    }

    private static (AppState State, DeviceInfo[] Devices) OffMachine()
    {
        var devices = new[] { Devices.MsiGpuV2 with { ActiveModeIndex = 1 } };
        return (FirstScan.Merge(new AppState { Power = Power.Off }, devices, DeviceKeys.Assign(devices), false), devices);
    }

    [Fact]
    public void Service_applies_on_start()
    {
        var (state, devices) = OffMachine();
        var hosts = new List<Host>(); var log = new Log(); var signals = new Signals();
        signals.Incoming.Enqueue(InstanceSignal.Quit);
        var reads = 0;
        var code = new ServiceMode(() =>
        {
            var host = new Host(new FakeRgbClient(devices)); hosts.Add(host); return host;
        }, () => { reads++; return state; }, log, new FakeClock(), signals).Run(CancellationToken.None);
        Assert.Equal(0, code);
        Assert.True(reads > 0);
        Assert.NotEmpty(Assert.Single(hosts).Client.ModeWrites);
        Assert.True(hosts[0].Disposed);
        Assert.Contains(log.Lines, line => line.Contains("service-apply · Startup"));
        Assert.Contains(log.Lines, line => line.Contains("service-stop"));
    }

    [Fact]
    public void Service_reapplies_on_signal_and_exits_on_quit()
    {
        var (state, devices) = OffMachine();
        var hosts = new List<Host>(); var log = new Log(); var clock = new FakeClock(); var signals = new Signals();
        signals.Incoming.Enqueue(InstanceSignal.Reapply);
        signals.Incoming.Enqueue(InstanceSignal.Quit);
        var code = new ServiceMode(() =>
        {
            var client = new FakeRgbClient(devices.Select(device => device with { }).ToArray());
            if (hosts.Count == 1) client.OnMode = (_, _) => throw new IOException("usb dropped");
            var host = new Host(client); hosts.Add(host); return host;
        }, () => state, log, clock, signals).Run(CancellationToken.None);
        Assert.Equal(0, code);
        Assert.Equal(3, hosts.Count);
        Assert.All(hosts, host => Assert.True(host.Disposed));
        Assert.NotEmpty(hosts[0].Client.ModeWrites);
        Assert.NotEmpty(hosts[2].Client.ModeWrites);
        Assert.Contains(TimeSpan.FromSeconds(15), clock.Sleeps);
        Assert.Contains(log.Lines, line => line.Contains("service-apply · Wake"));
    }

    [Fact]
    public void Service_never_writes_state()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-service-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var (state, devices) = OffMachine();
            var clock = new FakeClock();
            var path = Path.Combine(directory, "state.json");
            var store = new StateStore(path, clock);
            store.Save(state);
            var before = File.ReadAllBytes(path);
            var reads = 0; var signals = new Signals();
            signals.Incoming.Enqueue(InstanceSignal.Quit);
            new ServiceMode(() => new Host(new FakeRgbClient(devices)), () =>
            {
                reads++; return store.LoadOrNew();
            }, new Log(), clock, signals).Run(CancellationToken.None);
            Assert.True(reads > 0);
            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Second_service_instance_signals_and_exits()
    {
        var created = 0; var signals = new Signals { Acquired = false };
        var code = new ServiceMode(() => { created++; return new Host(new FakeRgbClient()); }, () => new AppState(), new Log(), new FakeClock(), signals)
            .Run(CancellationToken.None);
        Assert.Equal(0, code);
        Assert.Equal(0, created);
        Assert.Equal(InstanceSignal.Reapply, Assert.Single(signals.Sent));
    }

    [Fact]
    public void Service_state_read_error_keeps_the_server()
    {
        var hosts = new List<Host>(); var log = new Log(); var signals = new Signals();
        signals.Incoming.Enqueue(InstanceSignal.Quit);
        var (_, devices) = OffMachine();
        var code = new ServiceMode(() =>
        {
            var host = new Host(new FakeRgbClient(devices)); hosts.Add(host); return host;
        }, () => throw new IOException("state locked"), log, new FakeClock(), signals).Run(CancellationToken.None);
        Assert.Equal(0, code);
        Assert.Single(hosts);
        Assert.Empty(hosts[0].Client.ModeWrites);
        Assert.Contains(log.Lines, line => line.Contains("state-error · IOException"));
    }

    [Fact]
    public void Service_reads_corrupt_state_without_touching_files()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-corrupt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "state.json");
            File.WriteAllText(path, "{");
            var before = Directory.GetFileSystemEntries(directory);
            var store = new StateStore(path, new FakeClock());
            var log = new Log();
            Assert.False(store.TryReadOnly(out _, out var problem));
            Assert.Equal("corrupt", problem);
            Assert.Equal(before, Directory.GetFileSystemEntries(directory));
            var signals = new Signals();
            signals.Incoming.Enqueue(InstanceSignal.Quit);
            var code = new ServiceMode(() => new Host(new FakeRgbClient(Devices.MsiGpuV2)), () =>
            {
                if (!store.TryReadOnly(out var state, out var reason)) throw new InvalidOperationException(reason);
                return state;
            }, log, new FakeClock(), signals).Run(CancellationToken.None);
            Assert.Equal(0, code);
            Assert.Equal(before, Directory.GetFileSystemEntries(directory));
            Assert.Contains(log.Lines, line => line.Contains("state-error"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Service_refuses_state_behind_reparse_point()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-reparse-" + Guid.NewGuid().ToString("N"));
        var real = Path.Combine(directory, "real");
        var link = Path.Combine(directory, "link");
        Directory.CreateDirectory(real);
        var statePath = Path.Combine(real, "state.json");
        File.WriteAllText(statePath, "{\"Version\":1}");
        var created = false;
        try
        {
            using var linkProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                "/c mklink /J \"" + link + "\" \"" + real + "\"") { UseShellExecute = false, CreateNoWindow = true });
            Assert.NotNull(linkProcess);
            Assert.True(linkProcess!.WaitForExit(5000));
            created = linkProcess.ExitCode == 0 && Directory.Exists(link);
            Assert.True(created, "Could not create a junction for the reparse test.");
            var linked = Path.Combine(link, "state.json");
            var before = File.ReadAllBytes(statePath);
            var store = new StateStore(linked, new FakeClock());
            Assert.False(store.TryReadOnly(out _, out var problem));
            Assert.Equal("reparse", problem);
            Assert.Equal(before, File.ReadAllBytes(statePath));
            Assert.Single(Directory.GetFileSystemEntries(real));
        }
        finally
        {
            if (created) Directory.Delete(link);
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Service_clears_its_openrgb_config_before_each_start()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var profile = Path.Combine(directory, "OpenRGB.json");
            File.WriteAllText(profile, "{\"service_startup_profile\":\"planted\"}");
            var (state, devices) = OffMachine();
            var signals = new Signals();
            signals.Incoming.Enqueue(InstanceSignal.Reapply);
            signals.Incoming.Enqueue(InstanceSignal.Quit);
            var starts = 0;
            var code = new ServiceMode(() => new Host(new FakeRgbClient(devices)), () => state, new Log(), new FakeClock(), signals, () =>
            {
                if (starts == 1) File.WriteAllText(profile, "again");
                starts++;
                Assert.True(OpenRgbConfigCleaner.Clear(directory));
                Assert.False(File.Exists(profile));
                return true;
            }).Run(CancellationToken.None);
            Assert.Equal(0, code);
            Assert.Equal(2, starts);
            Assert.False(File.Exists(profile));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Service_files_live_under_program_files()
    {
        Assert.Equal(Path.Combine(AppPaths.ProgramFilesDir, "data", "service.log"), AppPaths.ServiceLogFile);
        Assert.Equal(Path.Combine(AppPaths.ProgramFilesDir, "data", "openrgb"), AppPaths.ServiceOpenRgbConfigDir);
        Assert.StartsWith(AppPaths.ProgramFilesDir + Path.DirectorySeparatorChar, AppPaths.ServiceLogFile);
        Assert.StartsWith(AppPaths.ProgramFilesDir + Path.DirectorySeparatorChar, AppPaths.ServiceOpenRgbConfigDir);
    }

    [Fact]
    public void Service_signal_create_failure_logs_the_exception_type()
    {
        var prefix = @"Local\LEDSwitch.Test." + Guid.NewGuid().ToString("N");
        var created = 0;
        var log = new Log();
        using var signals = new ServiceSignals(prefix);
        var code = new ServiceMode(() => { created++; return new Host(new FakeRgbClient()); }, () => new AppState(), log, new FakeClock(), signals)
            .Run(CancellationToken.None);
        Assert.Equal(2, code);
        Assert.Equal(0, created);
        Assert.Contains(log.Lines, line => line.Contains("service-preempted · IOException"));
    }

    [Fact]
    public void Mutex_owner_trust_accepts_system_and_administrators_only()
    {
        Assert.True(ServiceSignals.OwnerIsTrusted(new SecurityIdentifier("S-1-5-18")));
        Assert.True(ServiceSignals.OwnerIsTrusted(new SecurityIdentifier("S-1-5-32-544")));
        Assert.False(ServiceSignals.OwnerIsTrusted(new SecurityIdentifier("S-1-5-21-1-2-3-1001")));
        Assert.False(ServiceSignals.OwnerIsTrusted(null));
        var owner = ServiceSignals.CreateMutexSecurity().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        Assert.NotNull(owner);
        Assert.True(owner!.IsWellKnown(WellKnownSidType.LocalSystemSid));

        var prefix = @"Local\LEDSwitch.Test." + Guid.NewGuid().ToString("N");
        using var prior = new Mutex(false, prefix + ".Instance");
        using var signals = new ServiceSignals(prefix);
        Assert.Equal(ServiceClaim.Preempted, signals.TryAcquireService());
    }

    [Fact]
    public void Service_signals_fail_closed_when_names_were_created_first()
    {
        var prefix = @"Local\LEDSwitch.Test." + Guid.NewGuid().ToString("N");
        using var reapply = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + ".Reapply");
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + ".Quit");
        var created = 0;
        var log = new Log();
        using var signals = new ServiceSignals(prefix, false);
        var code = new ServiceMode(() => { created++; return new Host(new FakeRgbClient()); }, () => new AppState(), log, new FakeClock(), signals)
            .Run(CancellationToken.None);
        Assert.Equal(2, code);
        Assert.Equal(0, created);
        Assert.Contains(log.Lines, line => line.Contains("service-preempted"));
    }

    [Fact]
    public void Service_does_not_start_openrgb_when_config_is_a_reparse_point()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-config-link-" + Guid.NewGuid().ToString("N"));
        var real = Path.Combine(directory, "real");
        var link = Path.Combine(directory, "link");
        Directory.CreateDirectory(real);
        var created = false;
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                "/c mklink /J \"" + link + "\" \"" + real + "\"") { UseShellExecute = false, CreateNoWindow = true });
            Assert.NotNull(process);
            Assert.True(process!.WaitForExit(5000));
            created = process.ExitCode == 0;
            Assert.True(created);
            var hosts = 0;
            var log = new Log();
            var signals = new Signals();
            signals.Incoming.Enqueue(InstanceSignal.Quit);
            var code = new ServiceMode(() => { hosts++; return new Host(new FakeRgbClient()); }, () => new AppState(), log, new FakeClock(), signals,
                () => OpenRgbConfigCleaner.Clear(link)).Run(CancellationToken.None);
            Assert.Equal(2, code);
            Assert.Equal(0, hosts);
            Assert.Contains(log.Lines, line => line.Contains("config-reparse"));
        }
        finally
        {
            if (created && Directory.Exists(link)) Directory.Delete(link);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
