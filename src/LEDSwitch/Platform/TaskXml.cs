using System.Xml.Linq;

namespace LEDSwitch.Platform;

public static class TaskXml
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const string WakeQuery = "<QueryList><Query Id=\"0\" Path=\"System\"><Select Path=\"System\">*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]</Select></Query></QueryList>";
    private static XElement E(string name, params object[] values) => new(Ns + name, values);
    public static string UserTask(string userId, string exePath) => Build(
        E("LogonTrigger", E("Enabled", "true"), E("UserId", userId), E("Delay", "PT30S")),
        E("Principal", new XAttribute("id", "Author"), E("UserId", userId), E("LogonType", "InteractiveToken"), E("RunLevel", "LeastPrivilege")),
        exePath, "--startup");
    public static string ServiceTask(string exePath, string userStatePath) => Build(
        E("BootTrigger", E("Enabled", "true"), E("Delay", "PT30S")),
        E("Principal", new XAttribute("id", "Author"), E("UserId", "S-1-5-18"), E("RunLevel", "HighestAvailable")),
        exePath, "--service --state " + Schtasks.Quote(userStatePath));
    private static string Build(XElement trigger, XElement principal, string exePath, string arguments)
    {
        var root = E("Task", new XAttribute("version", "1.4"),
            E("RegistrationInfo", E("Description", "LED Switch lighting settings after startup and wake.")),
            E("Triggers", trigger, E("EventTrigger", E("Enabled", "true"), E("Subscription", WakeQuery), E("Delay", "PT15S"))),
            E("Principals", principal),
            E("Settings", E("MultipleInstancesPolicy", "Parallel"), E("DisallowStartIfOnBatteries", "false"),
                E("StopIfGoingOnBatteries", "false"), E("StartWhenAvailable", "true"), E("ExecutionTimeLimit", "PT0S"),
                E("Hidden", "true"), E("Enabled", "true"), E("Priority", "5")),
            E("Actions", new XAttribute("Context", "Author"), E("Exec", E("Command", exePath), E("Arguments", arguments))));
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" + root;
    }
}
