using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.State;

namespace LEDSwitch.UI;

public sealed record PartRow(string Key, string KindText, string Name, string? SubText, bool Included, string IncludeText);

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IAppController controller;
    private int? draggedBrightness;
    public Strings Text { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public MainViewModel(IAppController c, Strings s) { controller = c; Text = s; c.Changed += Changed; }
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    internal static string Status(IAppController c, Strings s)
    {
        if (c.Connection == ConnectionStatus.Connecting) return s["status.connecting"];
        if (c.Connection == ConnectionStatus.Failed) return s["status.connectFailed"];
        if (c.CurrentDevices.Count == 0) return s["status.noDevices"];
        if (c.State.Power == Power.On) return s["status.on"];
        var count = c.LastReport?.NotDoneCount ?? 0;
        return count == 0 ? s["status.off"] : s.Format("status.offPartial", count);
    }
    public string StatusText => Status(controller, Text);
    public bool IsOn => controller.State.Power == Power.On;
    public string BigButtonText => Text[IsOn ? "button.off" : "button.on"];
    public bool ShowPickHint => !IsOn;
    public bool ShowAdminHint => !controller.AdminMode;
    public int SelectedColorIndex => Math.Max(0, Math.Min(7, controller.State.LastLook?.ColorIndex ?? 6));
    public Effect SelectedEffect => controller.State.LastLook?.Effect ?? Effect.Original;
    public int Brightness => draggedBrightness ?? controller.State.LastLook?.Brightness ?? 80;
    public string LookSummaryText => SelectedEffect is Effect.Solid or Effect.Breathing
        ? Text["color." + SelectedColorIndex] + " · " + Text.EffectName(SelectedEffect) : Text.EffectName(SelectedEffect);
    public string ApplyCountText
    {
        get
        {
            var visible = new HashSet<string>(DeviceKeys.Assign(controller.CurrentDevices));
            return Text.Format("main.applyCount", controller.State.Devices.Count(d => d.Included && visible.Contains(d.Key)));
        }
    }
    public IReadOnlyList<PartRow> Parts => controller.State.Devices.Select(device =>
    {
        var report = controller.LastReport;
        var result = report?.Results.FirstOrDefault(r => r.Key == device.Key);
        string? sub = null;
        if (result != null && result.Outcome != DeviceOutcome.Done)
        {
            var reason = report!.Target == Power.On && result.ReasonCode == "verify-failed"
                ? "reason.verify-failed-on" : "reason." + result.ReasonCode;
            sub = Text.Format(report.Target == Power.On ? "parts.onFailed" : "parts.offFailed",
                Text[Strings.AllKeys.Contains(reason) ? reason : "reason.error"]);
        }
        else if (result?.NoteCode != null)
        {
            var key = "note." + result.NoteCode;
            var unsupported = result.NoteCode switch
            {
                "effect-unsupported:breathing" => Effect.Breathing,
                "effect-unsupported:rainbow" => Effect.Rainbow,
                _ => (Effect?)null
            };
            if (unsupported.HasValue) sub = Text.Format("note.effect-unsupported", Text.EffectName(unsupported.Value));
            else if (Strings.AllKeys.Contains(key)) sub = Text.Format(key, Text.EffectName(SelectedEffect));
        }
        if (sub == null && device.Kind == DeviceKind.Motherboard) sub = Text["parts.mbNote"];
        else if (sub == null && !device.Included && !DefaultInclusion.IsIncludedByDefault(device.Kind)) sub = Text["parts.peripheralNote"];
        return new PartRow(device.Key, Text.Kind(device.Kind), device.Name, sub, device.Included,
            Text[device.Included ? "parts.included" : "parts.excluded"]);
    }).ToArray();
    public void ToggleClicked() => controller.SetPower(IsOn ? Power.Off : Power.On);
    public void ColorClicked(int index)
    {
        if (index < 0 || index >= Palette.Colors.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var effect = SelectedEffect is Effect.Original or Effect.Rainbow ? Effect.Solid : SelectedEffect;
        Pick(new Look(effect, index, Brightness));
    }
    public void EffectClicked(Effect effect) => Pick(new Look(effect, SelectedColorIndex, Brightness));
    private void Pick(Look look)
    {
        var turnOn = !IsOn;
        draggedBrightness = null;
        controller.SetLook(look);
        if (turnOn) controller.SetPower(Power.On);
    }
    public void BrightnessChanging(int percent)
    { draggedBrightness = Math.Max(0, Math.Min(100, percent)); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Brightness))); }
    public void BrightnessReleased()
    {
        if (!draggedBrightness.HasValue) return;
        var look = new Look(SelectedEffect, SelectedColorIndex, draggedBrightness.Value);
        draggedBrightness = null;
        controller.SetLook(look);
    }
    public void IncludeClicked(string key)
    {
        var device = controller.State.Devices.FirstOrDefault(d => d.Key == key);
        if (device != null) controller.SetIncluded(key, !device.Included);
    }
    public void RescanClicked() => controller.Rescan();
    public void AdminClicked() => controller.StartAdminStep();
    public void UninstallClicked() => controller.Uninstall();
    public void Dispose() => controller.Changed -= Changed;
}
