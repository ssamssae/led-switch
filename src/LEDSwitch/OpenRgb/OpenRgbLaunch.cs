using System;
using System.Linq;

namespace LEDSwitch.OpenRgb;

public sealed record OpenRgbLaunch(string ExePath, string ConfigDir, int Port = 26742, string Host = "127.0.0.1")
{
    public string Arguments
    {
        get
        {
            if (Host != "127.0.0.1") throw new ArgumentException("Only IPv4 loopback is supported.");
            if (Port < 1024 || Port > 65535) throw new ArgumentOutOfRangeException(nameof(Port));
            if (string.IsNullOrWhiteSpace(ConfigDir) || ConfigDir.Any(c => c == '"' || char.IsControl(c)))
                throw new ArgumentException("Invalid configuration directory.");
            var trailing = ConfigDir.Reverse().TakeWhile(c => c == '\\').Count();
            return $"--server --server-host {Host} --server-port {Port} --noautoconnect --config \"{ConfigDir}{new string('\\', trailing)}\"";
        }
    }
}
