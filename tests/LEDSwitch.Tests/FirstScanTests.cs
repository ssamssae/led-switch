using LEDSwitch.Core;
using LEDSwitch.State;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class FirstScanTests
{
    [Fact]
    public void New_devices_get_default_inclusion_and_original()
    {
        var devices = new[] { Devices.ZeusGalax2070, Devices.RazerDeathAdderV2Pro };
        var result = FirstScan.Merge(new AppState(), devices, DeviceKeys.Assign(devices), false);
        Assert.True(result.FirstRunDone);
        Assert.True(result.Devices[0].Included);
        Assert.False(result.Devices[1].Included);
        Assert.NotNull(result.Devices[0].Original);
    }
    [Fact]
    public void Existing_device_keeps_user_choice_and_original()
    {
        var devices = new[] { Devices.ZeusMsiX570 };
        var keys = DeviceKeys.Assign(devices);
        var state = FirstScan.Merge(new AppState(), devices, keys, false);
        state.Devices[0].Included = false;
        state.Devices[0].Original!.ModeName = "Breathing";
        var result = FirstScan.Merge(state, devices, keys, true);
        Assert.False(Assert.Single(result.Devices).Included);
        Assert.Equal("Breathing", result.Devices[0].Original!.ModeName);
    }
    [Fact]
    public void Legacy_task_marks_new_originals_untrusted()
    {
        var devices = new[] { Devices.ZeusMsiX570 };
        var state = FirstScan.Merge(new AppState(), devices, DeviceKeys.Assign(devices), true);
        Assert.False(state.Devices[0].Original!.Trusted);
    }
    [Fact]
    public void Temporarily_missing_devices_remain_in_state()
    {
        var devices = new[] { Devices.ZeusMsiX570 };
        var state = FirstScan.Merge(new AppState(), devices, DeviceKeys.Assign(devices), false);
        var result = FirstScan.Merge(state, new DeviceInfo[0], new string[0], false);
        Assert.True(Assert.Single(result.Devices).Included);
    }
}
