using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace LEDSwitch.Platform;

public enum ElevationResult { Succeeded, Declined, Failed }
public readonly struct ElevationOutcome
{
    public ElevationResult Result { get; }
    public int ExitCode { get; }
    public ElevationOutcome(ElevationResult result, int exitCode) { Result = result; ExitCode = exitCode; }
}
public interface IElevation { ElevationOutcome Run(string exePath, string arguments); }

public sealed class RunasElevation : IElevation
{
    public ElevationOutcome Run(string exePath, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exePath, arguments) { UseShellExecute = true, Verb = "runas" });
            if (process == null) return new ElevationOutcome(ElevationResult.Failed, 1);
            process.WaitForExit();
            return process.ExitCode == 0
                ? new ElevationOutcome(ElevationResult.Succeeded, 0)
                : new ElevationOutcome(ElevationResult.Failed, process.ExitCode);
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { return new ElevationOutcome(ElevationResult.Declined, 1223); }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException) { return new ElevationOutcome(ElevationResult.Failed, 1); }
    }
}
