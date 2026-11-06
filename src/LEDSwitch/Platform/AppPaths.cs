using System;
using System.IO;

namespace LEDSwitch.Platform;

public static class AppPaths
{
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LEDSwitch");
    public static string StateFile => Path.Combine(InstallDir, "state.json");
    public static string LogFile => Path.Combine(InstallDir, "led-switch.log");
    public static string OpenRgbConfigDir => Path.Combine(InstallDir, "openrgb-config");
    public static string ProgramFilesDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LED Switch");
    public static string ProgramFilesExe => Path.Combine(ProgramFilesDir, "LEDSwitch.exe");
    public static string ServiceDataDir => Path.Combine(ProgramFilesDir, "data");
    public static string ServiceLogFile => Path.Combine(ServiceDataDir, "service.log");
    public static string ServiceOpenRgbConfigDir => Path.Combine(ServiceDataDir, "openrgb");
    public static string AdminStepLogFile => Path.Combine(ServiceDataDir, "admin-step.log");
    public static string OpenRgbExeIn(string appDir) => Path.Combine(appDir, "OpenRGB", "OpenRGB.exe");
}
