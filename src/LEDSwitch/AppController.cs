using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;
using LEDSwitch.UI;

namespace LEDSwitch;

public sealed class AppController : IAppController, IDisposable
{
    private readonly object gate = new();
    private readonly Action<AppState> saveState;
    private readonly Func<AppState, IServerHost> hostFactory;
    private readonly ITaskScheduler tasks;
    private readonly IElevation elevation;
    private readonly ILog log;
    private readonly IClock clock;
    private readonly Func<string, bool> confirm;
    private readonly Func<string, bool> confirmAdmin;
    private readonly Func<bool> programFilesInstalled;
    private readonly Action<string> runHidden;
    private readonly Action<string> notify;
    private readonly Action<string> acknowledge;
    private readonly Action<Action> dispatch;
    private readonly string stateFile;
    private readonly Strings text = Strings.For(CultureInfo.CurrentUICulture);
    private readonly ApplyQueue queue = new();
    private readonly HashSet<string> restore = new(StringComparer.Ordinal);
    private readonly HashSet<string> inclusionChanges = new(StringComparer.Ordinal);
    private bool applyAll, legacyTaskChecked, pendingUser;
    private AppState state;
    private ApplyReport? report;
    private IReadOnlyList<DeviceInfo> devices = Array.Empty<DeviceInfo>();
    private ConnectionStatus connection = ConnectionStatus.Connecting;
    private IServerHost? host;
    private IRgbClient? client;
    private bool detecting, restartRequested, existingServer, disposed;
    private int revision, adminBusy;

    public AppState State { get { lock (gate) return state.DeepCopy(); } }
    public ApplyReport? LastReport { get { lock (gate) return report; } }
    public ConnectionStatus Connection { get { lock (gate) return connection; } }
    public IReadOnlyList<DeviceInfo> CurrentDevices { get { lock (gate) return devices; } }
    public bool AdminMode { get { lock (gate) return state.AdminStep == AdminStepState.Done || programFilesInstalled(); } }
    public bool Detecting { get { lock (gate) return detecting; } }
    public event Action? Changed;
    public event Action? ExitRequested;

    public AppController(StateStore store, Func<AppState, IServerHost> hostFactory, ITaskScheduler ts,
        IElevation elevation, ILog log, IClock clock, Func<string, bool> confirm, Action<string> notify,
        Action<string> runHidden, Action<Action>? dispatch = null, Action<string>? acknowledge = null,
        Action<AppState>? saveState = null, string? stateFile = null, Func<string, bool>? confirmAdmin = null,
        Func<bool>? programFilesInstalled = null)
    {
        this.saveState = saveState ?? store.Save; this.hostFactory = hostFactory; tasks = ts; this.elevation = elevation;
        this.log = new ControllerLog(log); this.clock = clock; this.confirm = confirm; this.notify = notify;
        this.confirmAdmin = confirmAdmin ?? confirm;
        this.programFilesInstalled = programFilesInstalled ?? (() => File.Exists(AppPaths.ProgramFilesExe));
        this.runHidden = runHidden;
        this.stateFile = string.IsNullOrWhiteSpace(stateFile) ? AppPaths.StateFile : stateFile!;
        this.dispatch = dispatch ?? (action => action());
        this.acknowledge = acknowledge ?? notify;
        state = store.LoadOrNew(); detecting = !state.FirstRunDone;
        queue.Completed += _ => Publish();
        queue.Failed += Failed;
    }

