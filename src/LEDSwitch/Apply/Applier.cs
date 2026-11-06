using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.State;

namespace LEDSwitch.Apply;

public enum ApplyReason { User, Startup, Wake, Rescan, Inclusion }
public enum DeviceOutcome { Done, NotPossible, Missing, Failed }

public sealed record DeviceResult(string Key, string Name, DeviceOutcome Outcome, string ReasonCode, string? NoteCode);

public sealed record ApplyReport(Power Target, IReadOnlyList<DeviceResult> Results)
{
    public bool AllDone => NotDoneCount == 0;
    public int NotDoneCount => Results.Count(result => result.Outcome != DeviceOutcome.Done);
    public bool HasRetryable => Results.Any(result => result.Outcome is DeviceOutcome.Missing or DeviceOutcome.Failed);
}

public sealed class Applier
{
    private readonly IRgbClient client;
    private readonly ILog log;
    internal Exception? LastError { get; private set; }
    public Applier(IRgbClient client, ILog log) { this.client = client; this.log = log; }

    public ApplyReport Apply(AppState state, ApplyReason reason)
    {
        LastError = null;
        if (reason != ApplyReason.User && state.Power == Power.On && state.LastLook == null)
        {
            log.Info("apply-skip · on-without-look · mode-writes=0 · led-writes=0");
            return new ApplyReport(state.Power, Array.Empty<DeviceResult>());
        }
        var included = state.Devices.Where(device => device.Included).ToArray();
        Dictionary<string, DeviceInfo> snapshot;
        try { snapshot = Snapshot(); }
        catch (Exception error) when (IsConnectionError(error))
        {
            LastError = error;
            return new ApplyReport(state.Power, included.Select(device => Result(device, DeviceOutcome.Failed, "error")).ToArray());
        }

        var changed = client.DeviceListChanged;
        var results = new List<DeviceResult>();
        foreach (var saved in included)
        {
            if (changed || !snapshot.TryGetValue(saved.Key, out var device))
            {
                results.Add(Result(saved, DeviceOutcome.Missing, "missing"));
                continue;
            }
            var action = state.Power == Power.Off ? OffPlanner.Plan(device) : OnPlanner.Plan(device, state.LastLook, saved.Original);
            try { results.Add(ApplyOne(saved, device, action, snapshot, out changed)); }
            catch (Exception error) when (IsConnectionError(error))
            {
                LastError = error;
                results.Add(Result(saved, DeviceOutcome.Failed, "error", action.NoteCode));
                // A failed verification read leaves the remaining device indices unconfirmed.
                changed = true;
            }
        }
        return new ApplyReport(state.Power, results.ToArray());
    }

    public DeviceResult RestoreDevice(AppState state, string key)
    {
        LastError = null;
        var saved = state.Devices.FirstOrDefault(device => device.Key == key);
        if (saved == null) return new DeviceResult(key, "", DeviceOutcome.Missing, "missing", null);
        try
        {
            var snapshot = Snapshot();
            if (client.DeviceListChanged || !snapshot.TryGetValue(key, out var device))
                return Result(saved, DeviceOutcome.Missing, "missing");
            return ApplyOne(saved, device, OnPlanner.Plan(device, null, saved.Original), snapshot, out _);
        }
        catch (Exception error) when (IsConnectionError(error))
        { LastError = error; return Result(saved, DeviceOutcome.Failed, "error"); }
    }

