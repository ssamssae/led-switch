using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using LEDSwitch.Core;
using LEDSwitch.State;

namespace LEDSwitch.UI;

public sealed record ScanRow(string KindText, string Name, string StatusText);

public sealed class ScanViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IAppController controller;
    public Strings Text { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public ScanViewModel(IAppController c, Strings s) { controller = c; Text = s; c.Changed += Changed; }
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    public bool IsDone => !controller.Detecting;
    public bool ShowAdminHint => !controller.AdminMode;
    public IReadOnlyList<ScanRow> Rows
    {
        get
        {
            var devices = controller.CurrentDevices;
            var result = devices.Select(d => new ScanRow(d.Kind == DeviceKind.Motherboard ? Text["scan.mbLine"] : Text.Kind(d.Kind), d.Name, Text["scan.found"])).ToList();
            if (controller.Detecting && ShowAdminHint && !devices.Any(d => d.Kind == DeviceKind.Dram))
                result.Add(new ScanRow(Text.Kind(DeviceKind.Dram), "", Text["scan.searching"]));
            return result;
        }
    }
    public void AdminClicked() => controller.StartAdminStep();
    public void Dispose() => controller.Changed -= Changed;
}
