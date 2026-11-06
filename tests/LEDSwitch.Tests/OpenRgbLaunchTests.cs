using LEDSwitch.OpenRgb;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class OpenRgbLaunchTests
{
    [Fact]
    public void Arguments_are_exact()
        => Assert.Equal("--server --server-host 127.0.0.1 --server-port 26742 --noautoconnect --config \"C:\\x y\\openrgb\"",
            new OpenRgbLaunch("a.exe", @"C:\x y\openrgb").Arguments);
}
