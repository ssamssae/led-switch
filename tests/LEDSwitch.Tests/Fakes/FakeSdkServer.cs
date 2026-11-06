using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LEDSwitch.Core;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeSdkServer : IDisposable
{
    public sealed class Packet
    {
        public uint Id { get; }
        public byte[] Data { get; }
        public Packet(uint id, byte[] data) { Id = id; Data = data; }
    }
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly Thread worker;
    private TcpClient? client;
    private readonly uint version;
    private readonly DeviceInfo[] devices;
    public int Port { get; }
    public bool NotifyBeforeCount { get; set; }
    public int NotifyOnCountRequest { get; set; }
    public TimeSpan CountResponseDelay { get; set; }
    public Func<byte[], byte[]>? ControllerDataTransform { get; set; }
    public ConcurrentQueue<Packet> Packets { get; } = new();

    public FakeSdkServer(uint version, params DeviceInfo[] devices)
    {
        this.version = version; this.devices = devices; listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        worker = new Thread(Serve) { IsBackground = true, Name = "LEDSwitch fake SDK" }; worker.Start();
    }
    private void Serve()
    {
        try
        {
            client = listener.AcceptTcpClient(); client.NoDelay = true;
            using var stream = client.GetStream();
            using var reader = new BinaryReader(stream);
            using var writer = new BinaryWriter(stream);
            var countRequests = 0;
            while (true)
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "ORGB") return;
                var device = reader.ReadUInt32(); var id = reader.ReadUInt32(); var size = reader.ReadUInt32();
                var data = reader.ReadBytes((int)size); Packets.Enqueue(new Packet(id, data));
                if (id == 40) Reply(writer, device, id, BitConverter.GetBytes(version));
                if (id == 0)
                {
                    countRequests++;
                    if (CountResponseDelay > TimeSpan.Zero) Thread.Sleep(CountResponseDelay);
                    if (NotifyBeforeCount || countRequests == NotifyOnCountRequest) Reply(writer, 0, 100, Array.Empty<byte>());
                    Reply(writer, device, id, BitConverter.GetBytes((uint)devices.Length));
                }
                if (id == 1)
                {
                    var description = ControllerDataWriter.Write(devices[device], BitConverter.ToUInt32(data, 0));
                    Reply(writer, device, id, ControllerDataTransform?.Invoke(description) ?? description);
                }
            }
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException) { }
    }
    private static void Reply(BinaryWriter writer, uint device, uint id, byte[] data)
    {
        writer.Write(Encoding.ASCII.GetBytes("ORGB")); writer.Write(device); writer.Write(id);
        writer.Write((uint)data.Length); writer.Write(data); writer.Flush();
    }
    public void Dispose() { client?.Close(); listener.Stop(); worker.Join(3000); }
}
