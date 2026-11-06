using System.Text.RegularExpressions;

namespace LEDSwitch.Core;

public static class OffPlanner
{
    public static DeviceAction Plan(DeviceInfo device)
    {
        var direct = device.FindMode("Direct");
        if (device.Kind == DeviceKind.Gpu && direct != null
            && Regex.IsMatch(device.Name, @"\bMSI\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            && device.Description != "MSI GPU V2 Device")
            return Black(direct, "msi-gpu-v1-direct-black");
        var off = device.FindMode("Off");
        if (off != null) return new DeviceAction(ActionKind.ApplyMode, off.Index, null, null, "off-mode");
        if (direct != null) return Black(direct, "direct-black");
        var solid = device.FindMode("Static");
        return solid != null ? Black(solid, "static-black")
            : new DeviceAction(ActionKind.NotPossible, -1, null, null, "no-off-mode");
    }

    private static DeviceAction Black(ModeInfo mode, string reason)
        => new(ActionKind.ApplyMode, mode.Index, Rgb.Black,
            mode.Flags.HasFlag(ModeFlags.HasBrightness) ? mode.BrightnessMin : null, reason);
}
