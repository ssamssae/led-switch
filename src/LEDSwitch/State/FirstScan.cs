using System;
using System.Collections.Generic;
using System.Linq;
using LEDSwitch.Core;

namespace LEDSwitch.State;

public static class FirstScan
{
    public static AppState Merge(AppState state, IReadOnlyList<DeviceInfo> devices,
        IReadOnlyList<string> keys, bool legacyOffTaskPresent)
    {
        if (devices.Count != keys.Count) throw new ArgumentException("Every device must have a key.");
        var result = state.DeepCopy();
        var existing = new HashSet<string>(result.Devices.Select(device => device.Key), StringComparer.Ordinal);
        for (var index = 0; index < devices.Count; index++)
        {
            if (!existing.Add(keys[index])) continue;
            var device = devices[index];
            result.Devices.Add(new DeviceState
            {
                Key = keys[index], Name = device.Name, Kind = device.Kind,
                Included = DefaultInclusion.IsIncludedByDefault(device.Kind),
                Original = OriginalCapture.Capture(device, legacyOffTaskPresent)
            });
        }
        result.FirstRunDone = true;
        return result;
    }
}
