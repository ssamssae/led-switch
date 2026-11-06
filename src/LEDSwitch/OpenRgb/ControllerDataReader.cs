using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LEDSwitch.Core;

namespace LEDSwitch.OpenRgb;

public static class ControllerDataReader
{
    public static DeviceInfo Read(int index, byte[] data, uint protocolVersion)
    {
        if (protocolVersion > SdkClient.MaxProtocolVersion) throw new InvalidDataException("Unsupported protocol.");
        try
        {
            using var stream = new MemoryStream(data, false);
            using var reader = new BinaryReader(stream);
            if (reader.ReadUInt32() != data.Length) throw new InvalidDataException("Controller length mismatch.");
            var kind = DeviceKinds.FromOpenRgb(reader.ReadInt32());
            var name = ReadText(reader);
            var vendor = protocolVersion >= 1 ? ReadText(reader) : "";
            var description = ReadText(reader);
            ReadText(reader); // Device firmware version is not part of the app model.
            var serial = ReadText(reader);
            var location = ReadText(reader);
            var modeCount = reader.ReadUInt16();
            var active = reader.ReadInt32();
            var modes = new List<ModeInfo>(modeCount);
            for (var i = 0; i < modeCount; i++) modes.Add(ReadMode(reader, i, protocolVersion));
            var zoneCount = reader.ReadUInt16();
            for (var i = 0; i < zoneCount; i++)
            {
                ReadText(reader);
                for (var field = 0; field < 4; field++) reader.ReadUInt32();
                ReadExact(reader, reader.ReadUInt16()); // Matrix block, including dimensions.
                if (protocolVersion >= 4)
                {
                    var segments = reader.ReadUInt16();
                    for (var segment = 0; segment < segments; segment++)
                    {
                        ReadText(reader);
                        for (var field = 0; field < 3; field++) reader.ReadUInt32();
                    }
                }
            }
            var ledCount = reader.ReadUInt16();
            for (var i = 0; i < ledCount; i++) { ReadText(reader); reader.ReadUInt32(); }
            var colors = ReadColors(reader);
            if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected controller data.");
            return new DeviceInfo(index, name, vendor, description, serial, location, kind, active, modes, colors);
        }
        catch (EndOfStreamException error) { throw new InvalidDataException("Truncated controller data.", error); }
    }

    private static ModeInfo ReadMode(BinaryReader reader, int index, uint version)
    {
        var name = ReadText(reader);
        var value = reader.ReadInt32();
        var flags = (ModeFlags)reader.ReadUInt32();
        var speedMin = reader.ReadUInt32(); var speedMax = reader.ReadUInt32();
        var brightnessMin = version >= 3 ? reader.ReadUInt32() : 0;
        var brightnessMax = version >= 3 ? reader.ReadUInt32() : 0;
        var colorsMin = reader.ReadUInt32(); var colorsMax = reader.ReadUInt32();
        var speed = reader.ReadUInt32();
        var brightness = version >= 3 ? reader.ReadUInt32() : 0;
        var direction = reader.ReadUInt32();
        var colorMode = (ColorMode)reader.ReadUInt32();
        return new ModeInfo(index, name, value, flags, speedMin, speedMax, brightnessMin, brightnessMax,
            colorsMin, colorsMax, speed, brightness, direction, colorMode, ReadColors(reader));
    }

    private static IReadOnlyList<Rgb> ReadColors(BinaryReader reader)
    {
        var count = reader.ReadUInt16();
        var colors = new Rgb[count];
        for (var i = 0; i < count; i++)
        {
            colors[i] = new Rgb(reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            reader.ReadByte();
        }
        return colors;
    }

    private static string ReadText(BinaryReader reader)
    {
        var count = reader.ReadUInt16();
        if (count == 0) throw new InvalidDataException("Missing string terminator.");
        var bytes = ReadExact(reader, count);
        if (bytes[count - 1] != 0) throw new InvalidDataException("Invalid string terminator.");
        return new UTF8Encoding(false, true).GetString(bytes, 0, count - 1);
    }
    private static byte[] ReadExact(BinaryReader reader, int count)
    {
        var bytes = reader.ReadBytes(count);
        if (bytes.Length != count) throw new EndOfStreamException();
        return bytes;
    }
}
