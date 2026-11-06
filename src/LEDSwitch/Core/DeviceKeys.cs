using System.Collections.Generic;
using System.Globalization;

namespace LEDSwitch.Core;

public static class DeviceKeys
{
    public static IReadOnlyList<string> Assign(IReadOnlyList<DeviceInfo> devices)
    {
        var counts = new Dictionary<string, int>(System.StringComparer.Ordinal);
        var keys = new List<string>(devices.Count);
        foreach (var device in devices)
        {
            var key = $"{(int)device.Kind}|{device.Name}|{device.Location}|{device.Serial}";
            counts.TryGetValue(key, out var count);
            counts[key] = ++count;
            keys.Add(count == 1 ? key : key + "#" + count.ToString(CultureInfo.InvariantCulture));
        }
        return keys;
    }
}