    public void StartUp(ApplyReason reason)
    {
        lock (gate)
        {
            if (disposed) return;
            if (reason == ApplyReason.Wake) restartRequested = true;
            QueueLocked(reason);
        }
        Publish();
    }
    public void SetPower(Power power) => Change(s => { if (s.Power == power) return false; s.Power = power; return true; });
    public void SetLook(Look look) => Change(s => { if (s.LastLook == look) return false; s.LastLook = look; return true; });
    public void SetIncluded(string key, bool included) => Change(s =>
    {
        var device = s.Devices.FirstOrDefault(d => d.Key == key);
        if (device == null || device.Included == included) return false;
        device.Included = included; return true;
    }, key);
    private void Change(Func<AppState, bool> change, string? inclusionKey = null)
    {
        try
        {
            lock (gate)
            {
                if (disposed) return;
                var previous = state.DeepCopy();
                try
                {
                    if (!change(state)) return;
                    saveState(state);
                    if (inclusionKey == null) { report = null; QueueLocked(ApplyReason.User); }
                    else
                    {
                        inclusionChanges.Add(inclusionKey);
                        var device = state.Devices.Single(d => d.Key == inclusionKey);
                        if (!device.Included && state.Power == Power.Off) restore.Add(inclusionKey);
                        else restore.Remove(inclusionKey);
                        QueueLocked(ApplyReason.Inclusion, all: false);
                    }
                }
                catch
                {
                    state = previous;
                    revision++; throw;
                }
            }
            Publish();
        }
        catch (Exception error)
        {
            // A persistence failure on the UI thread must not dispose a connection
            // while the apply worker is using it.
            SafeLog("state-error · " + error.GetType().Name);
            lock (gate) { connection = ConnectionStatus.Failed; }
            Publish();
        }
    }
    public void Rescan()
    {
        lock (gate)
        {
            if (disposed) return;
            restartRequested = true; detecting = true; report = null; QueueLocked(ApplyReason.Rescan);
        }
        Publish();
    }
    private void QueueLocked(ApplyReason trigger, bool all = true)
    {
        applyAll |= all;
        pendingUser |= trigger == ApplyReason.User;
        if (adminBusy != 0) return;
        var version = ++revision; connection = ConnectionStatus.Connecting;
        queue.Enqueue(token => Apply(version, trigger, token));
    }
    private void EnsureDetected(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool restart, refresh;
        AppState snapshot;
        lock (gate)
        {
            // Consume this request once. A cancelled detection keeps its connection;
            // only a new Wake/Rescan request or a dead connection replaces it.
            restart = restartRequested; restartRequested = false;
            refresh = restart || detecting || client == null;
            snapshot = state.DeepCopy();
        }
        if (restart && client != null && !existingServer)
        {
            // OwnedConnection logs the write wait through FileLog. A log failure
            // must not drop this Wake; the replacement server still has to start.
            try { CloseServer(); }
            catch (Exception closeError) { SafeLog("controller-close-error · " + closeError.GetType().Name); }
        }
        if (refresh)
        {
            lock (gate) { detecting = true; connection = ConnectionStatus.Connecting; }
            Publish(); token.ThrowIfCancellationRequested();
            if (client == null) RgbCall(() => { Connect(snapshot); return client; });
            token.ThrowIfCancellationRequested();
            var found = RgbCall(() => DetectionWait.WaitForStable(client!, new CancelClock(clock, token), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90)));
            token.ThrowIfCancellationRequested();
            var removed = false; var legacyPresent = false;
            if (!legacyTaskChecked)
            {
                legacyTaskChecked = true;
                if (!snapshot.LegacyTaskRemoved)
                {
                    // Task Scheduler can take seconds or deny deletion. Never hold the
                    // UI state lock, and retry failures only on the next app start.
                    try
                    {
                        legacyPresent = tasks.Exists(LegacyTask.Name);
                        if (legacyPresent) { tasks.Delete(LegacyTask.Name); removed = true; }
                    }
                    catch (Exception error) when (error is IOException or TimeoutException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
                    { SafeLog("legacy-task-delete-failed · " + error.GetType().Name); }
                }
            }
            bool shouldNotify;
            lock (gate)
            {
                // Detection has completed. Keep a successful legacy-task removal
                // even if a click arrived while Task Scheduler was running.
                // Merge into the newest state: UI changes made while detection ran must survive.
                state = FirstScan.Merge(state, found, DeviceKeys.Assign(found), legacyPresent);
                shouldNotify = removed && !state.LegacyTaskRemoved;
                state.LegacyTaskRemoved |= removed;
                try { saveState(state); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { SafeLog("state-error · " + error.GetType().Name); }
                devices = found.ToArray();
                detecting = false;
            }
            if (shouldNotify) dispatch(() => notify(text["legacy.removed"]));
            Publish();
        }
    }
    private ApplyReport Apply(int version, ApplyReason trigger, CancellationToken token)
    {
        string[] changedKeys = Array.Empty<string>(); bool all = false;
        ApplyReason reason = trigger;
        ApplyReport? previousReport = null;
        Exception? lastError = null;
        ApplyReport Attempt()
        {
            token.ThrowIfCancellationRequested();
            try
            {
                EnsureDetected(token);
                token.ThrowIfCancellationRequested();
                AppState snapshot; string[] restoreKeys;
                lock (gate)
                {
                    // Write intent survives a failed click independently of the
                    // current trigger's retry policy.
                    snapshot = state.DeepCopy(); restoreKeys = restore.ToArray();
                    changedKeys = inclusionChanges.ToArray(); all = applyAll;
                    reason = pendingUser ? ApplyReason.User : trigger;
                    previousReport = report;
                }
                var applier = new Applier(client!, log);
                foreach (var key in restoreKeys)
                {
                    if (snapshot.Devices.Any(d => d.Key == key && !d.Included))
                    {
                        token.ThrowIfCancellationRequested();
                        lock (gate) restore.Remove(key);
                        RgbCall(() =>
                        {
                            var restored = applier.RestoreDevice(snapshot, key);
                            if (applier.LastError != null) throw applier.LastError;
                            return restored;
                        });
                    }
                }
                if (!all)
                    foreach (var device in snapshot.Devices)
                        device.Included &= changedKeys.Contains(device.Key);
                token.ThrowIfCancellationRequested();
                var result = RgbCall(() =>
                {
                    var applied = applier.Apply(snapshot, reason);
                    if (applier.LastError != null) throw applier.LastError;
                    return applied;
                });
                lastError = null;
                return result;
            }
            catch (RgbFailure failure)
            {
                var error = failure.InnerException!;
                // Drop a broken connection before any retry wait or cancellation.
                // Queue cancellation suppresses Failed, so cleanup cannot rely on it.
                try { CloseServer(); }
                catch (Exception closeError) { SafeLog("controller-close-error · " + closeError.GetType().Name); }
                if (error is InvalidDataException or DecoderFallbackException) throw error;
                lastError = error;
                token.ThrowIfCancellationRequested();
                lock (gate) return new ApplyReport(state.Power, state.Devices.Where(d => d.Included)
                    .Select(d => new DeviceResult(d.Key, d.Name, DeviceOutcome.Failed, "error", null)).ToArray());
            }
        }
        var applied = trigger is ApplyReason.Startup or ApplyReason.Wake
            ? RetryRunner.Run(Attempt, new CancelClock(clock, token)) : Attempt();
        if (lastError != null) throw lastError;
        log.Info("apply · " + trigger + " · " + applied.Target + " · not-done=" + applied.NotDoneCount);
        lock (gate)
        {
            if (version == revision)
            {
                // Keep results for untouched devices when only inclusion changed.
                if (!all && previousReport?.Target == state.Power)
                    applied = new ApplyReport(state.Power, previousReport.Results
                        .Where(r => !changedKeys.Contains(r.Key) && state.Devices.Any(d => d.Key == r.Key && d.Included))
                        .Concat(applied.Results).ToArray());
                report = applied; connection = ConnectionStatus.Connected;
                // A completed attempt consumes the click, including per-device
                // Missing/NotPossible/Failed results. Only exceptions or a newer
                // request leave its intent pending for another application.
                pendingUser = false; applyAll = false; inclusionChanges.Clear();
            }
        }
        return applied;
    }
    private sealed class RgbFailure : Exception
    {
        public RgbFailure(Exception error) : base("OpenRGB call failed.", error) { }
    }
    private static T RgbCall<T>(Func<T> call)
    {
        try { return call(); }
        catch (Exception error) when (Applier.IsConnectionError(error) || error is ConnectFailedException)
        { throw new RgbFailure(error); }
    }
    private sealed class ControllerLog : ILog
    {
        private readonly ILog inner;
        public ControllerLog(ILog inner) => this.inner = inner;
        public void Info(string message)
        {
            try { inner.Info(message); }
            catch (Exception error)
            {
                try { inner.Info("state-error · log · " + error.GetType().Name); }
                catch (Exception) { }
            }
        }
    }
    private void Connect(AppState snapshot)
    {
        var request = snapshot.DeepCopy();
        if (request.AdminStep != AdminStepState.Done && programFilesInstalled()) request.AdminStep = AdminStepState.Done;
        existingServer = request.AdminStep == AdminStepState.Done;
        host = hostFactory(request);
        try { client = host.Connect(); }
        catch (ConnectFailedException) when (existingServer)
        {
            CloseServer(); log.Info("service-fallback · own-server"); existingServer = false;
            var fallback = snapshot.DeepCopy(); fallback.AdminStep = AdminStepState.None;
            host = hostFactory(fallback); client = host.Connect();
        }
    }
    private void Failed(Exception error)
    {
        SafeLog("controller-error · " + error.GetType().Name + (error is ConnectFailedException connect ? " · " + connect.ReasonCode : ""));
        try { CloseServer(); }
        catch (Exception closeError) { SafeLog("controller-close-error · " + closeError.GetType().Name); }
        lock (gate)
        {
            if (disposed) return;
            connection = ConnectionStatus.Failed; detecting = false;
            report = new ApplyReport(state.Power, state.Devices.Where(d => d.Included)
                .Select(d => new DeviceResult(d.Key, d.Name, DeviceOutcome.Failed, "error", null)).ToArray());
        }
        Publish();
    }
    private void SafeLog(string message) { try { log.Info(message); } catch (Exception) { } }
    private void Publish() => dispatch(() => { if (!disposed) Changed?.Invoke(); });
    private void CloseServer()
    {
        var current = host; host = null; client = null;
        current?.Dispose();
    }
    public void StartAdminStep()
    {
        lock (gate) { if (disposed || adminBusy != 0 || IsAdminMode()) return; }
        if (!confirmAdmin(text["admin.confirm"] + "\n\n" + text["admin.risk"])) return;
        lock (gate)
        {
            if (disposed || adminBusy != 0 || IsAdminMode()) return;
            adminBusy = 1;
            connection = ConnectionStatus.Connecting;
        }
        Publish();
        ThreadPool.QueueUserWorkItem(_ => FinishAdminStep());
    }

    private void FinishAdminStep()
    {
        try
        {
            queue.CancelAndWait();
            bool stopped;
            lock (gate) stopped = disposed;
            if (!stopped)
            {
                try { CloseServer(); }
                catch (Exception closeError) { SafeLog("controller-close-error · " + closeError.GetType().Name); }
                ElevationOutcome elevated = default;
                var ran = false;
                try
                {
                    elevated = elevation.Run(Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"),
                        "--admin-step --state " + Schtasks.Quote(stateFile));
                    ran = true;
                }
                catch (Exception error)
                {
                    SafeLog("admin-step-error · " + error.GetType().Name);
                    notify(text["admin.failed"]);
                }
                if (ran && elevated.Result == ElevationResult.Declined)
                {
                    SaveAdmin(AdminStepState.Declined);
                    SafeLog("admin-step · declined");
                }
                else if (ran && elevated.Result == ElevationResult.Succeeded)
                {
                    SaveAdmin(AdminStepState.Done);
                    SafeLog("admin-step · done");
                }
                else if (ran)
                {
                    SafeLog("admin-step · failed · exit " + elevated.ExitCode);
                    notify(elevated.ExitCode == AdminExit.PawnIoMissing ? text["admin.needPawnIo"] : text["admin.failed"]);
                }
            }
        }
        catch (Exception error)
        {
            SafeLog("admin-step-error · " + error.GetType().Name);
            try { notify(text["admin.failed"]); } catch (Exception) { }
        }
        finally { lock (gate) adminBusy = 0; }
        bool alive;
        lock (gate) alive = !disposed;
        if (alive) Rescan();
    }

    private bool IsAdminMode() => state.AdminStep == AdminStepState.Done || programFilesInstalled();
    private void SaveAdmin(AdminStepState value)
    {
        lock (gate)
        {
            var next = state.DeepCopy();
            next.AdminStep = value;
            try { saveState(next); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                SafeLog("state-error · " + error.GetType().Name);
                return;
            }
            state.AdminStep = value;
        }
        Publish();
    }

    public void Uninstall()
    {
        lock (gate)
        {
            if (adminBusy != 0)
            {
                notify(text["admin.busy"]);
                return;
            }
        }
        var current = State;
        var installed = programFilesInstalled();
        var message = text["uninstall.confirm"] + (current.AdminStep == AdminStepState.Done || installed ? "\n\n" + text["uninstall.confirmAdmin"] : "");
        if (!confirm(message)) return;
        var uninstall = new Uninstaller(tasks, elevation, log, runHidden, Dispose,
            () => acknowledge(text["uninstall.done"]));
        if (uninstall.Run(current, AppPaths.InstallDir, Path.Combine(AppPaths.InstallDir, "LEDSwitch.exe"), installed) == UninstallOutcome.Done)
        { ExitRequested?.Invoke(); }
        else { notify(text["uninstall.failed"]); if (disposed) ExitRequested?.Invoke(); }
    }
    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; }
        queue.Dispose(); CloseServer();
    }
    private sealed class CancelClock : IClock
    {
        private readonly IClock inner; private readonly CancellationToken token;
        public CancelClock(IClock inner, CancellationToken token) { this.inner = inner; this.token = token; }
        public DateTime Now => inner.Now;
        public void Sleep(TimeSpan time)
        {
            token.ThrowIfCancellationRequested();
            if (inner is SystemClock) token.WaitHandle.WaitOne(time);
            else inner.Sleep(time);
            token.ThrowIfCancellationRequested();
        }
    }
}
