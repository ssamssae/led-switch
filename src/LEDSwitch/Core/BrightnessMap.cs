using System;

namespace LEDSwitch.Core;

public static class BrightnessMap
{
    private static int Clamp(int percent) => Math.Max(0, Math.Min(100, percent));
    public static uint ToDevice(ModeInfo mode, int percent)
    {
        var span = Math.Max((double)mode.BrightnessMax - mode.BrightnessMin, 0);
        return mode.BrightnessMin + (uint)Math.Round(span * Clamp(percent) / 100, MidpointRounding.AwayFromZero);
    }
    public static Rgb Scale(Rgb color, int percent)
    {
        var p = Clamp(percent);
        return new Rgb((byte)((color.R * p + 50) / 100),
            (byte)((color.G * p + 50) / 100), (byte)((color.B * p + 50) / 100));
    }
}
