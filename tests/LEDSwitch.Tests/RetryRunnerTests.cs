using System;
using LEDSwitch.Apply;
using LEDSwitch.State;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class RetryRunnerTests
{
    internal static ApplyReport Report(DeviceOutcome outcome) => new(Power.Off,
        new[] { new DeviceResult("device", "device", outcome, "test", null) });

    [Fact]
    public void Retries_until_device_appears()
    {
        var clock = new FakeClock(); var calls = 0;
        var result = RetryRunner.Run(() => Report(++calls == 3 ? DeviceOutcome.Done : DeviceOutcome.Missing), clock);
        Assert.True(result.AllDone);
        Assert.Equal(3, calls);
        Assert.Equal(new[] { TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15) }, clock.Sleeps);
    }

    [Fact]
    public void Retries_stop_after_4_attempts()
    {
        var clock = new FakeClock(); var calls = 0;
        var result = RetryRunner.Run(() => { calls++; return Report(DeviceOutcome.Failed); }, clock);
        Assert.False(result.AllDone);
        Assert.Equal(4, calls);
        Assert.Equal(3, clock.Sleeps.Count);
    }

    [Theory]
    [InlineData(DeviceOutcome.Done)]
    [InlineData(DeviceOutcome.NotPossible)]
    public void Non_retryable_results_do_not_wait(DeviceOutcome outcome)
    {
        var clock = new FakeClock(); var calls = 0;
        RetryRunner.Run(() => { calls++; return Report(outcome); }, clock);
        Assert.Equal(1, calls);
        Assert.Empty(clock.Sleeps);
    }

    [Fact]
    public void Invalid_retry_bounds_are_rejected_before_attempt()
    {
        var calls = 0;
        ApplyReport Attempt() { calls++; return Report(DeviceOutcome.Done); }
        Assert.Throws<ArgumentOutOfRangeException>(() => RetryRunner.Run(Attempt, new FakeClock(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RetryRunner.Run(Attempt, new FakeClock(), 1, TimeSpan.FromSeconds(-1)));
        Assert.Equal(0, calls);
    }
}
