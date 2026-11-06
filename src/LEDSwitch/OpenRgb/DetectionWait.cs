using System;
using System.Collections.Generic;
using LEDSwitch.Core;

namespace LEDSwitch.OpenRgb;

public static class DetectionWait
{
    public static IReadOnlyList<DeviceInfo> WaitForStable(IRgbClient client, IClock clock, TimeSpan stableFor, TimeSpan timeout)
    {
        if (stableFor < TimeSpan.Zero || timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        var started = clock.Now; var unchangedSince = started; var previousCount = -1;
        while (true)
        {
            var devices = client.GetDevices();
            var now = clock.Now;
            if (devices.Count != previousCount || client.DeviceListChanged) unchangedSince = now;
            previousCount = devices.Count;
            if ((devices.Count > 0 && now - unchangedSince >= stableFor) || now - started >= timeout) return devices;
            clock.Sleep(TimeSpan.FromMilliseconds(Math.Min(1000, (timeout - (now - started)).TotalMilliseconds)));
        }
    }
}
