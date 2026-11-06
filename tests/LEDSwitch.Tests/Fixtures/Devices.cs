using System.Collections.Generic;
using LEDSwitch.Core;

namespace LEDSwitch.Tests.Fixtures;

public static class Devices
{
    public static ModeInfo Mode(string name, int index, ModeFlags flags = ModeFlags.HasPerLedColor,
        ColorMode colorMode = ColorMode.PerLed, uint maxBrightness = 100)
        => new(index, name, index, flags, 0, 10, 0, maxBrightness, 1, 1, 5, maxBrightness,
            0, colorMode, new[] { new Rgb(255, 0, 0) });

    public static DeviceInfo Device(string name, DeviceKind kind, IReadOnlyList<ModeInfo> modes,
        string? description = null, int active = 0, string location = "", string vendor = "")
        => new(0, name, vendor, description ?? name, "", location, kind, active, modes,
            new[] { new Rgb(255, 0, 0) });

    public static readonly DeviceInfo ApolloMsi3060Ti = Device("MSI GeForce RTX 3060 Ti Gaming X LHR",
        DeviceKind.Gpu, new[] {
            new ModeInfo(0, "Direct", 19, (ModeFlags)304, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(1, "Rainbow", 8, (ModeFlags)273, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)0, new[] { Rgb.Black }),
            new ModeInfo(2, "Raindrop", 26, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(3, "Magic", 7, (ModeFlags)273, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)0, new[] { Rgb.Black }),
            new ModeInfo(4, "Patrolling", 5, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(5, "Streaming", 6, (ModeFlags)273, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)0, new[] { Rgb.Black }),
            new ModeInfo(6, "Lightning", 21, (ModeFlags)273, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)0, new[] { Rgb.Black }),
            new ModeInfo(7, "Wave", 31, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(8, "Meteor", 22, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(9, "Stack", 13, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(10, "Rhythm", 11, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(11, "Flowing", 9, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(12, "Whirling", 15, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(13, "Twisting", 17, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(14, "Laminating", 29, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(15, "Fadein", 20, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(16, "Breathing", 4, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(17, "Flashing", 2, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(18, "Doubleflashing", 3, (ModeFlags)305, 0, 10, 0, 5, 1, 1, 5, 5, 0, (ColorMode)1, new[] { Rgb.Black }),
            new ModeInfo(19, "Off", 1, (ModeFlags)256, 0, 10, 0, 0, 1, 1, 5, 5, 0, (ColorMode)0, new[] { Rgb.Black }),
        }, active: 19, vendor: "MSI");
    public static readonly DeviceInfo ZeusGalax2070 = Device("GALAX GeForce RTX 2070 SUPER EX Gamer Black",
        DeviceKind.Gpu, new[] { Mode("Direct", 0), Mode("Breathing", 1), Mode("Rainbow", 2, 0, ColorMode.None), Mode("Cycle Breathing", 3) },
        "GALAX / KFA2 RTX GPU", vendor: "GALAX");
    public static readonly DeviceInfo ZeusMsiX570 = Device("MSI MPG X570 GAMING EDGE WIFI (MS-7C37)", DeviceKind.Motherboard,
        new[] { Mode("Direct", 0), Mode("Static", 1, ModeFlags.HasModeSpecificColor | ModeFlags.HasBrightness, ColorMode.ModeSpecific),
            Mode("Breathing", 2), Mode("Rainbow", 3, 0, ColorMode.None) }, active: 1);
    public static readonly DeviceInfo RazerDeathAdderV2Pro = Device("Razer DeathAdder V2 Pro", DeviceKind.Mouse,
        new[] { Mode("Off", 0, 0, ColorMode.None), Mode("Static", 1) });
    public static readonly DeviceInfo MsiGpuV2 = Device("MSI GPU", DeviceKind.Gpu,
        new[] { Mode("Off", 0, 0, ColorMode.None), Mode("Direct", 1) }, "MSI GPU V2 Device");
    public static readonly DeviceInfo StaticOnly = Device("Static strip", DeviceKind.LedStrip,
        new[] { Mode("Static", 0, ModeFlags.HasModeSpecificColor, ColorMode.ModeSpecific) });
    public static readonly DeviceInfo RainbowOnly = Device("Rainbow strip", DeviceKind.LedStrip,
        new[] { Mode("Rainbow", 0, 0, ColorMode.None) });
    public static readonly DeviceInfo CorsairDramA = Device("Corsair DRAM", DeviceKind.Dram,
        StaticOnly.Modes, location: "I2C: PIIX4, address 0x58");
    public static readonly DeviceInfo CorsairDramB = CorsairDramA with { Location = "I2C: PIIX4, address 0x59" };
}
