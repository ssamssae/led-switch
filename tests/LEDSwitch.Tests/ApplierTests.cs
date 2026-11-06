using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.Platform;
using LEDSwitch.OpenRgb;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

internal sealed class MemoryLog : ILog
{
    public List<string> Lines { get; } = new();
    public void Info(string message) => Lines.Add(message);
}

public sealed class ApplierTests
{
    internal static AppState StateFor(params DeviceInfo[] devices)
    {
        var state = FirstScan.Merge(new AppState(), devices, DeviceKeys.Assign(devices), false);
        state.Power = Power.Off;
        return state;
    }

    [Fact]
    public void Off_touches_included_devices_only()
    {
        var gpu = Devices.ApolloMsi3060Ti;
        var mouse = Devices.RazerDeathAdderV2Pro with { Index = 1 };
        using var client = new FakeRgbClient(gpu, mouse);
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(gpu, mouse), ApplyReason.User);
        Assert.True(report.AllDone);
        Assert.Equal("msi-gpu-v1-direct-black", Assert.Single(report.Results).ReasonCode);
        var write = Assert.Single(client.ModeWrites);
        Assert.Equal(0, write.Device);
        Assert.Equal("Direct", write.Mode.Name);
        Assert.Equal(0u, write.Mode.Brightness);
        Assert.All(Assert.Single(client.LedWrites).Colors, c => Assert.Equal(Rgb.Black, c));
    }

    [Fact]
    public void Not_possible_device_makes_report_not_all_done()
    {
        using var client = new FakeRgbClient(Devices.RainbowOnly);
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(Devices.RainbowOnly), ApplyReason.User);
        Assert.Equal(DeviceOutcome.NotPossible, Assert.Single(report.Results).Outcome);
        Assert.Equal(1, report.NotDoneCount);
        Assert.False(report.AllDone);
        Assert.False(report.HasRetryable);
        Assert.Empty(client.ModeWrites);
    }

    [Fact]
    public void Verify_failure_is_failed()
    {
        using var client = new FakeRgbClient(Devices.ApolloMsi3060Ti) { PreserveActiveMode = true };
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(Devices.ApolloMsi3060Ti), ApplyReason.User);
        var result = Assert.Single(report.Results);
        Assert.Equal(DeviceOutcome.Failed, result.Outcome);
        Assert.Equal("verify-failed", result.ReasonCode);
        Assert.True(report.HasRetryable);
    }

    [Fact]
    public void Automatic_save_mode_already_in_target_is_not_rewritten()
    {
        var d = Devices.StaticOnly with { Modes = new[] { Devices.StaticOnly.Modes[0] with
            { Flags = ModeFlags.AutomaticSave | ModeFlags.HasModeSpecificColor, Colors = new[] { Rgb.Black } } } };
        using var client = new FakeRgbClient(d);
        Assert.True(new Applier(client, new MemoryLog()).Apply(StateFor(d), ApplyReason.User).AllDone);
        Assert.Empty(client.ModeWrites);
        Assert.Empty(client.LedWrites);
    }

    [Fact]
    public void Automatic_save_mode_with_different_color_is_rewritten()
    {
        var d = Devices.StaticOnly with { Modes = new[] { Devices.StaticOnly.Modes[0] with
            { Flags = ModeFlags.AutomaticSave | ModeFlags.HasModeSpecificColor } } };
        using var client = new FakeRgbClient(d);
        Assert.True(new Applier(client, new MemoryLog()).Apply(StateFor(d), ApplyReason.User).AllDone);
        Assert.Equal(Rgb.Black, Assert.Single(Assert.Single(client.ModeWrites).Mode.Colors));
    }

    [Theory]
    [InlineData("brightness")]
    [InlineData("speed")]
    [InlineData("direction")]
    public void Automatic_save_mode_with_different_parameters_is_rewritten(string field)
    {
        var mode = Devices.StaticOnly.Modes[0] with
            { Flags = ModeFlags.AutomaticSave | ModeFlags.HasModeSpecificColor | ModeFlags.HasBrightness | ModeFlags.HasSpeed };
        var d = Devices.StaticOnly with { Modes = new[] { mode } };
        using var client = new FakeRgbClient(d);
        var state = StateFor(d); state.Power = Power.On;
        var original = state.Devices[0].Original!;
        if (field == "brightness") original.Brightness = mode.Brightness - 1;
        if (field == "speed") original.Speed = mode.Speed + 1;
        if (field == "direction") original.Direction = mode.Direction + 1;
        Assert.True(new Applier(client, new MemoryLog()).Apply(state, ApplyReason.User).AllDone);
        var written = Assert.Single(client.ModeWrites).Mode;
        Assert.Equal(original.Brightness, written.Brightness);
        Assert.Equal(original.Speed, written.Speed);
        Assert.Equal(original.Direction, written.Direction);
    }

    [Fact]
    public void Automatic_save_direct_mode_updates_changed_leds_without_rewriting_mode()
    {
        var mode = Devices.ApolloMsi3060Ti.Modes[0] with { Flags = ModeFlags.AutomaticSave | ModeFlags.HasBrightness | ModeFlags.HasPerLedColor, Brightness = 0 };
        var d = Devices.ApolloMsi3060Ti with { Modes = new[] { mode }, ActiveModeIndex = 0 };
        using var client = new FakeRgbClient(d);
        Assert.True(new Applier(client, new MemoryLog()).Apply(StateFor(d), ApplyReason.User).AllDone);
        Assert.Empty(client.ModeWrites);
        Assert.Equal(Rgb.Black, Assert.Single(Assert.Single(client.LedWrites).Colors));
    }

    [Fact]
    public void Galax_v1_trusts_written_mode()
    {
        using var client = new FakeRgbClient(Devices.ZeusGalax2070) { PreserveActiveMode = true };
        var state = StateFor(Devices.ZeusGalax2070); state.Power = Power.On;
        var result = Assert.Single(new Applier(client, new MemoryLog()).Apply(state, ApplyReason.User).Results);
        Assert.Equal(DeviceOutcome.Done, result.Outcome);
        Assert.Equal("Rainbow", Assert.Single(client.ModeWrites).Mode.Name);
        Assert.Equal("original-unknown-rainbow", result.NoteCode);
    }

    [Fact]
    public void Missing_included_device_is_reported()
    {
        using var client = new FakeRgbClient();
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(Devices.ApolloMsi3060Ti), ApplyReason.User);
        Assert.Equal(DeviceOutcome.Missing, Assert.Single(report.Results).Outcome);
        Assert.False(report.AllDone);
        Assert.True(report.HasRetryable);
    }

    [Fact]
    public void Device_list_change_mid_apply_marks_rest_missing()
    {
        var second = Devices.StaticOnly with { Index = 1 };
        using var client = new FakeRgbClient(Devices.ApolloMsi3060Ti, second);
        client.OnMode = (_, _) => client.DeviceListChanged = true;
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(Devices.ApolloMsi3060Ti, second), ApplyReason.User);
        Assert.Single(client.ModeWrites);
        Assert.Empty(client.LedWrites);
        Assert.Equal(2, report.NotDoneCount);
        Assert.All(report.Results, r => Assert.Equal(DeviceOutcome.Missing, r.Outcome));
    }

    [Fact]
    public void Device_list_notification_during_verification_marks_rest_missing()
    {
        var gpu = Devices.ApolloMsi3060Ti;
        var strip = Devices.StaticOnly with { Index = 1 };
        using var server = new FakeSdkServer(6, gpu, strip) { NotifyOnCountRequest = 2 };
        using var client = SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(1));
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(gpu, strip), ApplyReason.User);
        Assert.True(client.DeviceListChanged);
        Assert.All(report.Results, r => Assert.Equal(DeviceOutcome.Missing, r.Outcome));
        Assert.Single(server.Packets, p => p.Id == 1101);
        Assert.Single(server.Packets, p => p.Id == 1050);
    }

    [Fact]
    public void Changed_device_indices_are_not_used_for_remaining_writes()
    {
        var gpu = Devices.ApolloMsi3060Ti;
        var strip = Devices.StaticOnly with { Index = 1 };
        using var client = new FakeRgbClient(gpu, strip);
        client.OnRead = n => n == 1 ? new[] { gpu, strip }
            : new[] { strip with { Index = 0 }, gpu with { Index = 1, ActiveModeIndex = 0 } };
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(gpu, strip), ApplyReason.User);
        Assert.Single(client.ModeWrites);
        Assert.All(report.Results, r => Assert.Equal(DeviceOutcome.Missing, r.Outcome));
    }

    [Theory]
    [InlineData(ApplyReason.Startup)]
    [InlineData(ApplyReason.Wake)]
    public void Startup_with_power_on_and_no_look_sends_nothing(ApplyReason reason)
    {
        using var client = new FakeRgbClient(Devices.ApolloMsi3060Ti);
        var state = StateFor(Devices.ApolloMsi3060Ti); state.Power = Power.On;
        var report = new Applier(client, new MemoryLog()).Apply(state, reason);
        Assert.Empty(report.Results);
        Assert.Empty(client.ModeWrites);
        Assert.Empty(client.LedWrites);
        Assert.Equal(0, client.Reads);
    }

    [Fact]
    public void RestoreDevice_uses_original_rules_even_for_excluded_device()
    {
        var d = Devices.ZeusMsiX570;
        using var client = new FakeRgbClient(d);
        var state = StateFor(d);
        state.LastLook = new Look(Effect.Rainbow, 6, 20);
        state.Devices[0].Included = false;
        var result = new Applier(client, new MemoryLog()).RestoreDevice(state, state.Devices[0].Key);
        Assert.Equal(DeviceOutcome.Done, result.Outcome);
        Assert.Equal("original", result.ReasonCode);
        var mode = Assert.Single(client.ModeWrites).Mode;
        Assert.Equal("Static", mode.Name);
        Assert.Equal(100u, mode.Brightness);
        Assert.Equal(d.Modes[1].Colors, mode.Colors);
        Assert.Empty(client.LedWrites);
        Assert.Equal(Power.Off, state.Power);
    }

    [Fact]
    public void Mode_specific_color_and_brightness_follow_chosen_look()
    {
        using var client = new FakeRgbClient(Devices.ZeusMsiX570);
        var state = StateFor(Devices.ZeusMsiX570);
        state.Power = Power.On; state.LastLook = new Look(Effect.Solid, 6, 80);
        Assert.True(new Applier(client, new MemoryLog()).Apply(state, ApplyReason.User).AllDone);
        var mode = Assert.Single(client.ModeWrites).Mode;
        Assert.Equal("Static", mode.Name);
        Assert.Equal(80u, mode.Brightness);
        Assert.Equal(Palette.Colors[6], Assert.Single(mode.Colors));
        Assert.Empty(client.LedWrites);
    }

    [Fact]
    public void Original_per_led_colors_speed_and_direction_are_restored()
    {
        var d = Devices.ApolloMsi3060Ti with { ActiveModeIndex = 0 };
        using var client = new FakeRgbClient(d);
        var state = StateFor(d); state.Power = Power.On;
        state.Devices[0].Original = new OriginalLook { Trusted = true, ModeName = "Direct", Brightness = 4,
            Speed = 3, Direction = 1, LedColorsHex = new() { "#12ABCD" }, ModeColorsHex = new() { "#345678" } };
        Assert.True(new Applier(client, new MemoryLog()).Apply(state, ApplyReason.User).AllDone);
        var mode = Assert.Single(client.ModeWrites).Mode;
        Assert.Equal(4u, mode.Brightness);
        Assert.Equal(3u, mode.Speed);
        Assert.Equal(1u, mode.Direction);
        Assert.Equal(Rgb.FromHex("12ABCD"), Assert.Single(Assert.Single(client.LedWrites).Colors));
    }

    [Fact]
    public void Read_or_write_errors_are_retryable_failures()
    {
        using var client = new FakeRgbClient(Devices.ApolloMsi3060Ti);
        client.OnRead = _ => throw new IOException("disconnected");
        var applier = new Applier(client, new MemoryLog());
        var state = StateFor(Devices.ApolloMsi3060Ti);
        Assert.Equal(DeviceOutcome.Failed, Assert.Single(applier.Apply(state, ApplyReason.User).Results).Outcome);
        client.OnRead = null;
        client.OnMode = (_, _) => throw new IOException("disconnected");
        var report = applier.Apply(state, ApplyReason.User);
        Assert.True(report.HasRetryable);
        Assert.Equal("error", Assert.Single(report.Results).ReasonCode);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Protocol_and_utf8_errors_are_device_failures(bool badUtf8, bool duringVerification)
    {
        using var client = new FakeRgbClient(Devices.ApolloMsi3060Ti);
        client.OnRead = n => n == 1 && duringVerification ? client.Devices.ToArray()
            : throw (badUtf8 ? (Exception)new DecoderFallbackException("bad text") : new InvalidDataException("bad data"));
        var report = new Applier(client, new MemoryLog()).Apply(StateFor(Devices.ApolloMsi3060Ti), ApplyReason.User);
        var result = Assert.Single(report.Results);
        Assert.Equal(DeviceOutcome.Failed, result.Outcome);
        Assert.Equal("error", result.ReasonCode);
    }

    [Fact]
    public void Diagnostic_log_does_not_include_device_keys_or_serials()
    {
        var d = Devices.ApolloMsi3060Ti with { Serial = "private-serial", Location = "private-location" };
        using var client = new FakeRgbClient(d);
        var log = new MemoryLog();
        new Applier(client, log).Apply(StateFor(d), ApplyReason.User);
        Assert.Contains(log.Lines, line => line.Contains("msi-gpu-v1-direct-black") && line.Contains("Done"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("private-"));
    }
}
