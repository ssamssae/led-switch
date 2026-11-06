using System;
using System.IO;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class LogTests
{
    [Fact]
    public void FileLog_rotates_over_512KB()
    {
        var directory = Path.Combine(Path.GetTempPath(), "LEDSwitchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "led-switch.log");
            File.WriteAllText(path, new string('x', 512 * 1024 + 1));
            new FileLog(path).Info("rotated");
            Assert.True(File.Exists(path + ".old"));
            Assert.Contains("rotated", File.ReadAllText(path));
            Assert.True(new FileInfo(path).Length < 100);
        }
        finally { Directory.Delete(directory, true); }
    }
}
