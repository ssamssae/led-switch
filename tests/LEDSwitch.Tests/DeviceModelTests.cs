using System;
using LEDSwitch.Core;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class DeviceModelTests
{
    [Theory]
    [InlineData(DeviceKind.Motherboard, true)]
    [InlineData(DeviceKind.Dram, true)]
    [InlineData(DeviceKind.Gpu, true)]
    [InlineData(DeviceKind.Cooler, true)]
    [InlineData(DeviceKind.LedStrip, true)]
    [InlineData(DeviceKind.Storage, true)]
    [InlineData(DeviceKind.Case, true)]
    [InlineData(DeviceKind.Mouse, false)]
    [InlineData(DeviceKind.Keyboard, false)]
    [InlineData(DeviceKind.Headset, false)]
    [InlineData(DeviceKind.MouseMat, false)]
    [InlineData(DeviceKind.Light, false)]
    [InlineData(DeviceKind.Unknown, false)]
    public void Default_inclusion_is_pc_parts_only(DeviceKind kind, bool included)
        => Assert.Equal(included, DefaultInclusion.IsIncludedByDefault(kind));

    [Fact]
    public void Keys_differ_for_same_name_different_location()
    {
        var keys = DeviceKeys.Assign(new[] { Devices.CorsairDramA, Devices.CorsairDramB });
        Assert.NotEqual(keys[0], keys[1]);
        Assert.Contains("0x58", keys[0]);
        Assert.Contains("0x59", keys[1]);
    }

    [Fact]
    public void Identical_devices_get_numbered_keys()
    {
        var device = Devices.CorsairDramA;
        var keys = DeviceKeys.Assign(new[] { device, device, device });
        Assert.Equal("1|Corsair DRAM|I2C: PIIX4, address 0x58|", keys[0]);
        Assert.Equal(keys[0] + "#2", keys[1]);
        Assert.Equal(keys[0] + "#3", keys[2]);
    }

    [Fact]
    public void FindMode_is_case_insensitive_exact()
    {
        Assert.Equal("Rainbow", Devices.ZeusGalax2070.FindMode("rainbow")!.Name);
        Assert.Null(Devices.ZeusGalax2070.FindMode("Rain"));
    }

    [Theory]
    [InlineData(-1)] [InlineData(16)] [InlineData(21)] [InlineData(99)]
    public void Unknown_type_number_maps_to_Unknown(int value)
        => Assert.Equal(DeviceKind.Unknown, DeviceKinds.FromOpenRgb(value));

    [Fact]
    public void Apollo_fixture_has_measured_modes_and_brightness()
    {
        Assert.Equal(20, Devices.ApolloMsi3060Ti.Modes.Count);
        Assert.Equal(0, Devices.ApolloMsi3060Ti.FindMode("Direct")!.Index);
        Assert.Equal(5u, Devices.ApolloMsi3060Ti.FindMode("Direct")!.BrightnessMax);
        Assert.Null(Devices.ApolloMsi3060Ti.FindMode("Static"));
    }

    [Fact]
    public void Rgb_roundtrip_and_invalid_input()
    {
        var rgb = Rgb.FromHex("#0a84ff");
        Assert.Equal(new Rgb(10, 132, 255), rgb);
        Assert.Equal("#0A84FF", rgb.ToHex());
        Assert.Throws<FormatException>(() => Rgb.FromHex("nothex"));
    }
}
