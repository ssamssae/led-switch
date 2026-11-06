using System;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Assembly_is_LEDSwitch_2_0_0()
    {
        var name = typeof(Program).Assembly.GetName();
        Assert.Equal("LEDSwitch", name.Name);
        Assert.Equal(new Version(2, 0, 0, 0), name.Version);
    }
}
