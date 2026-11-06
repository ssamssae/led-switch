using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;

namespace LEDSwitch.Cli;

public sealed record CliEnvironment(string AppDir, StateStore Store, Func<IServerHost> HostFactory,
    Func<bool> LegacyTaskPresent, ILog Log, IClock Clock);

public static class CliRunner
{
    public static int Run(ProgramMode mode, CliEnvironment env)
    {
        if (mode is not (ProgramMode.CliOff or ProgramMode.CliOn)) return 3;
        if (!File.Exists(Path.Combine(env.AppDir, "OpenRGB", "OpenRGB.exe")))
        {
            env.Log.Info("not-unzipped");
            return 4;
        }
        try
        {
            using var host = env.HostFactory();
            var client = host.Connect();
            var devices = DetectionWait.WaitForStable(client, env.Clock, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90));
            if (devices.Count == 0) { env.Log.Info("no-devices"); return 2; }
            var state = FirstScan.Merge(env.Store.LoadOrNew(), devices, DeviceKeys.Assign(devices), env.LegacyTaskPresent());
            state.Power = mode == ProgramMode.CliOff ? Power.Off : Power.On;
            // Keep the original before the first device write, including a partial or failed apply.
            env.Store.Save(state);
            var applier = new Applier(client, env.Log);
            var report = RetryRunner.Run(() =>
            {
                var result = applier.Apply(state, ApplyReason.User);
                var error = applier.LastError;
                if (error is InvalidDataException or DecoderFallbackException) throw error;
                return result;
            }, env.Clock);
            return report.AllDone ? 0 : 1;
        }
        catch (ConnectFailedException error) { env.Log.Info("connect-failed · " + error.ReasonCode); return 2; }
        catch (Exception error) when (error is IOException or SocketException or TimeoutException or UnauthorizedAccessException
            or InvalidDataException or DecoderFallbackException)
        {
            env.Log.Info("cli-error · " + error.GetType().Name);
            return 2;
        }
    }
}
