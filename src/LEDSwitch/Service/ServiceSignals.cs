using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using LEDSwitch.Platform;

namespace LEDSwitch.Service;

public enum ServiceClaim { Acquired, AlreadyRunning, Preempted }

public interface IServiceSignals
{
    ServiceClaim TryAcquireService();
    string? AcquireFailure { get; }
    void Signal(InstanceSignal signal);
    InstanceSignal? Wait(CancellationToken cancellationToken);
}

public sealed class ServiceSignals : IServiceSignals, IDisposable
{
    private readonly string prefix;
    private readonly bool setSystemOwner;
    private Mutex? mutex;
    private EventWaitHandle? reapply;
    private EventWaitHandle? quit;
    private bool owned;
    public string? AcquireFailure { get; private set; }

    public ServiceSignals() : this(@"Global\LEDSwitch.Service") { }
    internal ServiceSignals(string namePrefix) : this(namePrefix, true) { }
    internal ServiceSignals(string namePrefix, bool setSystemOwner)
    {
        prefix = namePrefix;
        this.setSystemOwner = setSystemOwner;
    }

    public ServiceClaim TryAcquireService()
    {
        if (owned) return ServiceClaim.Acquired;
        Mutex? handle = null;
        EventWaitHandle? first = null;
        EventWaitHandle? second = null;
        try
        {
            bool created;
            try { handle = new Mutex(false, prefix + ".Instance", out created, MutexSecurity(setSystemOwner)); }
            catch (Exception error)
            {
                AcquireFailure = error.GetType().Name;
                return ServiceClaim.Preempted;
            }
            if (!created)
            {
                var trusted = OwnerIsTrusted(ReadOwner(handle));
                handle.Dispose();
                handle = null;
                return trusted ? ServiceClaim.AlreadyRunning : ServiceClaim.Preempted;
            }
            if (!TryCreateEvent(".Reapply", out first) || !TryCreateEvent(".Quit", out second))
                return ServiceClaim.Preempted;
            reapply = first;
            quit = second;
            mutex = handle;
            handle = null;
            first = null;
            second = null;
            owned = true;
            return ServiceClaim.Acquired;
        }
        finally { if (!owned) { first?.Dispose(); second?.Dispose(); handle?.Dispose(); } }
    }

    private bool TryCreateEvent(string suffix, out EventWaitHandle? handle)
    {
        handle = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + suffix, out var created, EventSecurity());
        if (created) return true;
        handle.Dispose();
        handle = null;
        return false;
    }

    internal static bool OwnerIsTrusted(SecurityIdentifier? owner) =>
        owner != null && (owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
            || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));

    internal static MutexSecurity CreateMutexSecurity() => MutexSecurity(true);

    private static SecurityIdentifier? ReadOwner(Mutex handle)
    {
        try { return handle.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier; }
        catch (Exception) { return null; }
    }

    public void Signal(InstanceSignal signal)
    {
        if (signal != InstanceSignal.Reapply && signal != InstanceSignal.Quit) return;
        var name = prefix + "." + signal;
        using var existing = EventWaitHandle.OpenExisting(name, EventWaitHandleRights.Modify);
        existing.Set();
    }

    private static MutexSecurity MutexSecurity(bool setSystemOwner)
    {
        var security = new MutexSecurity();
        if (setSystemOwner) security.SetOwner(SystemSid());
        security.AddAccessRule(new MutexAccessRule(SystemSid(), MutexRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new MutexAccessRule(AdministratorsSid(), MutexRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static EventWaitHandleSecurity EventSecurity()
    {
        var security = new EventWaitHandleSecurity();
        security.AddAccessRule(new EventWaitHandleAccessRule(SystemSid(), EventWaitHandleRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new EventWaitHandleAccessRule(AdministratorsSid(), EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return security;
    }

    private static SecurityIdentifier SystemSid() => new(WellKnownSidType.LocalSystemSid, null);
    private static SecurityIdentifier AdministratorsSid() => new(WellKnownSidType.BuiltinAdministratorsSid, null);

    public InstanceSignal? Wait(CancellationToken cancellationToken)
    {
        if (reapply == null || quit == null) return null;
        var index = WaitHandle.WaitAny(new[] { reapply, quit, cancellationToken.WaitHandle });
        if (index == 0) return InstanceSignal.Reapply;
        if (index == 1) return InstanceSignal.Quit;
        return null;
    }

    public void Dispose()
    {
        reapply?.Dispose(); quit?.Dispose(); mutex?.Dispose();
        reapply = null; quit = null; mutex = null; owned = false;
    }
}
