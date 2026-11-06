using System;
using System.IO;
using LEDSwitch.State;

namespace LEDSwitch.Platform;

public static class OpenRgbConfigCleaner
{
    public static bool Clear(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return true;
        if (ReparsePoint.Is(directory)) return false;
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (ReparsePoint.Is(entry)) continue;
            if (Directory.Exists(entry)) Directory.Delete(entry, true);
            else File.Delete(entry);
        }
        return true;
    }
}
