using System.Linq;
using LEDSwitch.Core;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class OriginalCaptureTests
{
    [Theory]
    [InlineData("legacy")] [InlineData("off-mode")] [InlineData("brightness-min")]
    [InlineData("all-black")] [InlineData("galax-v1")]
    public void Capture_marks_untrusted(string why)
    {
        var device = Devices.ZeusMsiX570;
        if (why == "off-mode") device = Devices.ApolloMsi3060Ti;
        if (why == "galax-v1") device = Devices.ZeusGalax2070;
        if (why == "brightness-min") device = device with { Modes = device.Modes.Select(m => m with { Brightness = 0 }).ToArray() };
        if (why == "all-black") device = device with { Modes = device.Modes.Select(m => m with { Colors = new[] { Rgb.Black } }).ToArray() };
        Assert.False(OriginalCapture.Capture(device, why == "legacy").Trusted);
    }
    [Fact]
    public void Capture_trusts_normal_lit_mode()
    {
        var original = OriginalCapture.Capture(Devices.ZeusMsiX570, false);
        Assert.True(original.Trusted);
        Assert.Equal("Static", original.ModeName);
        Assert.Equal("#FF0000", Assert.Single(original.ModeColorsHex));
    }
    [Fact]
    public void Invalid_active_mode_is_not_trusted()
        => Assert.False(OriginalCapture.Capture(Devices.ZeusMsiX570 with { ActiveModeIndex = 99 }, false).Trusted);
}
