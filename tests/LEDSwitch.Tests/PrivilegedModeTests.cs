using System.Collections.Generic;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class PrivilegedModeTests
{
    private sealed class Log : ILog
    {
        public readonly List<string> Lines = new();
        public void Info(string message) => Lines.Add(message);
    }

    [Fact]
    public void Privileged_modes_exit_3_for_a_normal_user()
    {
        var log = new Log();
        Assert.Equal(AdminExit.NotAllowed, Program.RunService(new ProgramArgs(ProgramMode.Service, "unused.json", null, false), () => false, log));
        Assert.Equal(AdminExit.NotAllowed, Program.RunAdminStep(new ProgramArgs(ProgramMode.AdminStep, "unused.json", null, false), () => false, log));
        Assert.Equal(AdminExit.NotAllowed, Program.RunUninstallAdmin(() => false, log));
        Assert.Contains(log.Lines, line => line.Contains("service-refused · not-system"));
        Assert.Contains(log.Lines, line => line.Contains("admin-step-refused · not-administrator"));
        Assert.Contains(log.Lines, line => line.Contains("uninstall-admin-refused · not-administrator"));
    }
}
