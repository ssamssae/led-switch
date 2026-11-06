using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using LEDSwitch.Apply;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class AdminFlowTests
{
    private sealed class Log : ILog
    {
        public readonly List<string> Lines = new();
        public void Info(string message) { lock (Lines) Lines.Add(message); }
        public bool Has(string part) { lock (Lines) return Lines.Exists(line => line.Contains(part)); }
    }
    private sealed class Host : IServerHost
    {
        public readonly FakeRgbClient Client;
        public readonly AdminStepState Seen;
        public bool Disposed;
        public Host(FakeRgbClient client, AdminStepState seen) { Client = client; Seen = seen; }
        public IRgbClient Connect() => Client;
        public void Dispose() { Disposed = true; Client.Dispose(); }
    }
    private sealed class Elevation : IElevation
    {
        public ElevationResult Next = ElevationResult.Succeeded;
        public int Calls;
        public string? Exe;
        public string? Args;
        public string? FailStep;
        public System.Threading.ManualResetEventSlim? Entered;
        public System.Threading.ManualResetEventSlim? Block;
        public readonly List<string> AllArgs = new();
        private int runs;
        public ElevationOutcome Run(string exe, string args)
        {
            var call = System.Threading.Interlocked.Increment(ref runs);
            lock (AllArgs) AllArgs.Add(args);
            Entered?.Set();
            if (Block != null && call == 1) Assert.True(Block.Wait(5000));
            Calls++; Exe = exe; Args = args;
            var code = Next == ElevationResult.Succeeded ? 0 : Next == ElevationResult.Declined ? 1223
                : FailStep == "pawnio-missing" ? AdminExit.PawnIoMissing : 1;
            return new ElevationOutcome(Next, code);
        }
    }
    private sealed class Harness : IDisposable
    {
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "led-admin-" + Guid.NewGuid().ToString("N"));
        public readonly FakeClock Clock = new();
        public readonly StateStore Store;
        public readonly Log Log = new();
        public readonly Elevation Elevation = new();
        public readonly List<Host> Hosts = new();
        public readonly List<string> Notifications = new();
        public readonly List<string> Hidden = new();
        public readonly AppController App;
        public int AdminConfirms;
        public int RemovalConfirms;
        public string? ConfirmMessage;
        public bool AcceptAdmin = true;
        public Harness(Power power)
        {
            Directory.CreateDirectory(Dir);
            var path = Path.Combine(Dir, "state.json");
            Store = new StateStore(path, Clock);
            Store.Save(new AppState { Power = power });
            App = new AppController(Store, state =>
            {
                var host = new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }), state.AdminStep);
                Hosts.Add(host);
                return host;
            }, new FakeTaskScheduler(), Elevation, Log, Clock, _ => { RemovalConfirms++; return true; },
            Notifications.Add, stateFile: path,
            confirmAdmin: message => { AdminConfirms++; ConfirmMessage = message; return AcceptAdmin; },
            programFilesInstalled: () => false, runHidden: Hidden.Add);
        }
        public void Dispose()
        {
            App.Dispose();
            if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        }
    }
    private static void Wait(Func<bool> condition) =>
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "Controller did not reach the expected state.");

    [Fact]
    public void Declined_sets_state_and_restarts_own_server()
    {
        using var harness = new Harness(Power.On);
        harness.Elevation.Next = ElevationResult.Declined;
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        harness.App.StartAdminStep();
        Wait(() => harness.App.State.AdminStep == AdminStepState.Declined && harness.Elevation.Calls == 1);
        Assert.Equal(AdminStepState.Declined, harness.Store.LoadOrNew().AdminStep);
        var text = Strings.For(CultureInfo.CurrentUICulture);
        Assert.Contains(text["admin.confirm"], harness.ConfirmMessage);
        Assert.Contains(text["admin.risk"], harness.ConfirmMessage);
        Assert.Equal(0, harness.RemovalConfirms);
        Assert.Equal(Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"), harness.Elevation.Exe);
        Assert.Contains("--admin-step --state ", harness.Elevation.Args);
        Assert.Contains("state.json", harness.Elevation.Args);
        Wait(() => harness.Hosts.Count == 2 && harness.App.Connection == ConnectionStatus.Connected && !harness.App.Detecting);
        Assert.True(harness.Hosts[0].Disposed);
        Assert.False(harness.Hosts[1].Disposed);
        Assert.Equal(AdminStepState.Declined, harness.Hosts[1].Seen);
        Assert.Contains(harness.Log.Lines, line => line.Contains("admin-step · declined"));
    }

    [Fact]
    public void Succeeded_switches_to_service_server_and_rescans()
    {
        using var harness = new Harness(Power.Off);
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        harness.App.StartAdminStep();
        Wait(() => harness.Log.Has("apply · Rescan")
            && harness.Hosts.Count == 2 && harness.App.Connection == ConnectionStatus.Connected);
        Assert.Equal(AdminStepState.Done, harness.App.State.AdminStep);
        Assert.Equal(AdminStepState.Done, harness.Store.LoadOrNew().AdminStep);
        Assert.True(harness.Hosts[0].Disposed);
        Assert.Equal(AdminStepState.Done, harness.Hosts[1].Seen);
        Assert.NotEmpty(harness.Hosts[1].Client.ModeWrites);
        Assert.True(harness.App.LastReport!.AllDone);
        Assert.Equal(1, harness.Elevation.Calls);
        Assert.Contains(harness.Log.Lines, line => line.Contains("admin-step · done"));
    }

    [Fact]
    public void Failed_pawnio_missing_notifies_and_restarts_own_server()
    {
        using var harness = new Harness(Power.Off);
        harness.Elevation.Next = ElevationResult.Failed;
        harness.Elevation.FailStep = "pawnio-missing";
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        harness.App.StartAdminStep();
        Wait(() => harness.Hosts.Count == 2 && harness.App.Connection == ConnectionStatus.Connected);
        Assert.Equal(AdminStepState.None, harness.App.State.AdminStep);
        Assert.Equal(AdminStepState.None, harness.Hosts[1].Seen);
        Assert.Equal(Strings.For(CultureInfo.CurrentUICulture)["admin.needPawnIo"], Assert.Single(harness.Notifications));
        Assert.Contains(harness.Log.Lines, line => line.Contains("admin-step · failed · exit " + AdminExit.PawnIoMissing));
    }

    [Fact]
    public void Admin_click_after_decline_runs_again()
    {
        using var harness = new Harness(Power.On);
        harness.Elevation.Next = ElevationResult.Declined;
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        harness.App.StartAdminStep();
        Wait(() => harness.Elevation.Calls == 1 && harness.App.Connection == ConnectionStatus.Connected);
        harness.Elevation.Next = ElevationResult.Succeeded;
        harness.App.StartAdminStep();
        Wait(() => harness.Elevation.Calls == 2 && harness.Log.Has("admin-step · done"));
        Assert.Equal(2, harness.AdminConfirms);
        Assert.Equal(AdminStepState.Done, harness.App.State.AdminStep);
    }

    [Fact]
    public void Admin_step_does_not_block_the_ui_thread()
    {
        using var harness = new Harness(Power.Off);
        using var entered = new System.Threading.ManualResetEventSlim();
        using var release = new System.Threading.ManualResetEventSlim();
        harness.Elevation.Entered = entered;
        harness.Elevation.Block = release;
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        var started = System.Diagnostics.Stopwatch.StartNew();
        harness.App.StartAdminStep();
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1));
        Assert.True(entered.Wait(2000));
        Assert.Equal(ConnectionStatus.Connecting, harness.App.Connection);
        release.Set();
        Wait(() => harness.Log.Has("admin-step · done"));
    }

    [Fact]
    public void Admin_mode_follows_program_files_install_even_if_state_save_fails()
    {
        using var first = new Harness(Power.Off);
        first.App.Dispose();
        var path = Path.Combine(first.Dir, "state.json");
        var store = new StateStore(path, first.Clock);
        var hosts = new List<Host>();
        var elevation = new Elevation();
        var log = new Log();
        AppController Make(bool files) => new(store, state =>
        {
            var host = new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }), state.AdminStep);
            hosts.Add(host); return host;
        }, new FakeTaskScheduler(), elevation, log, first.Clock, _ => true, _ => { }, stateFile: path,
            confirmAdmin: _ => true, programFilesInstalled: () => files,
            saveState: state => { if (state.AdminStep == AdminStepState.Done) throw new IOException("disk"); store.Save(state); },
            runHidden: first.Hidden.Add);
        using (var app = Make(false))
        {
            app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
            app.StartAdminStep();
            Wait(() => log.Has("admin-step · done"));
            Assert.NotEqual(AdminStepState.Done, store.LoadOrNew().AdminStep);
        }
        hosts.Clear();
        using var again = Make(true);
        again.StartUp(ApplyReason.Startup);
        Wait(() => again.LastReport != null);
        Assert.Equal(AdminStepState.Done, hosts[0].Seen);
        Assert.NotEqual(AdminStepState.Done, store.LoadOrNew().AdminStep);
    }

    [Fact]
    public void Admin_step_does_not_start_in_admin_mode()
    {
        using var harness = new Harness(Power.Off);
        harness.App.Dispose();
        var path = Path.Combine(harness.Dir, "state.json");
        var store = new StateStore(path, harness.Clock);
        AppController Make(AdminStepState step, bool files)
        {
            store.Save(new AppState { Power = Power.Off, AdminStep = step });
            return new AppController(store, state => new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }), state.AdminStep),
                new FakeTaskScheduler(), harness.Elevation, harness.Log, harness.Clock, _ => false, _ => { }, stateFile: path,
                confirmAdmin: _ => { harness.AdminConfirms++; return true; }, programFilesInstalled: () => files,
                runHidden: harness.Hidden.Add);
        }
        using (var done = Make(AdminStepState.Done, false)) done.StartAdminStep();
        using (var installed = Make(AdminStepState.None, true)) installed.StartAdminStep();
        Assert.Equal(0, harness.Elevation.Calls);
        Assert.Equal(0, harness.AdminConfirms);
        Assert.Empty(harness.Hidden);
    }

    [Fact]
    public void Uninstall_is_blocked_while_admin_step_runs()
    {
        using var harness = new Harness(Power.Off);
        using var entered = new System.Threading.ManualResetEventSlim();
        using var release = new System.Threading.ManualResetEventSlim();
        harness.Elevation.Entered = entered;
        harness.Elevation.Block = release;
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        harness.App.StartAdminStep();
        Assert.True(entered.Wait(2000));
        harness.App.Uninstall();
        Assert.Equal(0, harness.RemovalConfirms);
        Assert.Equal(Strings.For(CultureInfo.CurrentUICulture)["admin.busy"], Assert.Single(harness.Notifications));
        Assert.DoesNotContain(harness.Elevation.AllArgs, args => args.Contains("--uninstall-admin"));
        release.Set();
        Wait(() => harness.Log.Has("admin-step · done"));
    }

    [Fact]
    public void Uninstall_passes_the_hidden_command_to_the_injected_runner()
    {
        using var harness = new Harness(Power.Off);
        harness.App.Uninstall();
        var command = Assert.Single(harness.Hidden);
        Assert.StartsWith("cmd.exe /d /v:off /c ", command);
        Assert.Contains("rmdir /s /q \"" + AppPaths.InstallDir + "\"", command);
        Assert.Equal(1, harness.RemovalConfirms);
        Assert.Empty(harness.Elevation.AllArgs);
    }

    [Fact]
    public void Apply_waits_for_admin_step_without_starting_own_server()
    {
        using var harness = new Harness(Power.On);
        using var entered = new System.Threading.ManualResetEventSlim();
        using var release = new System.Threading.ManualResetEventSlim();
        harness.Elevation.Entered = entered;
        harness.Elevation.Block = release;
        harness.App.StartUp(ApplyReason.Startup); Wait(() => harness.App.LastReport != null);
        var before = harness.Hosts.Count;
        harness.App.StartAdminStep();
        Assert.True(entered.Wait(2000));
        Assert.True(harness.Hosts[0].Disposed);
        harness.App.SetPower(Power.Off);
        release.Set();
        Wait(() => harness.Hosts.Count == before + 1 && harness.App.Connection == ConnectionStatus.Connected
            && harness.Hosts[before].Seen == AdminStepState.Done && harness.Hosts[before].Client.ModeWrites.Count > 0);
        Assert.Equal(before + 1, harness.Hosts.Count);
        Assert.True(harness.Hosts[0].Disposed);
        Assert.Equal(AdminStepState.Done, harness.Hosts[before].Seen);
        Assert.NotEmpty(harness.Hosts[before].Client.ModeWrites);
    }

    [Fact]
    public void FinishAdminStep_reports_unexpected_errors()
    {
        using var harness = new Harness(Power.Off) { AcceptAdmin = true };
        harness.App.Dispose();
        var path = Path.Combine(harness.Dir, "state.json");
        var store = new StateStore(path, harness.Clock);
        var notes = new List<string>();
        var asked = false;
        using var app = new AppController(store, state => new Host(new FakeRgbClient(Devices.MsiGpuV2 with { ActiveModeIndex = 1 }), state.AdminStep),
            new FakeTaskScheduler(), new Elevation(), harness.Log, harness.Clock, _ => { asked = true; return false; }, notes.Add, stateFile: path,
            confirmAdmin: _ => true, programFilesInstalled: () => false,
            saveState: state => { if (state.AdminStep == AdminStepState.Done) throw new InvalidOperationException("validate"); store.Save(state); },
            runHidden: harness.Hidden.Add);
        app.StartUp(ApplyReason.Startup); Wait(() => app.LastReport != null);
        var before = app.State.AdminStep;
        app.StartAdminStep();
        var text = Strings.For(CultureInfo.CurrentUICulture);
        Wait(() => notes.Contains(text["admin.failed"]) && harness.Log.Has("apply · Rescan"));
        Assert.Equal(before, app.State.AdminStep);
        app.Uninstall();
        Assert.True(asked);
        Assert.DoesNotContain(notes, note => note == text["admin.busy"]);
    }
}
