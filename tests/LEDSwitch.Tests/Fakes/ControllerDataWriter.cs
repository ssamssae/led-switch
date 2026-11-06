using System.IO;
using System.Text;
using LEDSwitch.Core;

namespace LEDSwitch.Tests.Fakes;

public static class ControllerDataWriter
{
    public static byte[] Write(DeviceInfo device, uint protocol)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(0u); writer.Write((int)device.Kind); Text(writer, device.Name);
        if (protocol >= 1) Text(writer, device.Vendor);
        Text(writer, device.Description); Text(writer, "fixture-version"); Text(writer, device.Serial); Text(writer, device.Location);
        writer.Write((ushort)device.Modes.Count); writer.Write(device.ActiveModeIndex);
        foreach (var mode in device.Modes)
        {
            Text(writer, mode.Name); writer.Write(mode.Value); writer.Write((uint)mode.Flags);
            writer.Write(mode.SpeedMin); writer.Write(mode.SpeedMax);
            if (protocol >= 3) { writer.Write(mode.BrightnessMin); writer.Write(mode.BrightnessMax); }
            writer.Write(mode.ColorsMin); writer.Write(mode.ColorsMax); writer.Write(mode.Speed);
            if (protocol >= 3) writer.Write(mode.Brightness);
            writer.Write(mode.Direction); writer.Write((uint)mode.ColorMode);
            writer.Write((ushort)mode.Colors.Count);
            foreach (var color in mode.Colors) Color(writer, color);
        }
        writer.Write((ushort)1); Text(writer, "Fixture zone"); writer.Write(1u);
        for (var i = 0; i < 3; i++) writer.Write((uint)device.LedColors.Count);
        writer.Write((ushort)12); writer.Write(1u); writer.Write(1u); writer.Write(0u);
        if (protocol >= 4)
        {
            writer.Write((ushort)1); Text(writer, "Fixture segment");
            writer.Write(1u); writer.Write(0u); writer.Write((uint)device.LedColors.Count);
        }
        writer.Write((ushort)device.LedColors.Count);
        for (var i = 0; i < device.LedColors.Count; i++) { Text(writer, "LED " + i); writer.Write((uint)i); }
        writer.Write((ushort)device.LedColors.Count);
        foreach (var color in device.LedColors) Color(writer, color);
        writer.Flush(); var size = (uint)stream.Length;
        stream.Position = 0; writer.Write(size); writer.Flush();
        return stream.ToArray();
    }
    private static void Text(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value + "\0"); writer.Write((ushort)bytes.Length); writer.Write(bytes);
    }
    private static void Color(BinaryWriter writer, Rgb color)
    { writer.Write(color.R); writer.Write(color.G); writer.Write(color.B); writer.Write((byte)0); }
}
