using System;
using System.Linq;

namespace LEDSwitch.Core;

public static class OnPlanner
{
    public static readonly string[] RainbowModeNames = { "Rainbow Wave", "Rainbow", "Spectrum Cycle", "Color Cycle" };

    public static DeviceAction Plan(DeviceInfo device, Look? chosen, OriginalLook? original)
    {
        if (chosen == null || chosen.Effect == Effect.Original) return Restore(device, original);
        if (chosen.ColorIndex < 0 || chosen.ColorIndex >= Palette.Colors.Count)
            throw new ArgumentOutOfRangeException(nameof(chosen), "Unknown palette color.");
        if (chosen.Effect == Effect.Solid) return Solid(device, Palette.Colors[chosen.ColorIndex], chosen.Brightness);
        if (chosen.Effect == Effect.Breathing)
        {
            var breathing = device.FindMode("Breathing");
            return breathing != null ? ColorAction(breathing, Palette.Colors[chosen.ColorIndex], chosen.Brightness, "breathing")
                : Solid(device, Palette.Colors[chosen.ColorIndex], chosen.Brightness) with { NoteCode = "effect-unsupported:breathing" };
        }
        if (chosen.Effect == Effect.Rainbow)
        {
            var rainbow = FindRainbow(device);
            return rainbow != null ? ColorAction(rainbow, null, chosen.Brightness, "rainbow")
                : Solid(device, Palette.Colors[chosen.ColorIndex], chosen.Brightness) with { NoteCode = "effect-unsupported:rainbow" };
        }
        return Impossible("no-on-mode");
    }

    private static ModeInfo? FindRainbow(DeviceInfo device)
        => RainbowModeNames.Select(device.FindMode).FirstOrDefault(mode => mode != null);

    private static DeviceAction Restore(DeviceInfo device, OriginalLook? original)
    {
        var mode = original?.Trusted == true ? device.FindMode(original.ModeName) : null;
        if (mode != null && original != null)
        {
            var modeColors = original.ModeColorsHex.Select(Rgb.FromHex).ToArray();
            var ledColors = original.LedColorsHex.Select(Rgb.FromHex).ToArray();
            if (ledColors.Length != device.LedColors.Count)
                ledColors = Enumerable.Repeat(ledColors.Length > 0 ? ledColors[0] : Palette.Colors[0], device.LedColors.Count).ToArray();
            return new DeviceAction(ActionKind.ApplyMode, mode.Index, null,
                mode.Flags.HasFlag(ModeFlags.HasBrightness) ? original.Brightness : null, "original",
                RestoreModeColors: modeColors, RestoreLedColors: ledColors, Speed: original.Speed, Direction: original.Direction);
        }
        var rainbow = FindRainbow(device);
        if (rainbow != null)
            return ColorAction(rainbow, null, 100, "rainbow") with { NoteCode = "original-unknown-rainbow" };
        var white = Solid(device, Palette.Colors[0], 100);
        return white.Kind == ActionKind.ApplyMode ? white with { NoteCode = "original-unknown-white" } : Impossible("no-on-mode");
    }

    private static DeviceAction Solid(DeviceInfo device, Rgb color, int brightness)
    {
        var mode = device.FindMode("Static");
        if (mode == null || mode.ColorMode is not (ColorMode.ModeSpecific or ColorMode.PerLed))
        {
            mode = device.FindMode("Direct");
            if (mode?.ColorMode != ColorMode.PerLed) return Impossible("no-solid-mode");
        }
        return ColorAction(mode, color, brightness, "solid");
    }

    private static DeviceAction ColorAction(ModeInfo mode, Rgb? color, int brightness, string reason)
    {
        var hasBrightness = mode.Flags.HasFlag(ModeFlags.HasBrightness);
        if (mode.ColorMode is not (ColorMode.ModeSpecific or ColorMode.PerLed)) color = null;
        if (color.HasValue && !hasBrightness) color = BrightnessMap.Scale(color.Value, brightness);
        return new DeviceAction(ActionKind.ApplyMode, mode.Index, color,
            hasBrightness ? BrightnessMap.ToDevice(mode, brightness) : null, reason);
    }

    private static DeviceAction Impossible(string reason) => new(ActionKind.NotPossible, -1, null, null, reason);
}
