using System.IO;

namespace LEDSwitch.Platform;

public static class StartupChecks
{
    public static string? Check(string appDir) => File.Exists(AppPaths.OpenRgbExeIn(appDir)) ? null : "not-unzipped";
}
