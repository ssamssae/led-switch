using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using LEDSwitch.Cli;
using LEDSwitch.Core;
using LEDSwitch.OpenRgb;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using LEDSwitch.Tests.Fixtures;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class CliRunnerTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "LEDSwitch-CLI-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock clock = new();
    private readonly MemoryLog log = new();
    private StateStore Store => new(Path.Combine(folder, "state.json"), clock);
    private sealed class Host : IServerHost
    {
        private readonly IRgbClient client;
        public bool Disposed { get; private set; }
        public Host(IRgbClient client) => this.client = client;
        public IRgbClient Connect() => client;
        public void Dispose() { Disposed = true; client.Dispose(); }
    }
    public CliRunnerTests() => Directory.CreateDirectory(folder);
    private void AddOpenRgb()
    {
        Directory.CreateDirectory(Path.Combine(folder, "OpenRGB"));
        File.WriteAllText(Path.Combine(folder, "OpenRGB", "OpenRGB.exe"), "fixture, never executed");
    }
    private CliEnvironment Env(Func<IServerHost> host, bool legacy = false)
        => new(folder, Store, host, () => legacy, log, clock);

    [Fact]
    public void Cli_returns_4_when_openrgb_missing()
    {
        var called = false;
        Assert.Equal(4, CliRunner.Run(ProgramMode.CliOff, Env(() => { called = true; throw new Exception(); })));
        Assert.False(called);
        Assert.False(File.Exists(Path.Combine(folder, "state.json")));
    }

    [Fact]
    public void Cli_returns_2_when_no_devices()
    {
        AddOpenRgb(); using var client = new FakeRgbClient(); var host = new Host(client);
        Assert.Equal(2, CliRunner.Run(ProgramMode.CliOff, Env(() => host)));
        Assert.True(host.Disposed);
        Assert.Empty(client.ModeWrites);
    }

    [Fact]
    public void Cli_returns_2_on_connection_failure()
    {
        AddOpenRgb();
        Assert.Equal(2, CliRunner.Run(ProgramMode.CliOff, Env(() => throw new ConnectFailedException("port-in-use"))));
        Assert.Contains(log.Lines, line => line.Contains("port-in-use"));
    }

    [Fact]
    public void Cli_returns_2_on_protocol_error()
    {
        AddOpenRgb();
        using var server = new FakeSdkServer(6, Devices.ZeusMsiX570)
        { ControllerDataTransform = bytes => { bytes[0] ^= 1; return bytes; } };
        Assert.Equal(2, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(
            SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(1))))));
        Assert.Contains("cli-error · InvalidDataException", log.Lines);
    }

    [Fact]
    public void Cli_returns_2_on_bad_utf8_name()
    {
        AddOpenRgb();
        using var server = new FakeSdkServer(6, Devices.ZeusMsiX570)
        { ControllerDataTransform = bytes => { bytes[10] = 0xff; return bytes; } };
        Assert.Equal(2, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(
            SdkClient.Connect("127.0.0.1", server.Port, "LED Switch", TimeSpan.FromSeconds(1))))));
        Assert.Contains("cli-error · DecoderFallbackException", log.Lines);
    }

    [Fact]
    public void Cli_returns_2_when_protocol_error_occurs_during_apply()
    {
        AddOpenRgb();
        using var client = new FakeRgbClient(Devices.ZeusMsiX570);
        client.OnRead = n => n <= 6 ? client.Devices : throw new InvalidDataException("bad data");
        Assert.Equal(2, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(client))));
        Assert.Contains("cli-error · InvalidDataException", log.Lines);
    }

    [Fact]
    public void Cli_saves_original_before_off_and_restores_it_on()
    {
        AddOpenRgb();
        var device = Devices.ZeusMsiX570;
        using var client = new FakeRgbClient(device);
        client.OnMode = (index, mode) =>
        {
            var saved = Store.LoadOrNew();
            Assert.True(saved.FirstRunDone);
            Assert.Equal("Static", saved.Devices[0].Original!.ModeName);
            client.Devices[0] = client.Devices[0] with { ActiveModeIndex = mode.Index };
        };
        var host = new Host(client);
        Assert.Equal(0, CliRunner.Run(ProgramMode.CliOff, Env(() => host)));
        Assert.Equal(Power.Off, Store.LoadOrNew().Power);
        Assert.True(host.Disposed);
        using var onClient = new FakeRgbClient(client.Devices[0]);
        Assert.Equal(0, CliRunner.Run(ProgramMode.CliOn, Env(() => new Host(onClient))));
        Assert.Equal("Static", Assert.Single(onClient.ModeWrites).Mode.Name);
        Assert.Equal(Power.On, Store.LoadOrNew().Power);
    }

    [Fact]
    public void Cli_returns_1_for_unsupported_included_device()
    {
        AddOpenRgb(); using var client = new FakeRgbClient(Devices.RainbowOnly);
        Assert.Equal(1, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(client))));
        Assert.Equal(Power.Off, Store.LoadOrNew().Power);
    }

    [Fact]
    public void Cli_keeps_exclusions_and_untrusted_original_from_legacy_task()
    {
        AddOpenRgb(); using var client = new FakeRgbClient(Devices.ZeusMsiX570);
        var state = ApplierTests.StateFor(Devices.ZeusMsiX570);
        state.Devices[0].Included = false; Store.Save(state);
        Assert.Equal(0, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(client))));
        Assert.Empty(client.ModeWrites);
        File.Delete(Path.Combine(folder, "state.json"));
        using var legacyClient = new FakeRgbClient(Devices.ZeusMsiX570);
        Assert.Equal(0, CliRunner.Run(ProgramMode.CliOn, Env(() => new Host(legacyClient), legacy: true)));
        Assert.False(Store.LoadOrNew().Devices[0].Original!.Trusted);
        Assert.Equal("Rainbow", Assert.Single(legacyClient.ModeWrites).Mode.Name);
    }

    [Fact]
    public void Cli_retries_missing_saved_device_until_it_appears()
    {
        AddOpenRgb();
        var gpu = Devices.ApolloMsi3060Ti;
        var strip = Devices.StaticOnly with { Index = 1 };
        Store.Save(ApplierTests.StateFor(gpu, strip));
        using var client = new FakeRgbClient(gpu, strip);
        // Stable detection takes six reads, then the first apply and its verification take two.
        client.OnRead = n => n <= 8 ? new[] { client.Devices[0] } : client.Devices.ToArray();
        Assert.Equal(0, CliRunner.Run(ProgramMode.CliOff, Env(() => new Host(client))));
        Assert.Single(clock.Sleeps, delay => delay == TimeSpan.FromSeconds(15));
        Assert.Contains(client.ModeWrites, write => write.Device == strip.Index);
    }

    [LiveFact]
    public void Cli_controls_apollo_gpu_off_then_on()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "LEDSwitch.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var exe = Path.Combine(root!.FullName, "artifacts", "m1", "LEDSwitch.exe");
        Assert.True(File.Exists(exe), "Stage the M1 executable and OpenRGB folder before the live test.");
        Assert.Equal(0, ProcessCount("LEDSwitch"));
        Assert.Equal(0, ProcessCount("OpenRGB"));
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LEDSwitch");
        var store = new StateStore(Path.Combine(dataDir, "state.json"), new SystemClock());
        var evidence = Path.Combine(root.FullName, ".cache", "live-cli");
        Directory.CreateDirectory(evidence);
        var summary = "";
        var logPath = Path.Combine(dataDir, "led-switch.log");
        var logBefore = File.Exists(logPath) ? File.ReadAllText(logPath) : "";
        foreach (var argument in new[] { "--off", "--on" })
        {
            using var process = Process.Start(new ProcessStartInfo(exe, argument)
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
            Assert.NotNull(process);
            try
            {
                Assert.True(process!.WaitForExit(180000), "M1 CLI timed out.");
                summary += argument + " exit=" + process.ExitCode + Environment.NewLine;
                File.WriteAllText(Path.Combine(evidence, "live-summary.txt"), summary);
                var currentLog = File.ReadAllText(logPath);
                File.WriteAllText(Path.Combine(evidence, "cli.log"), currentLog.StartsWith(logBefore, StringComparison.Ordinal)
                    ? currentLog.Substring(logBefore.Length) : currentLog);
                Assert.Equal(0, process.ExitCode);
            }
            finally
            {
                if (!process!.HasExited) { process.Kill(); process.WaitForExit(5000); }
            }
            var state = store.LoadOrNew();
            Assert.Equal(argument == "--off" ? Power.Off : Power.On, state.Power);
            Assert.Equal("MSI GeForce RTX 3060 Ti Gaming X LHR", Assert.Single(state.Devices, d => d.Included).Name);
            Assert.All(state.Devices.Where(d => d.Kind is DeviceKind.Mouse or DeviceKind.Keyboard), d => Assert.False(d.Included));
            Assert.Equal(0, ProcessCount("OpenRGB"));
        }
        Assert.Equal(0, ProcessCount("LEDSwitch"));
        var logText = File.ReadAllText(Path.Combine(evidence, "cli.log"));
        Assert.Contains("msi-gpu-v1-direct-black · Done", logText);
        Assert.Contains("· Done", logText);
        Assert.Equal(2, logText.Split(new[] { "OpenRGB waiting 3s for device writes" }, StringSplitOptions.None).Length - 1);
        File.AppendAllText(Path.Combine(evidence, "live-summary.txt"), "LEDSwitch=0 OpenRGB=0; visual confirmation pending" + Environment.NewLine);
    }

    private static int ProcessCount(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var process in processes) process.Dispose();
        return processes.Length;
    }

    public void Dispose() => Directory.Delete(folder, true);
}
