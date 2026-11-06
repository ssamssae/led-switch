using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LEDSwitch.Core;

namespace LEDSwitch.OpenRgb;

public sealed class SdkClient : IRgbClient
{
    public const uint MaxProtocolVersion = 4;
    private const uint MaxPacketBytes = 16 * 1024 * 1024;
    private readonly TcpClient socket;
    private readonly NetworkStream stream;
    private readonly BinaryReader reader;
    private readonly BinaryWriter writer;
    private readonly object gate = new();
    private readonly int timeoutMs;
    private int disposed;
    public uint ProtocolVersion { get; private set; }
    public bool DeviceListChanged { get; private set; }

    private SdkClient(TcpClient socket, int timeoutMs)
    {
        this.socket = socket; this.timeoutMs = timeoutMs;
        stream = socket.GetStream(); stream.ReadTimeout = timeoutMs; stream.WriteTimeout = timeoutMs;
        reader = new BinaryReader(stream, Encoding.UTF8, true);
        writer = new BinaryWriter(stream, Encoding.UTF8, true);
    }

    public static SdkClient Connect(string host, int port, string clientName, TimeSpan connectTimeout, TimeSpan? responseTimeout = null)
    {
        if (host != "127.0.0.1") throw new ArgumentException("Only IPv4 loopback is supported.", nameof(host));
        if (connectTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(connectTimeout));
        var responseLimit = responseTimeout ?? TimeSpan.FromSeconds(10);
        if (responseLimit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(responseTimeout));
        if (clientName == null || clientName.IndexOf('\0') >= 0) throw new ArgumentException("Invalid client name.");
        var connectMilliseconds = (int)Math.Min(int.MaxValue, Math.Max(1, Math.Ceiling(connectTimeout.TotalMilliseconds)));
        var responseMilliseconds = (int)Math.Min(int.MaxValue, Math.Max(1, Math.Ceiling(responseLimit.TotalMilliseconds)));
        var socket = new TcpClient { NoDelay = true };
        try
        {
            var pending = socket.BeginConnect(host, port, null, null);
            using (pending.AsyncWaitHandle)
            {
                if (!pending.AsyncWaitHandle.WaitOne(connectMilliseconds)) throw new TimeoutException("SDK connection timed out.");
                socket.EndConnect(pending);
            }
            var client = new SdkClient(socket, responseMilliseconds);
            client.Send(0, SdkPackets.RequestProtocolVersion, BitConverter.GetBytes(MaxProtocolVersion));
            var protocol = ReadNumber(client.Response(0, SdkPackets.RequestProtocolVersion));
            client.ProtocolVersion = Math.Min(protocol, MaxProtocolVersion);
            client.Send(0, SdkPackets.SetClientName, Encoding.UTF8.GetBytes(clientName + "\0"));
            return client;
        }
        catch { socket.Close(); throw; }
    }

    public IReadOnlyList<DeviceInfo> GetDevices()
    {
        lock (gate)
        {
            EnsureOpen();
            DeviceListChanged = false;
            Send(0, SdkPackets.RequestControllerCount, Array.Empty<byte>());
            var count = ReadNumber(Response(0, SdkPackets.RequestControllerCount));
            if (count > 4096) throw new InvalidDataException("Too many controllers.");
            var devices = new List<DeviceInfo>((int)count);
            for (uint index = 0; index < count; index++)
            {
                Send(index, SdkPackets.RequestControllerData, BitConverter.GetBytes(ProtocolVersion));
                devices.Add(ControllerDataReader.Read((int)index, Response(index, SdkPackets.RequestControllerData), ProtocolVersion));
            }
            return devices;
        }
    }

