using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.Platform;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class ServerHostTests
{
    private sealed class QuietLog : ILog { public void Info(string message) { } }
    private sealed class ClosingClock : IClock
    {
        public DateTime Now => DateTime.MinValue;
        public List<TimeSpan> Sleeps { get; } = new();
        public Action<TimeSpan>? OnSleep { get; set; }
        public void Sleep(TimeSpan delay) { Sleeps.Add(delay); OnSleep?.Invoke(delay); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Waits_for_device_writes_before_closing_server(bool ledWrite)
    {
        var client = new FakeRgbClient(Devices.ApolloMsi3060Ti);
        var clock = new ClosingClock(); var closed = false;
        clock.OnSleep = delay =>
        {
            Assert.Equal(TimeSpan.FromSeconds(3), delay);
            Assert.False(client.IsDisposed);
            Assert.False(closed);
        };
        using var connection = new OwnServerHost.OwnedConnection(client, clock, new QuietLog(), () =>
        {
            Assert.True(client.IsDisposed);
            Assert.Single(clock.Sleeps);
            closed = true;
        });
        if (ledWrite) connection.UpdateLeds(0, new[] { Rgb.Black });
        else connection.UpdateMode(0, Devices.ApolloMsi3060Ti.Modes[0]);
        connection.Dispose();
        connection.Dispose();
        Assert.True(closed);
        Assert.Single(clock.Sleeps);
    }

    [Fact]
    public void No_wait_when_nothing_was_written()
    {
        var client = new FakeRgbClient(Devices.ApolloMsi3060Ti);
        var clock = new ClosingClock(); var closed = false;
        using var connection = new OwnServerHost.OwnedConnection(client, clock, new QuietLog(), () => closed = true);
        Assert.NotEmpty(connection.GetDevices());
        connection.Dispose();
        Assert.True(client.IsDisposed);
        Assert.True(closed);
        Assert.Empty(clock.Sleeps);
    }
    [Fact]
    public void OwnServerHost_reports_port_in_use()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var host = new OwnServerHost(new OpenRgbLaunch("not-started.exe", "not-created", port), new QuietLog(), new FakeClock(), TimeSpan.FromSeconds(2));
            Assert.Equal("port-in-use", Assert.Throws<ConnectFailedException>(() => host.Connect()).ReasonCode);
        }
        finally { listener.Stop(); }
    }
    [LiveFact]
    public void OwnServerHost_can_restart_after_read_only_detection()
    {
        Assert.Empty(Process.GetProcessesByName("OpenRGB"));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "LEDSwitch.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var exe = Path.Combine(root!.FullName, ".cache", "OpenRGB", "OpenRGB.exe");
        var config = Path.Combine(root.FullName, ".cache", "m2-review", "restart-config");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var host = new OwnServerHost(new OpenRgbLaunch(exe, config), new FileLog(Path.Combine(config, "host.log")), new SystemClock(), TimeSpan.FromSeconds(90));
            Assert.NotEmpty(host.Connect().GetDevices());
        }
        Assert.Empty(Owned(exe));
    }
    [LiveFact]
    public void OwnServerHost_starts_and_cleans_up()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "LEDSwitch.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var exe = Path.Combine(root!.FullName, ".cache", "OpenRGB", "OpenRGB.exe");
        var config = Path.Combine(root.FullName, ".cache", "task7-config");
        Assert.Empty(Owned(exe));
        using (var host = new OwnServerHost(new OpenRgbLaunch(exe, config), new QuietLog(), new SystemClock(), TimeSpan.FromSeconds(90)))
            Assert.NotEmpty(host.Connect().GetDevices());
        Assert.True(SpinWaitForExit(exe));
    }
    private static int[] Owned(string exe)
    {
        var ids = new List<int>();
        foreach (var process in Process.GetProcessesByName("OpenRGB"))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) ids.Add(process.Id);
                }
                catch (InvalidOperationException) { /* The process exited after enumeration. */ }
            }
        }
        return ids.ToArray();
    }
    private static bool SpinWaitForExit(string exe)
    {
        var elapsed = Stopwatch.StartNew();
        while (Owned(exe).Length > 0 && elapsed.Elapsed < TimeSpan.FromSeconds(5)) System.Threading.Thread.Sleep(100);
        return Owned(exe).Length == 0;
    }
}
