using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class AppControllerTests
{
    private sealed class Log : ILog
    {
        private readonly ILog? output;
        public readonly List<string> Lines = new();
        public Log(ILog? output = null) => this.output = output;
        public void Info(string s) { lock (Lines) Lines.Add(s); output?.Info(s); }
    }
    private sealed class Elevation : IElevation { public ElevationOutcome Run(string e, string a) => throw new InvalidOperationException("No real elevation in controller tests."); }
    private sealed class Host : IServerHost
    {
        public readonly FakeRgbClient Client; public bool Disposed; public bool Fail; public bool ThrowOnDispose;
        public Host(FakeRgbClient c) => Client = c;
        public IRgbClient Connect() => Fail ? throw new ConnectFailedException("timeout") : Client;
        public void Dispose()
        {
            Disposed = true;
            if (ThrowOnDispose) throw new IOException("close failed");
            Client.Dispose();
        }
    }
    private sealed class Context : IDisposable
    {
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "led-controller-" + Guid.NewGuid().ToString("N"));
        public readonly FakeClock Clock = new(); public readonly FakeTaskScheduler Tasks = new(); public readonly Log Log = new();
        public readonly List<string> Notifications = new(); public readonly StateStore Store;
        public Context() => Store = new StateStore(Path.Combine(Dir, "state.json"), Clock);
        public AppController Create(Func<AppState, IServerHost> factory, IClock? clock = null, ILog? log = null, Action<AppState>? saveState = null)
            => new(Store, factory, Tasks, new Elevation(), log ?? Log, clock ?? Clock, _ => true, Notifications.Add, saveState: saveState, programFilesInstalled: () => false, runHidden: _ => throw new InvalidOperationException("hidden command"));
        public void Dispose() { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); }
    }
    private static void Wait(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "Controller did not reach the expected state.");
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Legacy_task_delete_failure_does_not_block_first_scan(bool timeout)
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        c.Tasks.Tasks[LegacyTask.Name] = "old";
        c.Tasks.OnDelete = _ => throw (timeout ? (Exception)new TimeoutException() : new IOException("access denied by old task"));
        var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        using (var app = c.Create(_ => new Host(rgb)))
        {
            app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
            Assert.True(c.Store.LoadOrNew().FirstRunDone);
            Assert.Single(c.Store.LoadOrNew().Devices);
            Assert.Equal(ConnectionStatus.Connected, app.Connection);
            Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
            Assert.Single(rgb.ModeWrites);
            Assert.Empty(c.Notifications);
            Assert.Contains(c.Log.Lines, s => s.Contains("legacy-task-delete-failed"));
            app.Rescan(); Wait(() => !app.Detecting && app.LastReport != null);
            Assert.Single(c.Tasks.Calls, s => s.StartsWith("delete:"));
        }
        using var next = c.Create(_ => new Host(new FakeRgbClient(Devices.MsiGpuV2)));
        next.StartUp(ApplyReason.Startup); Wait(() => next.LastReport != null);
        Assert.Equal(2, c.Tasks.Calls.Count(s => s.StartsWith("delete:")));
    }
    [Fact]
    public async System.Threading.Tasks.Task Legacy_task_scheduler_does_not_hold_the_state_lock()
    {
        using var c = new Context(); c.Tasks.Tasks[LegacyTask.Name] = "old";
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        c.Tasks.OnDelete = _ => { entered.Set(); Assert.True(release.Wait(5000)); };
        using var app = c.Create(_ => new Host(new FakeRgbClient(Devices.MsiGpuV2)));
        app.StartUp(ApplyReason.Startup); Assert.True(entered.Wait(5000));
        var read = System.Threading.Tasks.Task.Run(() => app.State);
        try
        {
            Assert.Same(read, await System.Threading.Tasks.Task.WhenAny(read, System.Threading.Tasks.Task.Delay(1000)));
            app.SetPower(Power.Off);
        }
        finally { release.Set(); }
        Wait(() => app.LastReport?.Target == Power.Off);
        Assert.True(app.State.LegacyTaskRemoved); Assert.Single(c.Notifications);
        Assert.False(app.State.Devices.Single().Original!.Trusted);
    }
    [Fact]
    public void Opening_window_with_power_on_and_no_look_sends_nothing()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.ZeusGalax2070);
        using var app = c.Create(_ => new Host(rgb));
        Program.StartController(app);
        Wait(() => app.LastReport != null);
        Assert.True(c.Store.LoadOrNew().FirstRunDone); Assert.Single(app.State.Devices);
        Assert.Empty(rgb.ModeWrites); Assert.Empty(rgb.LedWrites);
        Assert.Contains("apply-skip · on-without-look · mode-writes=0 · led-writes=0", c.Log.Lines);
    }
    [Fact]
    public void Rescan_and_include_while_on_without_look_send_nothing()
    {
        using var c = new Context(); var clients = new List<FakeRgbClient>();
        using var app = c.Create(_ => { var rgb = new FakeRgbClient(Devices.ZeusGalax2070); clients.Add(rgb); return new Host(rgb); });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.Rescan(); Wait(() => !app.Detecting && app.LastReport != null);
        var key = app.State.Devices.Single().Key;
        app.SetIncluded(key, false); Wait(() => app.Connection == ConnectionStatus.Connected);
        app.SetIncluded(key, true); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.All(clients, rgb => { Assert.Empty(rgb.ModeWrites); Assert.Empty(rgb.LedWrites); });
    }
    [Fact]
    public void Inclusion_while_off_writes_only_the_changed_device()
    {
        using var c = new Context();
        var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }, Devices.StaticOnly with { Index = 1 });
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.SetPower(Power.Off); Wait(() => app.LastReport?.Target == Power.Off);
        var key = app.State.Devices[0].Key; rgb.ModeWrites.Clear(); rgb.LedWrites.Clear();
        app.SetIncluded(key, false); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(0, Assert.Single(rgb.ModeWrites).Device);
        Assert.Single(app.LastReport!.Results); Assert.Equal(app.State.Devices[1].Key, app.LastReport.Results[0].Key);
        rgb.ModeWrites.Clear(); rgb.LedWrites.Clear();
        app.SetIncluded(key, true); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(0, Assert.Single(rgb.ModeWrites).Device);
        Assert.Equal(2, app.LastReport!.Results.Count);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Wake_restarts_own_server_before_apply(bool service)
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off, AdminStep = service ? AdminStepState.Done : AdminStepState.None });
        var hosts = new List<Host>();
        using var app = c.Create(_ =>
        {
            if (hosts.Count > 0) Assert.True(hosts[0].Disposed);
            var h = new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 })); hosts.Add(h); return h;
        });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        var reads = hosts[0].Client.Reads;
        app.StartUp(ApplyReason.Wake); Wait(() => c.Log.Lines.Any(s => s.Contains("apply · Wake")));
        Assert.Equal(service ? 1 : 2, hosts.Count); Assert.Equal(!service, hosts[0].Disposed);
        if (service) Assert.True(hosts[0].Client.Reads > reads);
        else Assert.Single(hosts[1].Client.ModeWrites);
    }
    [Fact]
    public void Wake_restart_survives_close_error()
    {
        using var c = new Context();
        c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>();
        using var app = c.Create(_ =>
        {
            var host = new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }))
            { ThrowOnDispose = hosts.Count == 0 };
            hosts.Add(host);
            return host;
        });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.StartUp(ApplyReason.Wake); Wait(() => c.Log.Lines.Any(s => s.Contains("apply · Wake")));
        Assert.Equal(2, hosts.Count);
        Assert.True(hosts[0].Disposed);
        Assert.False(hosts[1].Disposed);
        Assert.Contains(c.Log.Lines, line => line.Contains("controller-close-error"));
        Assert.True(app.LastReport!.AllDone);
        Assert.Equal(ConnectionStatus.Connected, app.Connection);
        Assert.Single(hosts[1].Client.ModeWrites);
    }
    [Fact]
    public void User_click_cancels_running_startup_retry()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        using var attempted = new ManualResetEventSlim();
        var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        rgb.OnMode = (_, mode) => { if (mode.Index == 0) attempted.Set(); else rgb.Devices[0] = rgb.Devices[0] with { ActiveModeIndex = mode.Index }; };
        using var app = c.Create(_ => new Host(rgb), new SystemClock());
        app.StartUp(ApplyReason.Startup); Assert.True(attempted.Wait(8000));
        app.SetPower(Power.On);
        Assert.True(SpinWait.SpinUntil(() => app.LastReport?.Target == Power.On, TimeSpan.FromSeconds(2)), "User input waited for the 15-second startup retry.");
        Assert.Equal(ConnectionStatus.Connected, app.Connection);
    }
    private sealed class ThrowingLog : ILog { public void Info(string _) => throw new IOException("log unavailable"); }
    [Fact]
    public void Failure_cleanup_does_not_depend_on_logging()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2);
        rgb.OnRead = _ => throw new InvalidDataException();
        using var app = c.Create(_ => new Host(rgb), log: new ThrowingLog());
        app.StartUp(ApplyReason.Startup); Wait(() => app.Connection == ConnectionStatus.Failed);
        Assert.True(rgb.IsDisposed); Assert.False(app.Detecting);
    }
    [Fact]
    public void Startup_applies_with_retries_and_saves()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        var state = FirstScan.Merge(new AppState { Power = Power.Off }, rgb.Devices, DeviceKeys.Assign(rgb.Devices), false); c.Store.Save(state);
        var writes = 0; rgb.OnMode = (i, mode) => { if (++writes >= 3) rgb.Devices[0] = rgb.Devices[0] with { ActiveModeIndex = mode.Index }; };
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.Startup);
        Wait(() => app.LastReport != null);
        Assert.True(app.LastReport!.AllDone); Assert.Equal(3, writes);
        Assert.Equal(2, c.Clock.Sleeps.Count(t => t == TimeSpan.FromSeconds(15)));
        Assert.Equal(Power.Off, c.Store.LoadOrNew().Power); Assert.True(c.Store.LoadOrNew().FirstRunDone);
    }
    [Fact]
    public void Startup_retries_a_transient_io_failure()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>();
        using var app = c.Create(_ =>
        {
            var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
            if (hosts.Count == 0) rgb.OnMode = (_, _) => throw new IOException("dead connection");
            var h = new Host(rgb); hosts.Add(h); return h;
        });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        Assert.True(app.LastReport!.AllDone); Assert.Equal(2, hosts.Count);
        Assert.True(hosts[0].Disposed); Assert.False(hosts[1].Disposed);
        Assert.All(hosts, h => Assert.Single(h.Client.ModeWrites));
        Assert.True(hosts[1].Client.Reads >= 6);
        Assert.Equal(ConnectionStatus.Connected, app.Connection);
        Assert.Equal(1, c.Clock.Sleeps.Count(s => s == TimeSpan.FromSeconds(15)));
    }
    [Fact]
    public void Failed_state_save_preserves_the_previous_state_and_does_not_apply()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.User); Wait(() => app.LastReport != null);
        var writes = rgb.ModeWrites.Count;
        using var locked = new FileStream(Path.Combine(c.Dir, "state.json"), FileMode.Open, FileAccess.Read, FileShare.None);
        app.SetPower(Power.Off);
        Assert.Equal(Power.On, app.State.Power); Assert.Equal(ConnectionStatus.Failed, app.Connection);
        Assert.Equal(writes, rgb.ModeWrites.Count); Assert.False(rgb.IsDisposed);
    }
    [Fact]
    public void First_start_removes_legacy_task_once_and_notifies()
    {
        using var c = new Context(); c.Tasks.Tasks[LegacyTask.Name] = "old";
        using var app = c.Create(_ => new Host(new FakeRgbClient(Devices.ZeusGalax2070)));
        app.StartUp(ApplyReason.User); Wait(() => app.LastReport != null);
        Assert.True(c.Store.LoadOrNew().LegacyTaskRemoved); Assert.Single(c.Notifications);
        app.StartUp(ApplyReason.Wake); Wait(() => c.Log.Lines.Any(s => s.Contains("apply · Wake")));
        Assert.Single(c.Tasks.Calls, s => s.StartsWith("delete:")); Assert.Single(c.Notifications);
        Assert.False(app.State.Devices[0].Original!.Trusted);
    }
    [Fact]
    public void Admin_done_uses_service_server_then_falls_back_to_own()
    {
        using var c = new Context(); c.Store.Save(new AppState { AdminStep = AdminStepState.Done });
        var calls = new List<AdminStepState>(); var service = new Host(new FakeRgbClient()) { Fail = true };
        using var app = c.Create(s => { calls.Add(s.AdminStep); return s.AdminStep == AdminStepState.Done ? service : new Host(new FakeRgbClient(Devices.MsiGpuV2)); });
        app.StartUp(ApplyReason.User); Wait(() => app.LastReport != null);
        Assert.Equal(new[] { AdminStepState.Done, AdminStepState.None }, calls); Assert.True(service.Disposed);
        Assert.Equal(AdminStepState.Done, app.State.AdminStep); Assert.Contains(c.Log.Lines, s => s.Contains("service-fallback"));
    }
    [Fact]
    public void Excluding_device_while_off_restores_it_once()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.User); Wait(() => app.LastReport != null);
        app.SetPower(Power.Off); Wait(() => app.LastReport?.Target == Power.Off);
        rgb.ModeWrites.Clear(); var key = app.State.Devices.Single().Key;
        app.SetIncluded(key, false); Wait(() => app.LastReport?.Results.Count == 0);
        app.SetIncluded(key, false);
        Assert.Single(rgb.ModeWrites); Assert.Equal(1, rgb.ModeWrites[0].Mode.Index);
        Assert.False(c.Store.LoadOrNew().Devices[0].Included);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Rescan_restarts_only_an_owned_server(bool service)
    {
        using var c = new Context(); c.Store.Save(new AppState { AdminStep = service ? AdminStepState.Done : AdminStepState.None });
        var hosts = new List<Host>();
        using var app = c.Create(_ => { var h = new Host(new FakeRgbClient(Devices.MsiGpuV2)); hosts.Add(h); return h; });
        app.StartUp(ApplyReason.User); Wait(() => app.LastReport != null); var reads = hosts[0].Client.Reads;
        app.Rescan(); Wait(() => !app.Detecting && (service ? hosts[0].Client.Reads > reads : hosts.Count == 2));
        Assert.Equal(service ? 1 : 2, hosts.Count); Assert.Equal(!service, hosts[0].Disposed);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Malformed_protocol_sets_connection_failed_without_escaping(bool utf8)
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2);
        rgb.OnRead = _ => throw (utf8 ? (Exception)new DecoderFallbackException() : new InvalidDataException());
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.User);
        Wait(() => app.Connection == ConnectionStatus.Failed);
        Assert.False(app.Detecting); Assert.Contains(c.Log.Lines, s => s.Contains(utf8 ? "DecoderFallbackException" : "InvalidDataException"));
        Assert.True(rgb.IsDisposed);
    }
    [Fact]
    public void User_changes_during_detection_are_preserved_and_latest_look_wins()
    {
        using var c = new Context(); var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        rgb.OnRead = n => { if (n == 1) { entered.Set(); Assert.True(release.Wait(5000)); } return rgb.Devices.ToArray(); };
        using var app = c.Create(_ => new Host(rgb)); app.StartUp(ApplyReason.User); Assert.True(entered.Wait(5000));
        app.SetLook(new Look(Effect.Solid, 1, 50)); app.SetLook(new Look(Effect.Solid, 6, 80)); app.SetPower(Power.Off); release.Set();
        Wait(() => app.LastReport?.Target == Power.Off);
        Assert.Equal(new Look(Effect.Solid, 6, 80), c.Store.LoadOrNew().LastLook); Assert.Equal(Power.Off, c.Store.LoadOrNew().Power);
        Assert.NotEmpty(app.State.Devices);
        Assert.Single(app.LastReport!.Results);
        Assert.Equal(DeviceOutcome.Done, app.LastReport.Results[0].Outcome);
    }
    private sealed class HookClock : IClock
    {
        public readonly FakeClock Inner = new();
        public Action<TimeSpan>? OnSleep;
        public DateTime Now => Inner.Now;
        public void Sleep(TimeSpan delay) { OnSleep?.Invoke(delay); Inner.Sleep(delay); }
    }
    [Fact]
    public void Click_during_detection_keeps_the_server_and_finishes_detection()
    {
        using var c = new Context(); var hosts = new List<Host>();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        using var app = c.Create(_ =>
        {
            var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 });
            if (hosts.Count == 0)
                rgb.OnRead = n => { if (n == 1) { entered.Set(); Assert.True(release.Wait(5000)); } return rgb.Devices.ToArray(); };
            var host = new Host(rgb); hosts.Add(host); return host;
        });
        app.StartUp(ApplyReason.Startup);
        try { Assert.True(entered.Wait(5000)); app.SetPower(Power.Off); }
        finally { release.Set(); }
        Wait(() => app.LastReport?.Target == Power.Off);
        var kept = Assert.Single(hosts);
        Assert.False(kept.Disposed); Assert.True(kept.Client.Reads >= 7);
        Assert.False(app.Detecting); Assert.True(c.Store.LoadOrNew().FirstRunDone);
        Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
        Assert.Single(kept.Client.ModeWrites);
    }
    [Fact]
    public void Click_during_rescan_detection_restarts_only_once()
    {
        using var c = new Context(); var hosts = new List<Host>();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        using var app = c.Create(_ =>
        {
            var rgb = new FakeRgbClient(Devices.MsiGpuV2);
            if (hosts.Count == 1)
                rgb.OnRead = n => { if (n == 1) { entered.Set(); Assert.True(release.Wait(5000)); } return rgb.Devices.ToArray(); };
            var host = new Host(rgb); hosts.Add(host); return host;
        });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        var key = app.State.Devices.Single().Key;
        app.Rescan();
        try { Assert.True(entered.Wait(5000)); app.SetIncluded(key, false); app.SetIncluded(key, true); }
        finally { release.Set(); }
        Wait(() => !app.Detecting && app.Connection == ConnectionStatus.Connected);
        Assert.Equal(2, hosts.Count); Assert.True(hosts[0].Disposed); Assert.False(hosts[1].Disposed);
        Assert.True(app.State.Devices.Single().Included);
        Assert.All(hosts, h => { Assert.Empty(h.Client.ModeWrites); Assert.Empty(h.Client.LedWrites); });
        // A genuinely new request still restarts the owned server.
        app.Rescan(); Wait(() => !app.Detecting && app.Connection == ConnectionStatus.Connected);
        Assert.Equal(3, hosts.Count); Assert.True(hosts[1].Disposed);
    }
    [Fact]
    public void Dead_connection_is_replaced_even_after_cancel()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>(); var clock = new HookClock();
        using var retry = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        clock.OnSleep = delay => { if (delay == TimeSpan.FromSeconds(15)) { retry.Set(); Assert.True(release.Wait(5000)); } };
        using var app = c.Create(_ =>
        {
            var rgb = new FakeRgbClient(Devices.MsiGpuV2);
            if (hosts.Count == 0) rgb.OnMode = (_, _) => throw new IOException("dead connection");
            var host = new Host(rgb); hosts.Add(host); return host;
        }, clock);
        app.StartUp(ApplyReason.Startup);
        try
        {
            Assert.True(retry.Wait(5000));
            Assert.True(hosts[0].Disposed, "Discard the broken connection before retry waiting, even if that wait is cancelled.");
            app.SetPower(Power.On);
        }
        finally { release.Set(); }
        Wait(() => app.LastReport?.Target == Power.On);
        Assert.Equal(2, hosts.Count); Assert.False(hosts[1].Disposed);
        Assert.True(app.LastReport!.AllDone); Assert.Single(hosts[1].Client.ModeWrites);
        Assert.True(hosts[1].Client.Reads >= 6);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Rescan_with_missing_part_applies_once_without_retry(bool inclusion)
    {
        using var c = new Context(); var hosts = new List<Host>();
        var saved = new[] { Devices.MsiGpuV2, Devices.StaticOnly with { Index = 1 } };
        c.Store.Save(FirstScan.Merge(new AppState(), saved, DeviceKeys.Assign(saved), false));
        using var app = c.Create(_ => { var h = new Host(new FakeRgbClient(Devices.MsiGpuV2)); hosts.Add(h); return h; });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.SetPower(Power.Off); Wait(() => app.LastReport?.Target == Power.Off);
        var key = app.State.Devices[1].Key;
        if (inclusion) { app.SetIncluded(key, false); Wait(() => app.Connection == ConnectionStatus.Connected); }
        c.Clock.Sleeps.Clear();
        if (inclusion) app.SetIncluded(key, true); else app.Rescan();
        Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Contains(app.LastReport!.Results, r => r.Outcome == DeviceOutcome.Missing);
        Assert.DoesNotContain(TimeSpan.FromSeconds(15), c.Clock.Sleeps);
        if (!inclusion) Assert.Single(hosts.Last().Client.ModeWrites);
    }
    [Fact]
    public void Failed_user_on_is_finished_by_next_rescan()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>();
        using var app = c.Create(_ => { var h = new Host(new FakeRgbClient(Devices.MsiGpuV2)); hosts.Add(h); return h; });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        hosts[0].Client.OnMode = (_, _) => throw new IOException("dead connection");
        app.SetPower(Power.On); Wait(() => app.LastReport?.Target == Power.On);
        Assert.False(app.LastReport!.AllDone);
        Assert.Equal(Power.On, c.Store.LoadOrNew().Power); Assert.Null(app.State.LastLook);
        c.Clock.Sleeps.Clear(); app.Rescan(); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(2, hosts.Count); Assert.True(app.LastReport!.AllDone);
        Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport.Results).Outcome);
        Assert.Single(hosts[1].Client.ModeWrites); Assert.DoesNotContain(TimeSpan.FromSeconds(15), c.Clock.Sleeps);
        app.Rescan(); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(3, hosts.Count); Assert.Empty(hosts[2].Client.ModeWrites); Assert.Empty(hosts[2].Client.LedWrites);
        Assert.Empty(app.LastReport!.Results);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Completed_click_with_unfinished_parts_is_not_carried(bool verificationFailed)
    {
        using var c = new Context(); var hosts = new List<Host>();
        var noModes = Devices.Device("No modes", DeviceKind.LedStrip, Array.Empty<ModeInfo>()) with { Index = 1 };
        var saved = new[] { Devices.MsiGpuV2, noModes, Devices.StaticOnly with { Index = 2 } };
        c.Store.Save(FirstScan.Merge(new AppState(), saved, DeviceKeys.Assign(saved), false));
        using var app = c.Create(_ => { var h = new Host(new FakeRgbClient(Devices.MsiGpuV2, noModes)); hosts.Add(h); return h; });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.SetPower(Power.Off); Wait(() => app.LastReport?.Target == Power.Off);
        hosts[0].Client.PreserveActiveMode = verificationFailed;
        app.SetPower(Power.On); Wait(() => app.LastReport?.Target == Power.On);
        Assert.Equal(ConnectionStatus.Connected, app.Connection);
        Assert.Single(app.LastReport!.Results, r => r.Outcome == DeviceOutcome.NotPossible);
        Assert.Single(app.LastReport.Results, r => r.Outcome == DeviceOutcome.Missing);
        Assert.Equal(verificationFailed ? DeviceOutcome.Failed : DeviceOutcome.Done, app.LastReport.Results[0].Outcome);
        Assert.Null(app.State.LastLook);
        hosts[0].Client.ModeWrites.Clear(); hosts[0].Client.LedWrites.Clear(); c.Clock.Sleeps.Clear();
        app.Rescan(); Wait(() => app.Connection == ConnectionStatus.Connected);
        var key = app.State.Devices[0].Key;
        app.SetIncluded(key, false); Wait(() => app.Connection == ConnectionStatus.Connected);
        app.SetIncluded(key, true); Wait(() => app.Connection == ConnectionStatus.Connected);
        app.StartUp(ApplyReason.Wake); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(3, hosts.Count);
        Assert.All(hosts, h => { Assert.Empty(h.Client.ModeWrites); Assert.Empty(h.Client.LedWrites); });
        Assert.DoesNotContain(TimeSpan.FromSeconds(15), c.Clock.Sleeps);
    }
    [Fact]
    public void Off_inclusion_after_completed_click_writes_only_that_part()
    {
        using var c = new Context();
        var rgb = new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 },
            Devices.MsiGpuV2 with { Index = 1, Name = "Second GPU", ActiveModeIndex = 1 }, Devices.RainbowOnly with { Index = 2 });
        using var app = c.Create(_ => new Host(rgb));
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        app.SetPower(Power.Off); Wait(() => app.LastReport?.Target == Power.Off);
        Assert.Single(app.LastReport!.Results, r => r.Outcome == DeviceOutcome.NotPossible);
        var key = app.State.Devices[1].Key;
        rgb.ModeWrites.Clear(); rgb.LedWrites.Clear();
        app.SetIncluded(key, false); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(1, Assert.Single(rgb.ModeWrites).Device);
        Assert.All(rgb.LedWrites, write => Assert.Equal(1, write.Device));
        rgb.ModeWrites.Clear(); rgb.LedWrites.Clear();
        app.SetIncluded(key, true); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.Equal(1, Assert.Single(rgb.ModeWrites).Device);
        Assert.All(rgb.LedWrites, write => Assert.Equal(1, write.Device));
    }
    [Fact]
    public void State_save_error_does_not_close_the_server()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>(); var saves = 0;
        using var app = c.Create(_ => { var h = new Host(new FakeRgbClient(Devices.MsiGpuV2)); hosts.Add(h); return h; },
            saveState: state => { if (++saves == 1) throw new IOException("state temporarily locked"); c.Store.Save(state); });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        Assert.False(Assert.Single(hosts).Disposed); Assert.Equal(1, saves);
        Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
        Assert.Equal(ConnectionStatus.Connected, app.Connection);
        Assert.Contains(c.Log.Lines, line => line.StartsWith("state-error"));
        Assert.DoesNotContain(TimeSpan.FromSeconds(15), c.Clock.Sleeps);
        Assert.True(app.State.FirstRunDone); Assert.False(c.Store.LoadOrNew().FirstRunDone);
        app.SetPower(Power.On); Wait(() => app.LastReport?.Target == Power.On);
        Assert.Equal(2, saves); Assert.True(c.Store.LoadOrNew().FirstRunDone);
        Assert.Single(hosts); Assert.False(hosts[0].Disposed);
    }
    private sealed class OneFailureLog : ILog
    {
        private readonly string prefix;
        public readonly List<string> Lines = new();
        private bool failed;
        public OneFailureLog(string prefix) => this.prefix = prefix;
        public void Info(string line)
        {
            Lines.Add(line);
            if (!failed && line.StartsWith(prefix)) { failed = true; throw new IOException("log temporarily locked"); }
        }
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Logging_error_does_not_close_the_server(bool fallback)
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off, AdminStep = fallback ? AdminStepState.Done : AdminStepState.None });
        var hosts = new List<Host>(); var log = new OneFailureLog(fallback ? "service-fallback" : "MSI GPU ·");
        using var app = c.Create(state =>
        {
            var h = new Host(new FakeRgbClient(Devices.MsiGpuV2)) { Fail = state.AdminStep == AdminStepState.Done };
            hosts.Add(h); return h;
        }, log: log);
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        Assert.Equal(fallback ? 2 : 1, hosts.Count); Assert.False(hosts.Last().Disposed);
        Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
        Assert.Contains(log.Lines, line => line.StartsWith("state-error"));
        Assert.DoesNotContain(TimeSpan.FromSeconds(15), c.Clock.Sleeps);
    }
    [Fact]
    public void Wake_after_failed_click_keeps_retries()
    {
        using var c = new Context(); c.Store.Save(new AppState { Power = Power.Off });
        var hosts = new List<Host>();
        using var app = c.Create(_ =>
        {
            var rgb = new FakeRgbClient(Devices.MsiGpuV2); var writes = 0;
            if (hosts.Count == 1) rgb.OnMode = (_, mode) => { if (++writes == 2) rgb.Devices[0] = rgb.Devices[0] with { ActiveModeIndex = mode.Index }; };
            var h = new Host(rgb); hosts.Add(h); return h;
        });
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        hosts[0].Client.OnMode = (_, _) => throw new IOException("dead connection");
        app.SetPower(Power.On); Wait(() => app.Connection == ConnectionStatus.Failed);
        c.Clock.Sleeps.Clear(); app.StartUp(ApplyReason.Wake); Wait(() => app.Connection == ConnectionStatus.Connected);
        Assert.True(app.LastReport!.AllDone); Assert.Equal(2, hosts.Count);
        Assert.Equal(2, hosts[1].Client.ModeWrites.Count);
        Assert.Equal(1, c.Clock.Sleeps.Count(s => s == TimeSpan.FromSeconds(15)));
    }
    [LiveFact]
    public void Controller_applies_apollo_startup_off_then_user_on()
    {
        Assert.Empty(Process.GetProcessesByName("LEDSwitch"));
        Assert.Empty(Process.GetProcessesByName("OpenRGB"));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "LEDSwitch.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var folder = Path.Combine(root!.FullName, ".cache", "m2", "controller-live");
        var exe = Path.Combine(root.FullName, ".cache", "OpenRGB", "OpenRGB.exe");
        var clock = new SystemClock(); var store = new StateStore(Path.Combine(folder, "state.json"), clock);
        store.Save(new AppState { Power = Power.Off });
        var log = new Log(new FileLog(Path.Combine(folder, "controller.log")));
        using var app = new AppController(store,
            _ => new OwnServerHost(new OpenRgbLaunch(exe, Path.Combine(folder, "openrgb")), log, clock, TimeSpan.FromSeconds(90)),
            new FakeTaskScheduler(), new Elevation(), log, clock, _ => false, _ => { }, runHidden: _ => throw new InvalidOperationException("hidden command"));
        app.StartUp(ApplyReason.Startup);
        try
        {
            Assert.True(SpinWait.SpinUntil(() => app.LastReport != null, TimeSpan.FromSeconds(120)));
            Assert.Equal(ConnectionStatus.Connected, app.Connection);
            Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
            Assert.All(app.State.Devices.Where(d => d.Kind is DeviceKind.Mouse or DeviceKind.Keyboard), d => Assert.False(d.Included));
        }
        finally
        {
            app.SetPower(Power.On);
            Assert.True(SpinWait.SpinUntil(() => app.LastReport?.Target == Power.On, TimeSpan.FromSeconds(120)));
            Assert.Equal(ConnectionStatus.Connected, app.Connection);
            Assert.Equal(DeviceOutcome.Done, Assert.Single(app.LastReport!.Results).Outcome);
        }
        var ownedPid = int.Parse(log.Lines.Single(s => s.StartsWith("OpenRGB started PID ")).Substring("OpenRGB started PID ".Length));
        app.Dispose();
        Assert.True(SpinWait.SpinUntil(() =>
        {
            try { using var process = Process.GetProcessById(ownedPid); return process.HasExited; }
            catch (ArgumentException) { return true; }
        }, TimeSpan.FromSeconds(5)), "The owned OpenRGB process did not exit.");
        log.Info("owned-server-exited · " + ownedPid);
        Assert.Equal(Power.On, store.LoadOrNew().Power);
    }
}