    public void UpdateMode(int deviceIndex, ModeInfo mode)
    {
        if (deviceIndex < 0 || mode.Index < 0) throw new ArgumentOutOfRangeException(nameof(deviceIndex));
        lock (gate)
        {
            EnsureOpen();
            Send((uint)deviceIndex, SdkPackets.UpdateMode, SizedBody(body =>
            {
                body.Write(mode.Index); WriteText(body, mode.Name); body.Write(mode.Value); body.Write((uint)mode.Flags);
                body.Write(mode.SpeedMin); body.Write(mode.SpeedMax);
                if (ProtocolVersion >= 3) { body.Write(mode.BrightnessMin); body.Write(mode.BrightnessMax); }
                body.Write(mode.ColorsMin); body.Write(mode.ColorsMax); body.Write(mode.Speed);
                if (ProtocolVersion >= 3) body.Write(mode.Brightness);
                body.Write(mode.Direction); body.Write((uint)mode.ColorMode); WriteColors(body, mode.Colors);
            }));
        }
    }

    public void UpdateLeds(int deviceIndex, IReadOnlyList<Rgb> colors)
    {
        if (deviceIndex < 0) throw new ArgumentOutOfRangeException(nameof(deviceIndex));
        lock (gate)
        {
            EnsureOpen();
            Send((uint)deviceIndex, SdkPackets.UpdateLeds, SizedBody(body => WriteColors(body, colors)));
        }
    }

    private void Send(uint device, uint id, byte[] payload)
    {
        if (id is not (SdkPackets.RequestControllerCount or SdkPackets.RequestControllerData or SdkPackets.RequestProtocolVersion
            or SdkPackets.SetClientName or SdkPackets.UpdateLeds or SdkPackets.UpdateMode))
            throw new InvalidOperationException("Packet is not permitted.");
        writer.Write(Encoding.ASCII.GetBytes("ORGB")); writer.Write(device); writer.Write(id);
        writer.Write((uint)payload.Length); writer.Write(payload); writer.Flush();
    }

    private byte[] Response(uint expectedDevice, uint expectedId)
    {
        var elapsed = Stopwatch.StartNew();
        for (var attempt = 0; attempt < 1024; attempt++)
        {
            var remaining = timeoutMs - elapsed.ElapsedMilliseconds;
            if (remaining <= 0) throw new TimeoutException("SDK response timed out.");
            stream.ReadTimeout = (int)remaining;
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "ORGB") throw new InvalidDataException("Invalid SDK magic.");
            var device = reader.ReadUInt32(); var id = reader.ReadUInt32(); var count = reader.ReadUInt32();
            if (count > MaxPacketBytes) throw new InvalidDataException("SDK packet is too large.");
            var payload = reader.ReadBytes((int)count);
            if (payload.Length != count) throw new EndOfStreamException("Truncated SDK packet.");
            if (id == SdkPackets.DeviceListUpdated) DeviceListChanged = true;
            if (id == expectedId && device == expectedDevice) return payload;
        }
        throw new InvalidDataException("No matching SDK response.");
    }

    private static uint ReadNumber(byte[] payload)
    {
        if (payload.Length != 4) throw new InvalidDataException("Expected one unsigned integer.");
        return BitConverter.ToUInt32(payload, 0);
    }
    private static byte[] SizedBody(Action<BinaryWriter> write)
    {
        using var buffer = new MemoryStream();
        using var body = new BinaryWriter(buffer);
        body.Write(0u); write(body); body.Flush();
        var size = checked((uint)buffer.Length);
        buffer.Position = 0; body.Write(size); body.Flush();
        return buffer.ToArray();
    }
    private static void WriteText(BinaryWriter body, string value)
    {
        if (value.IndexOf('\0') >= 0) throw new ArgumentException("Embedded string terminator.");
        var encoded = Encoding.UTF8.GetBytes(value);
        body.Write(checked((ushort)(encoded.Length + 1))); body.Write(encoded); body.Write((byte)0);
    }
    private static void WriteColors(BinaryWriter body, IReadOnlyList<Rgb> colors)
    {
        body.Write(checked((ushort)colors.Count));
        foreach (var color in colors) { body.Write(color.R); body.Write(color.G); body.Write(color.B); body.Write((byte)0); }
    }
    private void EnsureOpen()
    {
        if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(SdkClient));
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0) socket.Close();
    }
}
