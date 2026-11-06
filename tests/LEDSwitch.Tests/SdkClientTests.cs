using System;
using System.IO;
using System.Linq;
using System.Text;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace LEDSwitch.Tests;

public sealed class SdkClientTests
{
    private readonly ITestOutputHelper output;
    public SdkClientTests(ITestOutputHelper output) => this.output = output;
    [Theory]
    [InlineData(6u, 4u)] [InlineData(3u, 3u)]
    public void Negotiates_lower_protocol_version(uint serverVersion, uint expected)
    {
        using var server = new FakeSdkServer(serverVersion);
        using var client = SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(3));
        Assert.Equal(expected, client.ProtocolVersion);
        Assert.Equal(4u, BitConverter.ToUInt32(server.Packets.First(p => p.Id == 40).Data, 0));
    }
    [Fact]
    public void Reads_fixture_devices_roundtrip()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusGalax2070, Devices.ApolloMsi3060Ti);
        using var client = Connect(server);
        var devices = client.GetDevices();
        Assert.Equal(2, devices.Count);
        Assert.Equal("GALAX", devices[0].Vendor);
        Assert.Equal("GALAX / KFA2 RTX GPU", devices[0].Description);
        Assert.Equal(DeviceKind.Gpu, devices[0].Kind);
        Assert.Equal(Devices.ApolloMsi3060Ti.Name, devices[1].Name);
        Assert.Equal(19, devices[1].ActiveModeIndex);
        Assert.Equal(20, devices[1].Modes.Count);
        Assert.Equal(Devices.ApolloMsi3060Ti.Modes.Select(mode => mode.Name), devices[1].Modes.Select(mode => mode.Name));
        Assert.Equal(Devices.ApolloMsi3060Ti.Modes.Select(mode => mode.BrightnessMin), devices[1].Modes.Select(mode => mode.BrightnessMin));
        Assert.Equal(5u, devices[1].Modes[0].BrightnessMax);
        Assert.Equal(Devices.ApolloMsi3060Ti.Modes[0].Flags, devices[1].Modes[0].Flags);
        Assert.Equal(Devices.ApolloMsi3060Ti.Modes[0].Colors, devices[1].Modes[0].Colors);
        Assert.Equal(Devices.ApolloMsi3060Ti.LedColors, devices[1].LedColors);
    }
    [Fact]
    public void UpdateMode_sends_mode_index_and_values()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusMsiX570);
        using var client = Connect(server);
        client.UpdateMode(0, Devices.ZeusMsiX570.Modes[1] with { Brightness = 67, Colors = new[] { new Rgb(10, 20, 30) } });
        client.GetDevices();
        var packet = server.Packets.Single(p => p.Id == 1101);
        using var reader = new BinaryReader(new MemoryStream(packet.Data));
        Assert.Equal(packet.Data.Length, (int)reader.ReadUInt32());
        Assert.Equal(1, reader.ReadInt32());
        var length = reader.ReadUInt16();
        Assert.Equal("Static\0", Encoding.UTF8.GetString(reader.ReadBytes(length)));
        reader.ReadInt32();
        for (var field = 0; field < 8; field++) reader.ReadUInt32();
        Assert.Equal(67u, reader.ReadUInt32());
        reader.ReadUInt32(); reader.ReadUInt32();
        Assert.Equal(1, reader.ReadUInt16());
        Assert.Equal(new byte[] { 10, 20, 30, 0 }, reader.ReadBytes(4));
    }
    [Fact]
    public void UpdateLeds_sends_all_colors()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusGalax2070);
        using var client = Connect(server);
        client.UpdateLeds(0, new[] { Rgb.Black, new Rgb(1, 2, 3) });
        client.GetDevices();
        var packet = server.Packets.Single(p => p.Id == 1050);
        Assert.Equal(new byte[] { 14, 0, 0, 0, 2, 0, 0, 0, 0, 0, 1, 2, 3, 0 }, packet.Data);
    }
    [Fact]
    public void Skips_unsolicited_device_list_updated()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusGalax2070) { NotifyBeforeCount = true };
        using var client = Connect(server);
        Assert.Single(client.GetDevices());
        Assert.True(client.DeviceListChanged);
        server.NotifyBeforeCount = false;
        client.GetDevices();
        Assert.False(client.DeviceListChanged);
    }
    [Fact]
    public void Client_sends_only_allowed_packets()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusGalax2070);
        using var client = Connect(server);
        client.GetDevices();
        client.UpdateMode(0, Devices.ZeusGalax2070.Modes[0]);
        client.UpdateLeds(0, new[] { Rgb.Black });
        client.GetDevices();
        Assert.All(server.Packets, packet => Assert.Contains(packet.Id, new uint[] { 40, 50, 0, 1, 1101, 1050 }));
    }
    [Fact]
    public void Truncated_controller_data_is_rejected()
    {
        var bytes = ControllerDataWriter.Write(Devices.ZeusGalax2070, 4);
        Array.Resize(ref bytes, bytes.Length - 1);
        Assert.Throws<InvalidDataException>(() => ControllerDataReader.Read(0, bytes, 4));
    }
    [LiveFact]
    public void Reads_apollo_devices()
    {
        using var client = SdkClient.Connect("127.0.0.1", 26742, "LED Switch", TimeSpan.FromSeconds(10));
        var devices = client.GetDevices();
        output.WriteLine("Negotiated protocol: " + client.ProtocolVersion);
        foreach (var device in devices) output.WriteLine(device.Name + " | " + device.Kind);
        Assert.Contains(devices, device => device.Name == "MSI GeForce RTX 3060 Ti Gaming X LHR");
        Assert.Equal(5u, devices.Single(device => device.Kind == DeviceKind.Gpu).FindMode("Direct")!.BrightnessMax);
    }
    private static SdkClient Connect(FakeSdkServer server)
        => SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(3));

    [Fact]
    public void Response_can_take_two_seconds_after_one_second_connection_attempt()
    {
        using var server = new FakeSdkServer(6, Devices.ZeusGalax2070) { CountResponseDelay = TimeSpan.FromSeconds(2) };
        using var client = SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(1));
        Assert.Equal(Devices.ZeusGalax2070.Name, Assert.Single(client.GetDevices()).Name);
    }
}
