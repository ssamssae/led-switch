using System.Globalization;
using System.Linq;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class MainViewModelTests
{
    private static Strings Ko => Strings.For(new CultureInfo("ko-KR"));
    [Theory]
    [InlineData("ko-KR", "breathing", "숨쉬기를 지원하지 않아 단색으로 켰어요")]
    [InlineData("ko-KR", "rainbow", "무지개를 지원하지 않아 단색으로 켰어요")]
    [InlineData("en-US", "breathing", "Breathing isn't supported, so it's on in Solid")]
    [InlineData("en-US", "rainbow", "Rainbow isn't supported, so it's on in Solid")]
    public void Part_rows_show_effect_unsupported_note(string culture, string effect, string expected)
    {
        var c = new FakeAppController(Devices.ZeusMsiX570);
        c.LastReport = new ApplyReport(Power.On, new[] { new DeviceResult(c.State.Devices[0].Key, "board", DeviceOutcome.Done, "done", "effect-unsupported:" + effect) });
        using var vm = new MainViewModel(c, Strings.For(new CultureInfo(culture)));
        Assert.Equal(expected, Assert.Single(vm.Parts).SubText);
    }
    [Fact]
    public void Unknown_note_keeps_the_motherboard_advisory()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570);
        c.LastReport = new ApplyReport(Power.On, new[] { new DeviceResult(c.State.Devices[0].Key, "board", DeviceOutcome.Done, "done", "future-note") });
        using var vm = new MainViewModel(c, Ko);
        Assert.Equal("연결된 팬·LED 띠도 함께", Assert.Single(vm.Parts).SubText);
    }
    [Theory]
    [InlineData("ko-KR", "no-on-mode", "켜지 못함 · 켤 수 있는 모드가 없어요")]
    [InlineData("ko-KR", "no-solid-mode", "켜지 못함 · 단색으로 켤 수 있는 모드가 없어요")]
    [InlineData("en-US", "no-on-mode", "Couldn't turn on · It has no mode that turns it on")]
    [InlineData("en-US", "no-solid-mode", "Couldn't turn on · It has no mode for a solid color")]
    [InlineData("ko-KR", "verify-failed", "켜지 못함 · 켜졌는지 확인하지 못했어요")]
    [InlineData("en-US", "verify-failed", "Couldn't turn on · Couldn't confirm it turned on")]
    public void Part_rows_on_failure_texts(string culture, string reason, string expected)
    {
        var c = new FakeAppController(Devices.ZeusMsiX570);
        c.LastReport = new ApplyReport(Power.On, new[] { new DeviceResult(c.State.Devices[0].Key, "board", DeviceOutcome.NotPossible, reason, null) });
        using var vm = new MainViewModel(c, Strings.For(new CultureInfo(culture)));
        Assert.Equal(expected, Assert.Single(vm.Parts).SubText);
    }
    [Theory]
    [InlineData(ConnectionStatus.Connecting, true, true, false, "불빛 장치에 연결하는 중…")]
    [InlineData(ConnectionStatus.Failed, true, true, false, "불빛 장치에 연결하지 못했어요. 잠시 뒤 다시 시도해 주세요.")]
    [InlineData(ConnectionStatus.Connected, false, true, false, "불빛 부품을 찾지 못했어요")]
    [InlineData(ConnectionStatus.Connected, true, true, false, "지금 켜짐")]
    [InlineData(ConnectionStatus.Connected, true, false, false, "지금 꺼짐")]
    [InlineData(ConnectionStatus.Connected, true, false, true, "지금 꺼짐 · 1개는 끄지 못함")]
    public void Status_texts(ConnectionStatus connection, bool found, bool on, bool failed, string expected)
    {
        var c = new FakeAppController(found ? new[] { Devices.ZeusMsiX570 } : new DeviceInfo[0]);
        c.Connection = connection; c.State.Power = on ? Power.On : Power.Off;
        if (failed) c.LastReport = new ApplyReport(Power.Off, new[] { new DeviceResult(c.State.Devices[0].Key, "part", DeviceOutcome.Failed, "error", null) });
        using var vm = new MainViewModel(c, Ko);
        Assert.Equal(expected, vm.StatusText);
        Assert.Equal(on ? "불 끄기" : "불 켜기", vm.BigButtonText);
    }
    [Fact]
    public void Status_counts_missing_as_not_off()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570); c.State.Power = Power.Off;
        c.LastReport = new ApplyReport(Power.Off, new[] { new DeviceResult("missing", "part", DeviceOutcome.Missing, "missing", null) });
        using var vm = new MainViewModel(c, Ko);
        Assert.Equal("지금 꺼짐 · 1개는 끄지 못함", vm.StatusText);
    }
    [Fact]
    public void Look_summary_formats()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570); using var vm = new MainViewModel(c, Ko);
        Assert.Equal("원래 효과", vm.LookSummaryText);
        Assert.Equal(6, vm.SelectedColorIndex); Assert.Equal(80, vm.Brightness); Assert.Null(c.State.LastLook);
        c.SetLook(new Look(Effect.Solid, 6, 80)); Assert.Equal("파랑 · 단색", vm.LookSummaryText);
        c.SetLook(new Look(Effect.Breathing, 1, 50)); Assert.Equal("빨강 · 숨쉬기", vm.LookSummaryText);
        c.SetLook(new Look(Effect.Rainbow, 6, 80)); Assert.Equal("무지개", vm.LookSummaryText);
    }
    [Fact]
    public void Picking_color_while_off_turns_on()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570); c.State.Power = Power.Off;
        using var vm = new MainViewModel(c, Ko); Assert.True(vm.ShowPickHint);
        vm.ColorClicked(1);
        Assert.Equal(new[] { "look", "power:On" }, c.Calls);
        Assert.Equal(new Look(Effect.Solid, 1, 80), c.State.LastLook);
        Assert.False(vm.ShowPickHint);
        c.Calls.Clear(); c.State.Power = Power.Off; vm.EffectClicked(Effect.Breathing);
        Assert.Equal(new[] { "look", "power:On" }, c.Calls);
    }
    [Fact]
    public void Brightness_drag_applies_once_on_release()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570); using var vm = new MainViewModel(c, Ko);
        for (var i = 0; i < 10; i++) vm.BrightnessChanging(i * 10);
        Assert.Empty(c.Calls); Assert.Equal(90, vm.Brightness);
        vm.BrightnessReleased(); Assert.Equal("look", Assert.Single(c.Calls));
        Assert.Equal(90, c.State.LastLook!.Brightness);
        vm.BrightnessReleased(); Assert.Single(c.Calls);
    }
    [Fact]
    public void Part_rows_texts()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570, Devices.RazerDeathAdderV2Pro, Devices.RainbowOnly);
        c.LastReport = new ApplyReport(Power.Off, new[] { new DeviceResult(c.State.Devices[2].Key, "part", DeviceOutcome.NotPossible, "no-off-mode", null) });
        using var vm = new MainViewModel(c, Ko);
        Assert.Equal("연결된 팬·LED 띠도 함께", vm.Parts[0].SubText);
        Assert.Equal("주변기기라 처음엔 빼 둬요", vm.Parts[1].SubText);
        Assert.Equal("빼 둠", vm.Parts[1].IncludeText);
        Assert.Equal("끄지 못함 · 끌 수 있는 모드가 없어요", vm.Parts[2].SubText);
        Assert.Equal("부품 2개에 적용 · PC를 다시 켜도 그대로예요", vm.ApplyCountText);
        c.CurrentDevices = c.CurrentDevices.Take(1).ToArray();
        Assert.Equal("부품 1개에 적용 · PC를 다시 켜도 그대로예요", vm.ApplyCountText);
        vm.IncludeClicked(c.State.Devices[1].Key); Assert.True(c.State.Devices[1].Included);
    }
}
