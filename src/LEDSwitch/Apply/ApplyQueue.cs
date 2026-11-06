using System;
using System.Threading;

namespace LEDSwitch.Apply;

public sealed class ApplyQueue : IDisposable
{
    private readonly object gate = new();
    private CancellationTokenSource? running;
    private readonly Thread worker;
    private Func<CancellationToken, ApplyReport>? pending;
    private bool disposed;
    public event Action<ApplyReport>? Completed;
    public event Action<Exception>? Failed;

    public ApplyQueue()
    {
        worker = new Thread(Run) { IsBackground = true, Name = "LED Switch apply" };
        worker.Start();
    }

    public void Enqueue(Func<CancellationToken, ApplyReport> work)
    {
        if (work == null) throw new ArgumentNullException(nameof(work));
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException(nameof(ApplyQueue));
            pending = work;
            running?.Cancel();
            Monitor.Pulse(gate);
        }
    }

    private void Run()
    {
        while (true)
        {
            Func<CancellationToken, ApplyReport> work;
            CancellationTokenSource current;
            lock (gate)
            {
                while (!disposed && pending == null) Monitor.Wait(gate);
                if (disposed) return;
                work = pending!; pending = null;
                running = current = new CancellationTokenSource();
            }
            try
            {
                var report = work(current.Token);
                if (!current.IsCancellationRequested) Completed?.Invoke(report);
            }
            catch (OperationCanceledException) when (current.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!current.IsCancellationRequested)
                {
                    // An event handler must not terminate the background worker either.
                    try { Failed?.Invoke(error); }
                    catch (Exception) { }
                }
            }
            finally
            {
                lock (gate) { running = null; current.Dispose(); Monitor.PulseAll(gate); }
            }
        }
    }

    public void CancelAndWait()
    {
        if (Thread.CurrentThread == worker) throw new InvalidOperationException("Cannot wait for the apply worker from itself.");
        lock (gate)
        {
            if (disposed) return;
            pending = null;
            running?.Cancel();
            while (running != null) Monitor.Wait(gate);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (!disposed)
            {
                disposed = true; pending = null;
                running?.Cancel();
                Monitor.PulseAll(gate);
            }
        }
        if (Thread.CurrentThread != worker) worker.Join();
    }
}
