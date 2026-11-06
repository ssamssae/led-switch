using System;
using System.Threading;
using System.Runtime.InteropServices;

namespace LEDSwitch.Platform;

public enum InstanceSignal { Reapply, Activate, Quit }

public sealed class SingleInstance : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
    private const string Prefix = @"Local\LEDSwitch";
    private readonly Mutex mutex;
    private readonly EventWaitHandle[] events;
    private readonly RegisteredWaitHandle[] waits;
    private volatile bool disposed;
    public event Action<InstanceSignal>? Received;
    private SingleInstance(Mutex mutex, string prefix)
    {
        this.mutex = mutex;
        events = new EventWaitHandle[3]; waits = new RegisteredWaitHandle[3];
        for (var i = 0; i < events.Length; i++)
        {
            var signal = (InstanceSignal)i;
            events[i] = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + "." + signal);
            waits[i] = ThreadPool.RegisterWaitForSingleObject(events[i], (_, _) =>
            { if (!disposed) Received?.Invoke(signal); }, null, Timeout.Infinite, false);
        }
    }
    public static SingleInstance? TryAcquire() => TryAcquire(Prefix);
    internal static SingleInstance? TryAcquire(string prefix)
    {
        // The lifetime of this named object is the claim. No thread-affine ownership
        // is needed, so shutdown can dispose it after the UI has stopped its worker.
        var mutex = new Mutex(false, prefix + ".Instance", out var created);
        if (created) return new SingleInstance(mutex, prefix);
        mutex.Dispose();
        return null;
    }
    public static bool Signal(InstanceSignal signal) => Signal(signal, Prefix);
    internal static bool Signal(InstanceSignal signal, string prefix)
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(prefix + "." + signal);
            if (signal == InstanceSignal.Activate) AllowSetForegroundWindow(0xFFFFFFFF); // ASFW_ANY
            return handle.Set();
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var wait in waits) wait.Unregister(null);
        foreach (var handle in events) handle.Dispose();
        mutex.Dispose();
    }
}
