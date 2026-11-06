using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;

namespace LEDSwitch.Service;

public sealed class ServiceMode
{
    private readonly Func<IServerHost> hostFactory;
    private readonly Func<AppState> readState;
    private readonly ILog log;
    private readonly IClock clock;
    private readonly IServiceSignals signals;
    private readonly Func<bool> prepareServer;
    private IServerHost? host;
    private IRgbClient? client;

    public ServiceMode(Func<IServerHost> hostFactory, Func<AppState> readState, ILog log, IClock clock, IServiceSignals signals, Func<bool>? prepareServer = null)
    {
        this.hostFactory = hostFactory; this.readState = readState; this.log = log; this.clock = clock; this.signals = signals;
        this.prepareServer = prepareServer ?? (() => true);
    }

    public int Run(CancellationToken cancellationToken)
    {
        var claim = signals.TryAcquireService();
        if (claim == ServiceClaim.AlreadyRunning)
        {
            try { signals.Signal(InstanceSignal.Reapply); }
            catch (Exception error) { SafeLog("service-signal-error · " + error.GetType().Name); }
            SafeLog("service-already-running · reapply");
            return 0;
        }
        if (claim == ServiceClaim.Preempted)
        {
            SafeLog(signals.AcquireFailure == null ? "service-preempted" : "service-preempted · " + signals.AcquireFailure);
            return 2;
        }
        try
        {
            Apply(ApplyReason.Startup, cancellationToken);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var signal = signals.Wait(cancellationToken);
                if (signal == null || signal == InstanceSignal.Quit)
                {
                    CloseServer();
                    SafeLog("service-stop");
                    return 0;
                }
                if (signal == InstanceSignal.Reapply) Apply(ApplyReason.Wake, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            CloseServer();
            return 0;
        }
        catch (Exception error)
        {
            SafeLog("service-error · " + error.GetType().Name);
            CloseServer();
            return 2;
        }
    }

    private void Apply(ApplyReason reason, CancellationToken cancellationToken)
    {
        var restart = true;
        ApplyReport Attempt()
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (restart || client == null)
                {
                    CloseServer();
                    restart = false;
                    if (!prepareServer())
                    {
                        SafeLog("service-error · config-reparse");
                        throw new InvalidOperationException("config-reparse");
                    }
                    host = hostFactory();
                    client = host.Connect();
                    DetectionWait.WaitForStable(client, clock, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90));
                }
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception error) when (IsRgb(error))
            {
                CloseServer();
                if (error is InvalidDataException or DecoderFallbackException) throw;
                return Failed(SafeRead());
            }

            AppState state;
            try { state = readState(); }
            catch (Exception error)
            {
                // A locked state file is not a broken OpenRGB connection.
                SafeLog("state-error · " + error.GetType().Name);
                return new ApplyReport(Power.Off, Array.Empty<DeviceResult>());
            }

            try
            {
                var applier = new Applier(client!, log);
                var report = applier.Apply(state, reason);
                if (applier.LastError != null) throw applier.LastError;
                SafeLog("service-apply · " + reason + " · " + report.Target + " · not-done=" + report.NotDoneCount);
                return report;
            }
            catch (Exception error) when (IsRgb(error))
            {
                CloseServer();
                if (error is InvalidDataException or DecoderFallbackException) throw;
                return Failed(state);
            }
        }

        try
        {
            if (reason is ApplyReason.Startup or ApplyReason.Wake)
                RetryRunner.Run(Attempt, clock);
            else Attempt();
        }
        catch (Exception error) when (error is InvalidDataException or DecoderFallbackException)
        { SafeLog("service-error · " + error.GetType().Name); }
    }

    private static bool IsRgb(Exception error) => Applier.IsConnectionError(error) || error is ConnectFailedException;

    private AppState SafeRead()
    {
        try { return readState(); }
        catch (Exception error)
        {
            SafeLog("state-error · " + error.GetType().Name);
            return new AppState();
        }
    }

    private static ApplyReport Failed(AppState state) => new(state.Power, state.Devices.Where(device => device.Included)
        .Select(device => new DeviceResult(device.Key, device.Name, DeviceOutcome.Failed, "error", null)).ToArray());

    private void CloseServer()
    {
        var current = host; host = null; client = null;
        if (current == null) return;
        try { current.Dispose(); }
        catch (Exception error) { SafeLog("service-close-error · " + error.GetType().Name); }
    }

    private void SafeLog(string message) { try { log.Info(message); } catch (Exception) { } }
}
