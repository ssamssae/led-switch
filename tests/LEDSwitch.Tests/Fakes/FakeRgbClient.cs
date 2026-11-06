using System;
using System.Collections.Generic;
using System.Linq;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeRgbClient : IRgbClient
{
    public uint ProtocolVersion => 4;
    public bool DeviceListChanged { get; set; }
    public List<DeviceInfo> Devices { get; set; }
    public List<(int Device, ModeInfo Mode)> ModeWrites { get; } = new();
    public List<(int Device, IReadOnlyList<Rgb> Colors)> LedWrites { get; } = new();
    public Func<int, IReadOnlyList<DeviceInfo>>? OnRead { get; set; }
    public Action<int, ModeInfo>? OnMode { get; set; }
    public bool PreserveActiveMode { get; set; }
    public int Reads { get; private set; }
    public bool IsDisposed { get; private set; }
    public FakeRgbClient(params DeviceInfo[] devices) => Devices = devices.ToList();
    public IReadOnlyList<DeviceInfo> GetDevices()
    {
        DeviceListChanged = false;
        Reads++;
        return OnRead?.Invoke(Reads) ?? Devices.ToArray();
    }
    public void UpdateMode(int deviceIndex, ModeInfo mode)
    {
        ModeWrites.Add((deviceIndex, mode));
        if (OnMode != null) { OnMode(deviceIndex, mode); return; }
        var index = Devices.FindIndex(device => device.Index == deviceIndex);
        if (index >= 0 && !PreserveActiveMode) Devices[index] = Devices[index] with { ActiveModeIndex = mode.Index };
    }
    public void UpdateLeds(int deviceIndex, IReadOnlyList<Rgb> colors) => LedWrites.Add((deviceIndex, colors.ToArray()));
    public void Dispose() => IsDisposed = true;
}
