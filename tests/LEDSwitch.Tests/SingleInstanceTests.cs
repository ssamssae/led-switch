using System;
using System.Collections.Concurrent;
using System.Threading;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void One_owner_receives_all_signals_and_releases_the_name()
    {
        var prefix = @"Local\LEDSwitch.Test." + Guid.NewGuid().ToString("N");
        using (var first = SingleInstance.TryAcquire(prefix))
        using (var received = new AutoResetEvent(false))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryAcquire(prefix));
            var signals = new ConcurrentQueue<InstanceSignal>();
            first!.Received += signal => { signals.Enqueue(signal); received.Set(); };
            foreach (InstanceSignal signal in Enum.GetValues(typeof(InstanceSignal)))
            {
                Assert.True(SingleInstance.Signal(signal, prefix));
                Assert.True(received.WaitOne(TimeSpan.FromSeconds(5)));
                Assert.True(signals.TryDequeue(out var actual));
                Assert.Equal(signal, actual);
            }
        }
        Assert.False(SingleInstance.Signal(InstanceSignal.Activate, prefix));
        using var next = SingleInstance.TryAcquire(prefix);
        Assert.NotNull(next);
    }
}
