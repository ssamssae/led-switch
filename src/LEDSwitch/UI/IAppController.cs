using System;
using System.Collections.Generic;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.State;

namespace LEDSwitch.UI;

public enum ConnectionStatus { Connecting, Connected, Failed }

public interface IAppController
{
    AppState State { get; }
    ApplyReport? LastReport { get; }
    ConnectionStatus Connection { get; }
    IReadOnlyList<DeviceInfo> CurrentDevices { get; }
    bool Detecting { get; }
    bool AdminMode { get; }
    void SetPower(Power p);
    void SetLook(Look l);
    void SetIncluded(string key, bool included);
    void Rescan();
    void StartAdminStep();
    void Uninstall();
    event Action? Changed;
}
