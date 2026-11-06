using System;
using System.IO;
using System.Collections.Generic;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class StartupChecksTests
{
    private sealed class Log : ILog { public List<string> Lines { get; } = new(); public void Info(string value) => Lines.Add(value); }
    [Fact]
    public void Startup_mode_not_unzipped_logs_and_returns_4_without_dialog()
    {
        var log = new Log(); var shown = 0;
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.Equal(4, Program.CheckStartup(ProgramMode.Startup, missing, log, _ => shown++));
        Assert.Equal(0, shown); Assert.Contains("startup-error · not-unzipped", log.Lines);
        Assert.Equal(4, Program.CheckStartup(ProgramMode.Ui, missing, log, _ => shown++));
        Assert.Equal(1, shown);
    }
    [Fact]
    public void OpenRgb_config_does_not_share_the_program_folder_on_windows()
    {
        Assert.Equal(Path.Combine(AppPaths.InstallDir, "openrgb-config"), AppPaths.OpenRgbConfigDir);
        Assert.False(string.Equals(Path.GetDirectoryName(AppPaths.OpenRgbExeIn(AppPaths.InstallDir)), AppPaths.OpenRgbConfigDir, StringComparison.OrdinalIgnoreCase));
    }
    [Fact]
    public void StartupChecks_reports_not_unzipped()
    {
        var folder = Path.Combine(Path.GetTempPath(), "LEDSwitch-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal("not-unzipped", StartupChecks.Check(folder));
            Directory.CreateDirectory(Path.Combine(folder, "OpenRGB"));
            File.WriteAllText(AppPaths.OpenRgbExeIn(folder), "test");
            Assert.Null(StartupChecks.Check(folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
