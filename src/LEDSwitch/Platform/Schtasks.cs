using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace LEDSwitch.Platform;

public interface ITaskScheduler
{
    bool Exists(string name);
    void Register(string name, string xml);
    void Delete(string name);
    void Run(string name);
}

public sealed class Schtasks : ITaskScheduler
{
    private readonly string userTaskName;
    private readonly Func<string, (int Code, string Error)>? executeOverride;
    private readonly Func<string, string>? xmlPathOverride;
    public Schtasks(string userTaskName = "LED Switch") => this.userTaskName = userTaskName;
    internal Schtasks(string userTaskName, Func<string, (int Code, string Error)> execute, Func<string, string> xmlPath)
    { this.userTaskName = userTaskName; executeOverride = execute; xmlPathOverride = xmlPath; }
    private string Name(string name) => name == "LED Switch" ? userTaskName : name;
    internal static string ServiceXmlPath => Path.Combine(AppPaths.ServiceDataDir, "service-task.xml");
    public bool Exists(string name) => Invoke("/Query /TN " + Quote(Name(name)) + " /XML").Code == 0;
    public void Register(string name, string xml)
    {
        var actual = Name(name);
        var file = xmlPathOverride?.Invoke(actual) ?? (actual == AdminStep.ServiceTaskName ? ServiceXmlPath : Path.GetTempFileName());
        try
        {
            var directory = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(file, xml, Encoding.Unicode);
            var result = Invoke("/Create /TN " + Quote(actual) + " /XML " + Quote(file) + " /F");
            if (result.Code != 0) throw new IOException("schtasks /Create failed (exit " + result.Code + "): " + result.Error.Trim());
        }
        finally { try { if (File.Exists(file)) File.Delete(file); } catch (Exception) { } }
    }
    public void Delete(string name) => RequireSuccess("/Delete", "/Delete /TN " + Quote(Name(name)) + " /F");
    public void Run(string name) => RequireSuccess("/Run", "/Run /TN " + Quote(Name(name)));
    private void RequireSuccess(string operation, string arguments)
    {
        var result = Invoke(arguments);
        if (result.Code != 0) throw new IOException("schtasks " + operation + " failed (exit " + result.Code + "): " + result.Error.Trim());
    }
    private (int Code, string Error) Invoke(string arguments) => executeOverride?.Invoke(arguments) ?? Execute(arguments);
    private static (int Code, string Error) Execute(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"), Arguments = arguments,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Default, StandardErrorEncoding = Encoding.Default
        }) ?? throw new IOException("Cannot start schtasks.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(); process.WaitForExit();
            throw new TimeoutException("schtasks timed out.");
        }
        output.GetAwaiter().GetResult();
        return (process.ExitCode, error.GetAwaiter().GetResult());
    }
    internal static string Quote(string value)
    {
        var result = new StringBuilder("\""); var slashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\') { slashes++; continue; }
            if (ch == '"') { result.Append('\\', slashes * 2 + 1).Append(ch); slashes = 0; continue; }
            result.Append('\\', slashes).Append(ch); slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }
}