    private DeviceResult ApplyOne(DeviceState saved, DeviceInfo device, DeviceAction action,
        IReadOnlyDictionary<string, DeviceInfo> snapshot, out bool changed)
    {
        changed = false;
        if (action.Kind == ActionKind.NotPossible)
            return Result(saved, DeviceOutcome.NotPossible, action.ReasonCode, action.NoteCode);
        var mode = device.Modes.FirstOrDefault(candidate => candidate.Index == action.ModeIndex);
        if (mode == null) return Result(saved, DeviceOutcome.Failed, "verify-failed", action.NoteCode);
        IReadOnlyList<Rgb> colors = action.RestoreModeColors ?? mode.Colors;
        if (action.Color.HasValue && mode.ColorMode == ColorMode.ModeSpecific)
            colors = Enumerable.Repeat(action.Color.Value, checked((int)Math.Max(mode.ColorsMin, 1u))).ToArray();
        var target = mode with
        {
            Colors = colors,
            Brightness = mode.Flags.HasFlag(ModeFlags.HasBrightness) ? action.Brightness ?? mode.Brightness : mode.Brightness,
            Speed = action.Speed ?? mode.Speed,
            Direction = action.Direction ?? mode.Direction
        };
        var skipMode = mode.Flags.HasFlag(ModeFlags.AutomaticSave) && device.ActiveModeIndex == mode.Index
            && SameModeValues(mode, target);
        var wrote = !skipMode;
        if (!skipMode) client.UpdateMode(device.Index, target);
        if (client.DeviceListChanged)
        {
            changed = true;
            return Result(saved, DeviceOutcome.Missing, "missing", action.NoteCode);
        }
        if (mode.ColorMode == ColorMode.PerLed || string.Equals(mode.Name, "Direct", StringComparison.OrdinalIgnoreCase))
        {
            var ledColors = action.RestoreLedColors;
            if (action.Color.HasValue) ledColors = Enumerable.Repeat(action.Color.Value, device.LedColors.Count).ToArray();
            if (ledColors != null && (!skipMode || !ledColors.SequenceEqual(device.LedColors)))
            {
                client.UpdateLeds(device.Index, ledColors);
                wrote = true;
            }
        }
        if (client.DeviceListChanged)
        {
            changed = true;
            return Result(saved, DeviceOutcome.Missing, "missing", action.NoteCode);
        }

        if (!wrote) return Result(saved, DeviceOutcome.Done, action.ReasonCode, action.NoteCode);
        var observed = Snapshot();
        changed = client.DeviceListChanged || !SameIndices(snapshot, observed);
        if (changed) return Result(saved, DeviceOutcome.Missing, "missing", action.NoteCode);
        var galaxV1 = device.Kind == DeviceKind.Gpu && device.Description == "GALAX / KFA2 RTX GPU";
        return observed[saved.Key].ActiveModeIndex == mode.Index || galaxV1
            ? Result(saved, DeviceOutcome.Done, action.ReasonCode, action.NoteCode)
            : Result(saved, DeviceOutcome.Failed, "verify-failed", action.NoteCode);
    }

    private Dictionary<string, DeviceInfo> Snapshot()
    {
        var devices = client.GetDevices();
        var keys = DeviceKeys.Assign(devices);
        var result = new Dictionary<string, DeviceInfo>(StringComparer.Ordinal);
        for (var i = 0; i < devices.Count; i++) result.Add(keys[i], devices[i]);
        return result;
    }

    private static bool SameIndices(IReadOnlyDictionary<string, DeviceInfo> before, IReadOnlyDictionary<string, DeviceInfo> after)
        => before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out var device) && device.Index == pair.Value.Index);

    private static bool SameModeValues(ModeInfo current, ModeInfo target)
        => (current.ColorMode != ColorMode.ModeSpecific || current.Colors.SequenceEqual(target.Colors))
            && (!current.Flags.HasFlag(ModeFlags.HasBrightness) || current.Brightness == target.Brightness)
            && (!current.Flags.HasFlag(ModeFlags.HasSpeed) || current.Speed == target.Speed)
            && current.Direction == target.Direction;

    private DeviceResult Result(DeviceState saved, DeviceOutcome outcome, string reason, string? note = null)
    {
        log.Info(saved.Name + " · " + reason + " · " + outcome + (note == null ? "" : " · " + note));
        return new DeviceResult(saved.Key, saved.Name, outcome, reason, note);
    }

    internal static bool IsConnectionError(Exception error)
        => error is IOException or SocketException or TimeoutException or ObjectDisposedException
            or InvalidDataException or DecoderFallbackException;
}
