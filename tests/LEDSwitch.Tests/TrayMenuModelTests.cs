using System.Globalization;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class TrayMenuModelTests
{
    [Fact]
    public void Tray_texts_follow_power()
    {
        var c = new FakeAppController(Devices.ZeusMsiX570);
        var vm = new TrayMenuModel(c, Strings.For(new CultureInfo("ko-KR")));
        Assert.Equal("LED 스위치 · 지금 켜짐", vm.HeaderText); Assert.Equal("불 끄기", vm.PowerItemText);
        Assert.Equal(8, vm.ColorNames.Count); Assert.Equal("파랑", vm.ColorNames[6]);
        Assert.Equal("색 고르기", vm.ColorsText); Assert.Equal("창 열기", vm.OpenText); Assert.Equal("끝내기", vm.QuitText);
        c.SetPower(Power.Off); Assert.Equal("LED 스위치 · 지금 꺼짐", vm.HeaderText); Assert.Equal("불 켜기", vm.PowerItemText);
    }
}
