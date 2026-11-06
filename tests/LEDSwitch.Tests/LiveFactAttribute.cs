using System;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEDSWITCH_LIVE") != "1") Skip = "Requires LEDSWITCH_LIVE=1.";
    }
}
