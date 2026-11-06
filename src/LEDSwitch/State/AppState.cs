using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using LEDSwitch.Core;

namespace LEDSwitch.State;

public enum Power { On, Off }
public enum AdminStepState { None, Declined, Done }

[DataContract]
public sealed class DeviceState
{
    [DataMember] public string Key = "", Name = "";
    [DataMember] public DeviceKind Kind;
    [DataMember] public bool Included;
    [DataMember] public OriginalLook? Original;
}

[DataContract]
public sealed class AppState
{
    [DataMember] public int Version = 1;
    [DataMember] public Power Power = Power.On;
    [DataMember] public Look? LastLook;
    [DataMember] public List<DeviceState> Devices = new();
    [DataMember] public bool FirstRunDone;
    [DataMember] public AdminStepState AdminStep;
    [DataMember] public bool LegacyTaskRemoved;

    public AppState DeepCopy() => new()
    {
        Version = Version, Power = Power, LastLook = LastLook, FirstRunDone = FirstRunDone,
        AdminStep = AdminStep, LegacyTaskRemoved = LegacyTaskRemoved,
        Devices = Devices.Select(device => new DeviceState
        {
            Key = device.Key, Name = device.Name, Kind = device.Kind, Included = device.Included,
            Original = device.Original == null ? null : new OriginalLook
            {
                ModeName = device.Original.ModeName, Trusted = device.Original.Trusted,
                ModeColorsHex = new List<string>(device.Original.ModeColorsHex),
                LedColorsHex = new List<string>(device.Original.LedColorsHex),
                Speed = device.Original.Speed, Brightness = device.Original.Brightness, Direction = device.Original.Direction
            }
        }).ToList()
    };
}
