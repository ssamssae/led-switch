using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
using LEDSwitch.Core;

namespace LEDSwitch.State;

public sealed class StateStore
{
    private readonly string path;
    private readonly IClock clock;
    private readonly object gate = new();
    public StateStore(string path, IClock clock) { this.path = Path.GetFullPath(path); this.clock = clock; }

    public bool TryReadOnly(out AppState state, out string? problem)
    {
        state = new AppState();
        problem = null;
        var directory = Path.GetDirectoryName(path);
        if (ReparsePoint.Is(path) || ReparsePoint.Is(directory))
        {
            problem = "reparse";
            return false;
        }
        lock (gate)
        {
            if (!File.Exists(path)) return true;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var loaded = new DataContractJsonSerializer(typeof(AppState)).ReadObject(stream) as AppState;
                Validate(loaded);
                state = loaded!;
                return true;
            }
            catch (Exception error) when (error is SerializationException or XmlException or FormatException
                or ArgumentException or IOException or UnauthorizedAccessException)
            {
                problem = "corrupt";
                return false;
            }
        }
    }

    public AppState LoadOrNew()
    {
        lock (gate)
        {
            if (!File.Exists(path)) return new AppState();
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var state = new DataContractJsonSerializer(typeof(AppState)).ReadObject(stream) as AppState;
                Validate(state);
                return state!;
            }
            catch (Exception error) when (error is SerializationException or XmlException or FormatException or ArgumentException)
            {
                var backup = path + ".bad-" + clock.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                var destination = backup;
                for (var suffix = 1; File.Exists(destination); suffix++) destination = backup + "." + suffix;
                File.Move(path, destination);
                return new AppState();
            }
        }
    }

    public void Save(AppState state)
    {
        lock (gate)
        {
            Validate(state);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(AppState)).WriteObject(stream, state);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    private static void Validate(AppState? state)
    {
        if (state == null || state.Version != 1 || state.Devices == null
            || !Enum.IsDefined(typeof(Power), state.Power) || !Enum.IsDefined(typeof(AdminStepState), state.AdminStep))
            throw new SerializationException("Invalid state structure.");
        if (state.LastLook != null && (!Enum.IsDefined(typeof(Effect), state.LastLook.Effect)
            || state.LastLook.ColorIndex < 0 || state.LastLook.ColorIndex > 7
            || state.LastLook.Brightness < 0 || state.LastLook.Brightness > 100))
            throw new SerializationException("Invalid saved look.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var device in state.Devices)
        {
            if (device == null || string.IsNullOrEmpty(device.Key) || device.Name == null || !keys.Add(device.Key))
                throw new SerializationException("Invalid saved device.");
            var original = device.Original;
            if (original == null) continue;
            if (original.ModeName == null || original.ModeColorsHex == null || original.LedColorsHex == null)
                throw new SerializationException("Invalid original look.");
            foreach (var hex in original.ModeColorsHex) Rgb.FromHex(hex);
            foreach (var hex in original.LedColorsHex) Rgb.FromHex(hex);
        }
    }
}
