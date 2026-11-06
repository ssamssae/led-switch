using System;
using System.Collections.Generic;
using System.Linq;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.State;
using LEDSwitch.UI;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeAppController : IAppController
{
    public AppState State { get; set; }
    public ApplyReport? LastReport { get; set; }
    public ConnectionStatus Connection { get; set; } = ConnectionStatus.Connected;
    public IReadOnlyList<DeviceInfo> CurrentDevices { get; set; }
    public bool Detecting { get; set; }
    public bool ProgramFilesInstalled { get; set; }
    public bool AdminMode => State.AdminStep == AdminStepState.Done || ProgramFilesInstalled;
    public List<string> Calls { get; } = new();
    public event Action? Changed;
    public FakeAppController(params DeviceInfo[] devices)
    { CurrentDevices = devices; State = FirstScan.Merge(new AppState(), devices, DeviceKeys.Assign(devices), false); }
    public void SetPower(Power p) { Calls.Add("power:" + p); State.Power = p; RaiseChanged(); }
    public void SetLook(Look l) { Calls.Add("look"); State.LastLook = l; RaiseChanged(); }
    public void SetIncluded(string key, bool included)
    { Calls.Add("include:" + included); State.Devices.Single(d => d.Key == key).Included = included; RaiseChanged(); }
    public void Rescan() => Calls.Add("rescan");
    public void StartAdminStep() => Calls.Add("admin");
    public void Uninstall() => Calls.Add("uninstall");
    public void RaiseChanged() => Changed?.Invoke();
}
