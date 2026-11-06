using System;

namespace LEDSwitch.Platform;

internal static class AdminCopy
{
    public static bool IncludeFile(string name)
    {
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '\\', '/' }) >= 0) return false;
        if (name.Equals("LEDSwitch.exe", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("LEDSwitch.exe.config", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("THIRD-PARTY-NOTICES.txt", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("README.txt", StringComparison.OrdinalIgnoreCase)) return true;
        return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
    }
}
