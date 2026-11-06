using System;
using LEDSwitch.Core;

namespace LEDSwitch.Apply;

public static class RetryRunner
{
    public static ApplyReport Run(Func<ApplyReport> attempt, IClock clock, int attempts = 4, TimeSpan? delay = null)
    {
        if (attempt == null) throw new ArgumentNullException(nameof(attempt));
        if (attempts < 1) throw new ArgumentOutOfRangeException(nameof(attempts));
        var interval = delay ?? TimeSpan.FromSeconds(15);
        if (interval < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delay));
        for (var number = 1; ; number++)
        {
            var result = attempt();
            if (!result.HasRetryable || number >= attempts) return result;
            clock.Sleep(interval);
        }
    }
}
