using System.Globalization;
using System.Linq;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class ScanViewModelTests
{
    [Fact]
    public void Scan_rows_show_found_and_ram_searching()
    {
        var c = new FakeAppController(Devices.ZeusGalax2070, Devices.ZeusMsiX570) { Detecting = true };
        using var vm = new ScanViewModel(c, Strings.For(new CultureInfo("ko-KR")));
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("찾음", vm.Rows[0].StatusText);
        Assert.Equal("메인보드 · 연결된 팬·LED 띠 포함", vm.Rows[1].KindText);
        Assert.Equal("램", vm.Rows.Last().KindText); Assert.Equal("찾는 중…", vm.Rows.Last().StatusText);
        Assert.False(vm.IsDone); Assert.True(vm.ShowAdminHint);
        c.Detecting = false; c.RaiseChanged(); Assert.True(vm.IsDone); Assert.Equal(2, vm.Rows.Count);
        c.State.AdminStep = AdminStepState.Done; c.RaiseChanged(); Assert.False(vm.ShowAdminHint);
        c.State.AdminStep = AdminStepState.None; c.ProgramFilesInstalled = true; c.RaiseChanged(); Assert.False(vm.ShowAdminHint);
    }
}
