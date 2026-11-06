using System.Linq;
using System.Xml.Linq;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class TaskXmlTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static string Value(XDocument xml, string name) => xml.Descendants(Ns + name).Single().Value;
    [Fact]
    public void UserTask_has_exact_triggers_and_settings()
    {
        var xml = XDocument.Parse(TaskXml.UserTask(@"PC\a & b", @"C:\a & b\LEDSwitch.exe"));
        Assert.Equal("PT30S", xml.Descendants(Ns + "LogonTrigger").Single().Element(Ns + "Delay")!.Value);
        Assert.Equal("PC\\a & b", xml.Descendants(Ns + "LogonTrigger").Single().Element(Ns + "UserId")!.Value);
        Assert.Equal("PT15S", xml.Descendants(Ns + "EventTrigger").Single().Element(Ns + "Delay")!.Value);
        Assert.Contains("Microsoft-Windows-Power-Troubleshooter", Value(xml, "Subscription"));
        Assert.Contains("EventID=1", Value(xml, "Subscription"));
        Assert.Equal("LeastPrivilege", Value(xml, "RunLevel"));
        Assert.Equal("5", Value(xml, "Priority"));
        Assert.Equal("InteractiveToken", Value(xml, "LogonType"));
        Assert.Equal("Parallel", Value(xml, "MultipleInstancesPolicy"));
        Assert.Equal("PT0S", Value(xml, "ExecutionTimeLimit"));
        Assert.Equal("true", Value(xml, "Hidden"));
        Assert.Equal("false", Value(xml, "DisallowStartIfOnBatteries"));
        Assert.Equal("false", Value(xml, "StopIfGoingOnBatteries"));
        Assert.Equal("true", Value(xml, "StartWhenAvailable"));
        Assert.Equal(@"C:\a & b\LEDSwitch.exe", Value(xml, "Command"));
        Assert.Equal("--startup", Value(xml, "Arguments"));
        Assert.Equal(2, xml.Descendants(Ns + "Triggers").Single().Elements().Count());
    }
    [Fact]
    public void ServiceTask_runs_as_system_at_boot()
    {
        var xml = XDocument.Parse(TaskXml.ServiceTask(@"C:\Program Files\LED Switch\LEDSwitch.exe", @"C:\Users\a b\AppData\Local\LEDSwitch\state.json"));
        Assert.Equal("S-1-5-18", Value(xml, "UserId"));
        Assert.Equal("HighestAvailable", Value(xml, "RunLevel"));
        Assert.Equal("5", Value(xml, "Priority"));
        Assert.Equal("PT30S", xml.Descendants(Ns + "BootTrigger").Single().Element(Ns + "Delay")!.Value);
        Assert.Equal("PT15S", xml.Descendants(Ns + "EventTrigger").Single().Element(Ns + "Delay")!.Value);
        Assert.Contains("EventID=1", Value(xml, "Subscription"));
        Assert.Equal("--service --state \"C:\\Users\\a b\\AppData\\Local\\LEDSwitch\\state.json\"", Value(xml, "Arguments"));
        Assert.Equal("Parallel", Value(xml, "MultipleInstancesPolicy"));
        Assert.Equal("PT0S", Value(xml, "ExecutionTimeLimit"));
        Assert.Equal("true", Value(xml, "Hidden"));
    }
}
