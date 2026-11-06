using System;
using System.Threading;

namespace LEDSwitch.Core;

public interface IClock { DateTime Now { get; } void Sleep(TimeSpan time); }
public sealed class SystemClock : IClock
{
    public DateTime Now => DateTime.Now;
    public void Sleep(TimeSpan time) => Thread.Sleep(time);
}
