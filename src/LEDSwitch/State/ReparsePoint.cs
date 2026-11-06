using System;
using System.IO;

namespace LEDSwitch.State;

internal static class ReparsePoint
{
    public static bool Is(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return false;
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { return true; }
    }
}
