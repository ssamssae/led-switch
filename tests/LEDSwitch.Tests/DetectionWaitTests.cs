using System;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class DetectionWaitTests
{
    [Fact]
    public void WaitForStable_returns_after_count_unchanged_5s()
    {
        var clock = new FakeClock();
        using var client = new FakeRgbClient { OnRead = read => read == 1 ? new DeviceInfo[0]
            : read == 2 ? new[] { Devices.ZeusGalax2070 } : new[] { Devices.ZeusGalax2070, Devices.ZeusMsiX570 } };
        Assert.Equal(2, DetectionWait.WaitForStable(client, clock, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90)).Count);
        Assert.InRange(clock.Sleeps.Count, 7, 8);
    }
    [Fact]
    public void WaitForStable_returns_partial_list_on_timeout()
    {
        var clock = new FakeClock();
        using var client = new FakeRgbClient { OnRead = read => read % 2 == 0 ? new DeviceInfo[0] : new[] { Devices.ZeusGalax2070 } };
        var result = DetectionWait.WaitForStable(client, clock, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90));
        Assert.Equal(90, clock.Sleeps.Count);
        Assert.Equal(91, client.Reads);
        Assert.Equal(new[] { Devices.ZeusGalax2070 }, result);
    }
    [Fact]
    public void WaitForStable_keeps_waiting_while_no_devices()
    {
        var clock = new FakeClock();
        using var client = new FakeRgbClient { OnRead = read => read <= 12 ? Array.Empty<DeviceInfo>() : new[] { Devices.ZeusGalax2070 } };
        Assert.Equal(new[] { Devices.ZeusGalax2070 },
            DetectionWait.WaitForStable(client, clock, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90)));
        Assert.Equal(17, clock.Sleeps.Count);
    }
}
