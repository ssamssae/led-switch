namespace LEDSwitch.Core;

public static class DefaultInclusion
{
    public static bool IsIncludedByDefault(DeviceKind kind)
        => kind is DeviceKind.Motherboard or DeviceKind.Dram or DeviceKind.Gpu
            or DeviceKind.Cooler or DeviceKind.LedStrip or DeviceKind.Storage or DeviceKind.Case;

    public static bool IsPeripheral(DeviceKind kind)
        => kind is >= DeviceKind.Keyboard and <= DeviceKind.Virtual;
}
