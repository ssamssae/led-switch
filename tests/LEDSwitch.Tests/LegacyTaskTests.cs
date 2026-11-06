using System;
using System.IO;
using System.Security.Principal;
using LEDSwitch.Platform;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class LegacyTaskTests
{
    [Fact]
    public void LegacyTask_removed_only_when_present()
    {
        var ts = new FakeTaskScheduler();
        Assert.False(LegacyTask.RemoveIfPresent(ts)); Assert.Empty(ts.Calls);
        ts.Tasks[LegacyTask.Name] = "old"; ts.Tasks["unrelated"] = "keep";
        Assert.True(LegacyTask.RemoveIfPresent(ts));
        Assert.False(LegacyTask.RemoveIfPresent(ts));
        Assert.Equal("delete:" + LegacyTask.Name, Assert.Single(ts.Calls));
        Assert.Equal("keep", ts.Tasks["unrelated"]);
    }
    [LiveFact]
    public void Schtasks_register_query_delete_without_admin()
    {
        Assert.False(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator));
        var name = "LED Switch Test T-261105-017 " + Guid.NewGuid().ToString("N");
        var ts = new Schtasks();
        Assert.False(ts.Exists(name));
        try
        {
            ts.Register(name, TaskXml.UserTask(WindowsIdentity.GetCurrent().Name, Path.Combine(Environment.SystemDirectory, "cmd.exe")));
            Assert.True(ts.Exists(name));
            // The real legacy task belongs to the user. Only this unique test name is removable here.
            Assert.True(LegacyTask.RemoveIfPresent(ts, name));
            Assert.False(ts.Exists(name));
        }
        finally { if (ts.Exists(name)) ts.Delete(name); }
    }
}
