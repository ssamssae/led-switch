using LEDSwitch.Core;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class OffPlannerTests
{
    [Fact]
    public void Msi_gpu_v1_uses_direct_black_even_with_off_mode()
    {
        var action = OffPlanner.Plan(Devices.ApolloMsi3060Ti);
        Assert.Equal(ActionKind.ApplyMode, action.Kind);
        Assert.Equal(0, action.ModeIndex);
        Assert.Equal(Rgb.Black, action.Color);
        Assert.Equal(0u, action.Brightness);
        Assert.Equal("msi-gpu-v1-direct-black", action.ReasonCode);
    }
    [Fact]
    public void Msi_gpu_v2_uses_off_mode()
    {
        var action = OffPlanner.Plan(Devices.MsiGpuV2);
        Assert.Equal(0, action.ModeIndex);
        Assert.Null(action.Color);
        Assert.Null(action.Brightness);
        Assert.Equal("off-mode", action.ReasonCode);
    }
    [Fact]
    public void Galax_without_off_uses_direct_black()
        => AssertBlack(Devices.ZeusGalax2070, "direct-black");
    [Fact]
    public void Motherboard_without_off_uses_direct_black()
        => AssertBlack(Devices.ZeusMsiX570, "direct-black");
    [Fact]
    public void Static_only_uses_static_black()
        => AssertBlack(Devices.StaticOnly, "static-black");
    [Fact]
    public void Rainbow_only_is_not_possible()
    {
        var action = OffPlanner.Plan(Devices.RainbowOnly);
        Assert.Equal(ActionKind.NotPossible, action.Kind);
        Assert.Equal("no-off-mode", action.ReasonCode);
    }
    [Fact]
    public void Msi_substring_does_not_trigger_vendor_workaround()
    {
        var device = Devices.ApolloMsi3060Ti with { Name = "NotMSI GPU" };
        Assert.Equal("off-mode", OffPlanner.Plan(device).ReasonCode);
    }
    private static void AssertBlack(DeviceInfo device, string reason)
    {
        var action = OffPlanner.Plan(device);
        Assert.Equal(ActionKind.ApplyMode, action.Kind);
        Assert.Equal(Rgb.Black, action.Color);
        Assert.Equal(reason, action.ReasonCode);
    }
}
