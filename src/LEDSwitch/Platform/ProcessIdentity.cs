using System.Security.Principal;

namespace LEDSwitch.Platform;

internal static class ProcessIdentity
{
    internal static bool IsSystem()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User != null && identity.User.IsWellKnown(WellKnownSidType.LocalSystemSid);
    }

    internal static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
