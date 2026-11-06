using System.Runtime.Serialization;

namespace LEDSwitch.Core;

public enum Effect { Solid, Breathing, Rainbow, Original }

[DataContract]
public sealed record Look([property: DataMember] Effect Effect,
    [property: DataMember] int ColorIndex, [property: DataMember] int Brightness);
