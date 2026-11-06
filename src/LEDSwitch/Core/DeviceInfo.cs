using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LEDSwitch.Core;

public enum DeviceKind
{
    Unknown = -1, Motherboard = 0, Dram = 1, Gpu = 2, Cooler = 3, LedStrip = 4,
    Keyboard = 5, Mouse = 6, MouseMat = 7, Headset = 8, HeadsetStand = 9,
    Gamepad = 10, Light = 11, Speaker = 12, Virtual = 13, Storage = 14, Case = 15
}

public static class DeviceKinds
{
    public static DeviceKind FromOpenRgb(int type)
        => type >= 0 && type <= 15 ? (DeviceKind)type : DeviceKind.Unknown;
}

[Flags]
public enum ModeFlags : uint
{
    HasSpeed = 1, HasDirectionLR = 2, HasDirectionUD = 4, HasDirectionHV = 8,
    HasBrightness = 16, HasPerLedColor = 32, HasModeSpecificColor = 64,
    HasRandomColor = 128, ManualSave = 256, AutomaticSave = 512
}

public enum ColorMode { None = 0, PerLed = 1, ModeSpecific = 2, Random = 3 }

public readonly struct Rgb : IEquatable<Rgb>
{
    public byte R { get; }
    public byte G { get; }
    public byte B { get; }
    public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
    public static readonly Rgb Black = new(0, 0, 0);
    public static Rgb FromHex(string rrggbb)
    {
        if (rrggbb == null) throw new ArgumentNullException(nameof(rrggbb));
        var value = rrggbb.StartsWith("#", StringComparison.Ordinal) ? rrggbb.Substring(1) : rrggbb;
        if (value.Length != 6) throw new FormatException("Expected six hexadecimal digits.");
        return new Rgb(byte.Parse(value.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
    public bool Equals(Rgb other) => R == other.R && G == other.G && B == other.B;
    public override bool Equals(object? obj) => obj is Rgb other && Equals(other);
    public override int GetHashCode() => (R << 16) | (G << 8) | B;
    public override string ToString() => ToHex();
}

public sealed record ModeInfo(int Index, string Name, int Value, ModeFlags Flags,
    uint SpeedMin, uint SpeedMax, uint BrightnessMin, uint BrightnessMax,
    uint ColorsMin, uint ColorsMax, uint Speed, uint Brightness,
    uint Direction, ColorMode ColorMode, IReadOnlyList<Rgb> Colors);

public sealed record DeviceInfo(int Index, string Name, string Vendor, string Description,
    string Serial, string Location, DeviceKind Kind, int ActiveModeIndex,
    IReadOnlyList<ModeInfo> Modes, IReadOnlyList<Rgb> LedColors)
{
    public ModeInfo? FindMode(string name)
        => Modes.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
}
