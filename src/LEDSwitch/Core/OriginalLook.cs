using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace LEDSwitch.Core;

[DataContract]
public sealed class OriginalLook
{
    [DataMember] public string ModeName = "";
    [DataMember] public List<string> ModeColorsHex = new();
    [DataMember] public List<string> LedColorsHex = new();
    [DataMember] public uint Speed, Brightness, Direction;
    [DataMember] public bool Trusted;
}

public static class OriginalCapture
{
    public static OriginalLook Capture(DeviceInfo device, bool legacyOffTaskPresent)
    {
        var mode = device.Modes.FirstOrDefault(m => m.Index == device.ActiveModeIndex);
        if (mode == null) return new OriginalLook();
        var original = new OriginalLook
        {
            ModeName = mode.Name, ModeColorsHex = mode.Colors.Select(c => c.ToHex()).ToList(),
            LedColorsHex = device.LedColors.Select(c => c.ToHex()).ToList(),
            Speed = mode.Speed, Brightness = mode.Brightness, Direction = mode.Direction,
            Trusted = !legacyOffTaskPresent && !string.Equals(mode.Name, "Off", StringComparison.OrdinalIgnoreCase)
                && !(device.Kind == DeviceKind.Gpu && device.Description == "GALAX / KFA2 RTX GPU")
                && !(mode.Flags.HasFlag(ModeFlags.HasBrightness) && mode.Brightness <= mode.BrightnessMin)
        };
        var colors = mode.ColorMode == ColorMode.PerLed ? device.LedColors
            : mode.ColorMode == ColorMode.ModeSpecific ? mode.Colors : null;
        if (colors != null && (colors.Count == 0 || colors.All(c => c.Equals(Rgb.Black)))) original.Trusted = false;
        return original;
    }
}
