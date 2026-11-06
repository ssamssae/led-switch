using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using LEDSwitch.Apply;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class ApplyQueueTests
{
    [Fact]
    public void ApplyQueue_latest_wins()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var finished = new ManualResetEventSlim();
        using var queue = new ApplyQueue();
        var ran = new ConcurrentQueue<int>(); var completions = 0;
        queue.Completed += _ => { Interlocked.Increment(ref completions); finished.Set(); };
        queue.Enqueue(_ => { ran.Enqueue(0); entered.Set(); release.Wait(); return RetryRunnerTests.Report(DeviceOutcome.Done); });
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            for (var i = 1; i <= 5; i++)
            {
                var value = i;
                queue.Enqueue(_ => { ran.Enqueue(value); return RetryRunnerTests.Report(DeviceOutcome.Done); });
            }
            release.Set();
            Assert.True(finished.Wait(TimeSpan.FromSeconds(5)));
            Assert.Equal(new[] { 0, 5 }, ran.ToArray());
            Assert.Equal(1, completions);
        }
        finally { release.Set(); }
    }

    [Fact]
    public void Dispose_cancels_active_work()
    {
        using var entered = new ManualResetEventSlim();
        var queue = new ApplyQueue(); var completed = 0;
        queue.Completed += _ => Interlocked.Increment(ref completed);
        queue.Enqueue(ct => { entered.Set(); ct.WaitHandle.WaitOne(); ct.ThrowIfCancellationRequested(); return RetryRunnerTests.Report(DeviceOutcome.Done); });
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        }
        finally { queue.Dispose(); }
        Assert.Equal(0, completed);
        Assert.Throws<ObjectDisposedException>(() => queue.Enqueue(_ => RetryRunnerTests.Report(DeviceOutcome.Done)));
        queue.Dispose();
    }

    [Fact]
    public void Dispose_drops_pending_work_while_active_work_is_cancelling()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var closed = new ManualResetEventSlim();
        using var queue = new ApplyQueue(); var pendingRan = 0; var completed = 0;
        queue.Completed += _ => Interlocked.Increment(ref completed);
        queue.Enqueue(ct =>
        {
            entered.Set(); Assert.True(release.Wait(5000));
            Assert.True(ct.IsCancellationRequested);
            // Dispose on the worker is supported and avoids a race with dequeuing
            // pending work between cancellation and a different thread's Dispose.
            queue.Dispose(); closed.Set();
            return RetryRunnerTests.Report(DeviceOutcome.Done);
        });
        try
        {
            Assert.True(entered.Wait(5000));
            queue.Enqueue(_ => { Interlocked.Increment(ref pendingRan); return RetryRunnerTests.Report(DeviceOutcome.Done); });
            release.Set(); Assert.True(closed.Wait(5000));
            queue.Dispose();
            Assert.Equal(0, pendingRan); Assert.Equal(0, completed);
        }
        finally { release.Set(); }
    }

    [Fact]
    public void Failed_work_is_reported_and_next_request_still_runs()
    {
        using var failed = new ManualResetEventSlim();
        using var finished = new ManualResetEventSlim();
        using var queue = new ApplyQueue(); Exception? observed = null;
        queue.Failed += error => { observed = error; failed.Set(); };
        queue.Completed += _ => finished.Set();
        queue.Enqueue(_ => throw new IOException("disconnected"));
        Assert.True(failed.Wait(TimeSpan.FromSeconds(5)));
        Assert.IsType<IOException>(observed);
        queue.Enqueue(_ => RetryRunnerTests.Report(DeviceOutcome.Done));
        Assert.True(finished.Wait(TimeSpan.FromSeconds(5)));
    }
}
