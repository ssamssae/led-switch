using System;
using System.Collections.Generic;
using LEDSwitch.Core;

namespace LEDSwitch.OpenRgb;

public interface IRgbClient : IDisposable
{
    uint ProtocolVersion { get; }
    bool DeviceListChanged { get; }
    IReadOnlyList<DeviceInfo> GetDevices();
    void UpdateMode(int deviceIndex, ModeInfo mode);
    void UpdateLeds(int deviceIndex, IReadOnlyList<Rgb> colors);
}
