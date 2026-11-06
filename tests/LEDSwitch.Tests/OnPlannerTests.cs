using System.Linq;
using LEDSwitch.Core;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class OnPlannerTests
{
    [Fact]
    public void Solid_uses_static_with_palette_color_and_mapped_brightness()
    {
        var action = OnPlanner.Plan(Devices.ZeusMsiX570, new Look(Effect.Solid, 6, 80), null);
        Assert.Equal(1, action.ModeIndex);
        Assert.Equal(Rgb.FromHex("#0A84FF"), action.Color);
        Assert.Equal(80u, action.Brightness);
    }
    [Fact]
    public void Breathing_unsupported_falls_back_to_solid_with_note()
    {
        var action = OnPlanner.Plan(Devices.StaticOnly, new Look(Effect.Breathing, 1, 100), null);
        Assert.Equal(0, action.ModeIndex);
        Assert.Equal("effect-unsupported:breathing", action.NoteCode);
    }
    [Fact]
    public void Rainbow_picks_first_name_in_order()
    {
        var device = Devices.Device("strip", DeviceKind.LedStrip,
            new[] { Devices.Mode("Spectrum Cycle", 0), Devices.Mode("Rainbow", 1) });
        Assert.Equal(1, OnPlanner.Plan(device, new Look(Effect.Rainbow, 6, 80), null).ModeIndex);
    }
    [Fact]
    public void No_choice_restores_trusted_original()
    {
        var original = new OriginalLook { Trusted = true, ModeName = "Breathing", Speed = 7, Brightness = 93, Direction = 3 };
        original.ModeColorsHex.Add("#FF0000");
        original.LedColorsHex.Add("#112233");
        var action = OnPlanner.Plan(Devices.ZeusGalax2070, null, original);
        Assert.Equal(1, action.ModeIndex);
        Assert.Equal("original", action.ReasonCode);
        Assert.Equal(7u, action.Speed);
        Assert.Equal(3u, action.Direction);
        Assert.Equal(Rgb.FromHex("#FF0000"), Assert.Single(action.RestoreModeColors!));
        Assert.Equal(Rgb.FromHex("#112233"), Assert.Single(action.RestoreLedColors!));
    }
    [Fact]
    public void Untrusted_original_uses_rainbow_then_white()
    {
        var rainbow = OnPlanner.Plan(Devices.ZeusGalax2070, null, null);
        Assert.Equal(2, rainbow.ModeIndex);
        Assert.Equal("original-unknown-rainbow", rainbow.NoteCode);
        var white = OnPlanner.Plan(Devices.StaticOnly, null, new OriginalLook { Trusted = false });
        Assert.Equal(Rgb.FromHex("#FFFFFF"), white.Color);
        Assert.Equal("original-unknown-white", white.NoteCode);
    }
    [Fact]
    public void Brightness_without_flag_scales_color()
        => Assert.Equal(Rgb.FromHex("#086ACC"), BrightnessMap.Scale(Rgb.FromHex("#0A84FF"), 80));
    [Theory]
    [InlineData(50, 29, 15)]
    [InlineData(150, 41, 62)]
    public void Brightness_scale_rounds_half_up_without_floating_point_error(byte channel, int percent, byte expected)
        => Assert.Equal(new Rgb(expected, expected, expected), BrightnessMap.Scale(new Rgb(channel, channel, channel), percent));
    [Fact]
    public void Brightness_respects_measured_range_and_rounding()
    {
        Assert.Equal(4u, BrightnessMap.ToDevice(Devices.ApolloMsi3060Ti.Modes[0], 80));
        Assert.Equal(1u, BrightnessMap.ToDevice(Devices.ApolloMsi3060Ti.Modes[0], 10));
    }
    [Fact]
    public void Changed_led_count_fills_with_first_original_color()
    {
        var original = new OriginalLook { Trusted = true, ModeName = "Direct" };
        original.LedColorsHex.Add("#123456");
        var device = Devices.ZeusGalax2070 with { LedColors = new[] { Rgb.Black, Rgb.Black, Rgb.Black } };
        var action = OnPlanner.Plan(device, null, original);
        Assert.Equal(3, action.RestoreLedColors!.Count);
        Assert.All(action.RestoreLedColors, c => Assert.Equal(Rgb.FromHex("#123456"), c));
    }
    [Fact]
    public void Palette_has_exact_eight_colors()
        => Assert.Equal(new[] { "#FFFFFF", "#FF453A", "#FF9F0A", "#FFD60A", "#32D74B", "#64D2FF", "#0A84FF", "#BF5AF2" }, Palette.Colors.Select(c => c.ToHex()));
    [Fact]
    public void Unsupported_on_mode_is_not_possible()
    {
        var device = Devices.Device("off-only", DeviceKind.LedStrip, new[] { Devices.Mode("Off", 0, 0, ColorMode.None) });
        Assert.Equal(ActionKind.NotPossible, OnPlanner.Plan(device, null, null).Kind);
    }
}
