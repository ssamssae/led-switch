using System;
using System.IO;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class FileLogTests
{
    [Fact]
    public void FileLog_write_failure_does_not_throw()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-filelog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "led-switch.log");
            File.WriteAllText(path, "seed");
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var locked = new FileLog(path);
                var error = Record.Exception(() => locked.Info("must not throw"));
                Assert.Null(error);
            }

            var blocked = Path.Combine(directory, "not-a-directory");
            File.WriteAllText(blocked, "file");
            var unwritable = new FileLog(Path.Combine(blocked, "service.log"));
            var nested = Record.Exception(() => unwritable.Info("service log is best effort"));
            Assert.Null(nested);
        }
        finally { Directory.Delete(directory, true); }
    }
}
