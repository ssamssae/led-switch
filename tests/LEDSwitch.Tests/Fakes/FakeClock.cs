using System;
using System.Collections.Generic;
using LEDSwitch.Core;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeClock : IClock
{
    public DateTime Now { get; private set; } = new(2026, 11, 5, 17, 0, 0);
    public List<TimeSpan> Sleeps { get; } = new();
    public void Sleep(TimeSpan delay) { Sleeps.Add(delay); Now += delay; }
}
