using System;
using System.Collections.Generic;

namespace LEDSwitch.Core;

public static class Palette
{
    public static IReadOnlyList<Rgb> Colors { get; } = Array.AsReadOnly(new[]
    {
        Rgb.FromHex("FFFFFF"), Rgb.FromHex("FF453A"), Rgb.FromHex("FF9F0A"), Rgb.FromHex("FFD60A"),
        Rgb.FromHex("32D74B"), Rgb.FromHex("64D2FF"), Rgb.FromHex("0A84FF"), Rgb.FromHex("BF5AF2")
    });
}
