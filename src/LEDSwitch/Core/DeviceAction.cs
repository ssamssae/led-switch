using System.Collections.Generic;

namespace LEDSwitch.Core;

public enum ActionKind { ApplyMode, NotPossible }

public sealed record DeviceAction(ActionKind Kind, int ModeIndex, Rgb? Color,
    uint? Brightness, string ReasonCode, string? NoteCode = null,
    IReadOnlyList<Rgb>? RestoreModeColors = null, IReadOnlyList<Rgb>? RestoreLedColors = null,
    uint? Speed = null, uint? Direction = null);
