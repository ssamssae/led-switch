namespace LEDSwitch.Platform;

public static class LegacyTask
{
    public const string Name = "LED Off (OpenRGB)";
    public static bool RemoveIfPresent(ITaskScheduler ts, string name = Name)
    {
        if (!ts.Exists(name)) return false;
        ts.Delete(name);
        return true;
    }
}
