using System;
using System.IO;
using LEDSwitch.Core;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class StateStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "LEDSwitchTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(directory, "state.json");
    public StateStoreTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);
    [Fact]
    public void Missing_file_gives_new_state()
    {
        var state = new StateStore(FilePath, new FakeClock()).LoadOrNew();
        Assert.Equal(Power.On, state.Power);
        Assert.Null(state.LastLook);
        Assert.False(state.FirstRunDone);
    }
    [Fact]
    public void Roundtrip_keeps_all_fields()
    {
        var state = Example();
        var store = new StateStore(FilePath, new FakeClock());
        store.Save(state);
        var read = store.LoadOrNew();
        Assert.Equal(1, read.Version);
        Assert.Equal(Power.Off, read.Power);
        Assert.Equal(state.LastLook, read.LastLook);
        Assert.True(read.FirstRunDone);
        Assert.True(read.LegacyTaskRemoved);
        Assert.Equal(AdminStepState.Declined, read.AdminStep);
        var device = Assert.Single(read.Devices);
        Assert.Equal("gpu", device.Key);
        Assert.Equal("Example GPU", device.Name);
        Assert.Equal(DeviceKind.Gpu, device.Kind);
        Assert.True(device.Included);
        Assert.Equal("Static", device.Original!.ModeName);
        Assert.Equal(5u, device.Original.Speed);
        Assert.Equal(90u, device.Original.Brightness);
        Assert.Equal(3u, device.Original.Direction);
        Assert.True(device.Original.Trusted);
        Assert.Equal("#123456", Assert.Single(device.Original.ModeColorsHex));
        Assert.Equal("#ABCDEF", Assert.Single(device.Original.LedColorsHex));
    }
    [Theory]
    [InlineData("{bad")] [InlineData("null")] [InlineData("{}")]
    public void Corrupt_state_is_kept_and_replaced(string corrupt)
    {
        File.WriteAllText(FilePath, corrupt);
        var store = new StateStore(FilePath, new FakeClock());
        Assert.Equal(Power.On, store.LoadOrNew().Power);
        Assert.Equal(corrupt, File.ReadAllText(FilePath + ".bad-20261105170000"));
        store.Save(new AppState());
        Assert.Equal(Power.On, store.LoadOrNew().Power);
    }
    [Fact]
    public void Save_leaves_no_tmp_file()
    {
        var store = new StateStore(FilePath, new FakeClock());
        store.Save(new AppState());
        store.Save(Example());
        Assert.False(File.Exists(FilePath + ".tmp"));
        Assert.Equal(Power.Off, store.LoadOrNew().Power);
    }
    [Fact]
    public void Deep_copy_owns_device_and_original_lists()
    {
        var state = Example();
        var copy = state.DeepCopy();
        copy.Devices[0].Included = false;
        copy.Devices[0].Original!.LedColorsHex[0] = "#000000";
        Assert.True(state.Devices[0].Included);
        Assert.Equal("#ABCDEF", state.Devices[0].Original!.LedColorsHex[0]);
    }
    private static AppState Example()
    {
        var state = new AppState { Power = Power.Off, LastLook = new Look(Effect.Breathing, 6, 80),
            FirstRunDone = true, AdminStep = AdminStepState.Declined, LegacyTaskRemoved = true };
        state.Devices.Add(new DeviceState { Key = "gpu", Name = "Example GPU", Kind = DeviceKind.Gpu, Included = true,
            Original = new OriginalLook { ModeName = "Static", Trusted = true, Speed = 5, Brightness = 90, Direction = 3,
                ModeColorsHex = new() { "#123456" }, LedColorsHex = new() { "#ABCDEF" } } });
        return state;
    }
}
