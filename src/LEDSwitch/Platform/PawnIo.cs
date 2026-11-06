using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace LEDSwitch.Platform;

public interface IPawnIo
{
    bool IsInstalled();
    bool Install(string setupExe);
}

internal interface IInstallProcess : IDisposable
{
    bool WaitForExit(TimeSpan timeout);
    void Kill();
    int ExitCode { get; }
}

public sealed class PawnIoInstaller : IPawnIo
{
    public static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(5);
    public const string SilentArguments = "-install -silent";
    public const string SetupSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    private readonly Func<string, IInstallProcess?> start;
    private readonly TimeSpan timeout;
    private readonly Func<string, bool> accept;
    public PawnIoInstaller() : this(StartProcess, InstallTimeout) { }
    internal PawnIoInstaller(Func<string, IInstallProcess?> start, TimeSpan timeout)
        : this(start, timeout, HashMatches) { }
    internal PawnIoInstaller(Func<string, IInstallProcess?> start, TimeSpan timeout, Func<string, bool> accept)
    { this.start = start; this.timeout = timeout; this.accept = accept; }

    public bool IsInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return key != null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    public bool Install(string setupExe)
    {
        if (string.IsNullOrWhiteSpace(setupExe)) return false;
        try
        {
            if (!File.Exists(setupExe) || !accept(setupExe)) return false;
            using var process = start(setupExe);
            if (process == null) return false;
            if (!process.WaitForExit(timeout))
            {
                process.Kill();
                return false;
            }
            return process.ExitCode == 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    private static bool HashMatches(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        var hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        return hash.Equals(SetupSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static IInstallProcess? StartProcess(string setupExe)
    {
        var process = Process.Start(new ProcessStartInfo(setupExe, SilentArguments)
        { UseShellExecute = false, CreateNoWindow = true });
        return process == null ? null : new RunningProcess(process);
    }

    private sealed class RunningProcess : IInstallProcess
    {
        private readonly Process process;
        public RunningProcess(Process process) => this.process = process;
        public int ExitCode => process.ExitCode;
        public bool WaitForExit(TimeSpan limit) => process.WaitForExit((int)limit.TotalMilliseconds);
        public void Kill() { try { process.Kill(); } catch (Exception) { } }
        public void Dispose() => process.Dispose();
    }
}
