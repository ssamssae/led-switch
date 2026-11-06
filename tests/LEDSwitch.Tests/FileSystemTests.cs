using System;
using System.IO;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class FileSystemTests
{
    [Fact]
    public void Copy_includes_openrgb_and_preserves_existing_user_state()
    {
        var root = Path.Combine(Path.GetTempPath(), "LEDSwitch-copy-" + Guid.NewGuid().ToString("N"));
        var from = Path.Combine(root, "source"); var to = Path.Combine(root, "installed");
        try
        {
            Directory.CreateDirectory(Path.Combine(from, "OpenRGB")); Directory.CreateDirectory(to);
            File.WriteAllText(Path.Combine(from, "LEDSwitch.exe"), "app");
            File.WriteAllText(AppPaths.OpenRgbExeIn(from), "openrgb");
            File.WriteAllText(Path.Combine(to, "state.json"), "saved state");
            new FileSystem().CopyDirectory(from, to);
            Assert.Equal("app", File.ReadAllText(Path.Combine(to, "LEDSwitch.exe")));
            Assert.Equal("openrgb", File.ReadAllText(AppPaths.OpenRgbExeIn(to)));
            Assert.Equal("saved state", File.ReadAllText(Path.Combine(to, "state.json")));
            Assert.Throws<IOException>(() => new FileSystem().CopyDirectory(from, Path.Combine(from, "nested")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
