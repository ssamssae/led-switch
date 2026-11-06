using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using LEDSwitch.Core;
using LEDSwitch.Platform;

namespace LEDSwitch.OpenRgb;

public sealed class ConnectFailedException : Exception
{
    public string ReasonCode { get; }
    public ConnectFailedException(string reasonCode, Exception? inner = null)
        : base("OpenRGB connection failed: " + reasonCode, inner) => ReasonCode = reasonCode;
}

public interface IServerHost : IDisposable { IRgbClient Connect(); }

public sealed class OwnServerHost : IServerHost
{
    private readonly OpenRgbLaunch launch;
    private readonly ILog log;
    private readonly IClock clock;
    private readonly TimeSpan timeout;
    private Process? process;
    private JobObject? job;
    private IRgbClient? client;
    private bool disposed;

    public OwnServerHost(OpenRgbLaunch launch, ILog log, IClock clock, TimeSpan connectTimeout)
    { this.launch = launch; this.log = log; this.clock = clock; timeout = connectTimeout; }

    public IRgbClient Connect()
    {
        if (disposed) throw new ObjectDisposedException(nameof(OwnServerHost));
        if (client != null) return client;
        var arguments = launch.Arguments;
        if (PortIsOpen(launch.Host, launch.Port)) throw new ConnectFailedException("port-in-use");
        try
        {
            Directory.CreateDirectory(launch.ConfigDir);
            job = new JobObject();
            process = Process.Start(new ProcessStartInfo
            {
                FileName = launch.ExePath, Arguments = arguments, UseShellExecute = false,
                CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(launch.ExePath))!
            }) ?? throw new ConnectFailedException("server-exited");
            job.Attach(process);
            log.Info("OpenRGB started PID " + process.Id);
            var started = clock.Now;
            while (clock.Now - started < timeout)
            {
                if (process.HasExited) throw new ConnectFailedException("server-exited");
                try
                {
                    var connected = SdkClient.Connect(launch.Host, launch.Port, "LED Switch",
                        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));
                    return client = new OwnedConnection(connected, clock, log, CloseProcess);
                }
                catch (Exception error) when (error is SocketException or TimeoutException or IOException) { }
                clock.Sleep(TimeSpan.FromMilliseconds(200));
            }
            throw new ConnectFailedException("timeout");
        }
        catch (Exception error)
        {
            Dispose();
            if (error is ConnectFailedException or InvalidDataException or DecoderFallbackException) throw;
            throw new ConnectFailedException("server-exited", error);
        }
    }

    private static bool PortIsOpen(string host, int port)
    {
        using var probe = new TcpClient();
        try
        {
            var pending = probe.BeginConnect(host, port, null, null);
            using (pending.AsyncWaitHandle)
            {
                if (!pending.AsyncWaitHandle.WaitOne(250)) return false;
                probe.EndConnect(pending); return true;
            }
        }
        catch (SocketException) { return false; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (client != null) client.Dispose();
        else CloseProcess();
    }

    private void CloseProcess()
    {
        job?.Dispose();
        if (process != null)
        {
            try
            {
                if (!process.HasExited && !process.WaitForExit(5000)) { process.Kill(); process.WaitForExit(5000); }
                // Windows can signal process exit before the TCP listener disappears.
                // Wait only for our stopped server's port to close; never stop another
                // listener or relax the port-in-use check on the next connection.
                var closing = Stopwatch.StartNew();
                while (PortIsOpen(launch.Host, launch.Port) && closing.Elapsed < TimeSpan.FromSeconds(5))
                    clock.Sleep(TimeSpan.FromMilliseconds(100));
            }
            finally { process.Dispose(); }
        }
    }

    // Only this connection owns a child server. Existing servers keep their own lifetime.
    internal sealed class OwnedConnection : IRgbClient
    {
        private readonly IRgbClient inner;
        private readonly IClock clock;
        private readonly ILog log;
        private readonly Action closeServer;
        private bool written, disposed;
        public OwnedConnection(IRgbClient inner, IClock clock, ILog log, Action closeServer)
        { this.inner = inner; this.clock = clock; this.log = log; this.closeServer = closeServer; }
        public uint ProtocolVersion => inner.ProtocolVersion;
        public bool DeviceListChanged => inner.DeviceListChanged;
        public IReadOnlyList<DeviceInfo> GetDevices() => inner.GetDevices();
        public void UpdateMode(int deviceIndex, ModeInfo mode)
        { inner.UpdateMode(deviceIndex, mode); written = true; }
        public void UpdateLeds(int deviceIndex, IReadOnlyList<Rgb> colors)
        { inner.UpdateLeds(deviceIndex, colors); written = true; }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                if (written)
                {
                    // SDK replies describe server memory, before the device thread finishes.
                    try { log.Info("OpenRGB waiting 3s for device writes"); }
                    finally { clock.Sleep(TimeSpan.FromSeconds(3)); }
                }
            }
            finally
            {
                try { inner.Dispose(); }
                finally { closeServer(); }
            }
        }
    }
}

public sealed class ExistingServerHost : IServerHost
{
    private readonly string host;
    private readonly int port;
    private readonly ILog log;
    private readonly IClock clock;
    private readonly TimeSpan timeout;
    private IRgbClient? client;
    private bool disposed;
    public ExistingServerHost(string host, int port, ILog log, IClock clock, TimeSpan connectTimeout)
    { this.host = host; this.port = port; this.log = log; this.clock = clock; timeout = connectTimeout; }
    public IRgbClient Connect()
    {
        if (disposed) throw new ObjectDisposedException(nameof(ExistingServerHost));
        if (client != null) return client;
        var started = clock.Now;
        while (clock.Now - started < timeout)
        {
            try { return client = SdkClient.Connect(host, port, "LED Switch", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10)); }
            catch (Exception error) when (error is SocketException or TimeoutException or IOException) { }
            clock.Sleep(TimeSpan.FromMilliseconds(200));
        }
        log.Info("Existing OpenRGB connection timeout");
        throw new ConnectFailedException("timeout");
    }
    public void Dispose() { if (disposed) return; disposed = true; client?.Dispose(); }
}
