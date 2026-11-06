using System;

namespace LEDSwitch;

public enum ProgramMode { Ui, Startup, CliOff, CliOn, RenderScreens, Service, AdminStep, UninstallAdmin, Invalid }

public sealed record ProgramArgs(ProgramMode Mode, string? StatePath, string? OutDir, bool DryRun)
{
    public static ProgramArgs Parse(string[] args)
    {
        if (args == null) throw new ArgumentNullException(nameof(args));
        var mode = ProgramMode.Ui;
        string? state = null, output = null;
        var dryRun = false;
        var invalid = new ProgramArgs(ProgramMode.Invalid, null, null, false);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--state":
                    if (state != null || !ReadValue(args, ref i, out state)) return invalid;
                    continue;
                case "--dry-run":
                    if (dryRun) return invalid;
                    dryRun = true;
                    continue;
            }
            var next = args[i] switch
            {
                "--startup" => ProgramMode.Startup,
                "--off" => ProgramMode.CliOff,
                "--on" => ProgramMode.CliOn,
                "--render-screens" => ProgramMode.RenderScreens,
                "--service" => ProgramMode.Service,
                "--admin-step" => ProgramMode.AdminStep,
                "--uninstall-admin" => ProgramMode.UninstallAdmin,
                _ => ProgramMode.Invalid
            };
            if (next == ProgramMode.Invalid || mode != ProgramMode.Ui) return invalid;
            mode = next;
            if (mode == ProgramMode.RenderScreens && !ReadValue(args, ref i, out output)) return invalid;
        }
        var needsState = mode is ProgramMode.Service or ProgramMode.AdminStep;
        if (needsState != (state != null) || (dryRun && mode != ProgramMode.AdminStep)) return invalid;
        return new ProgramArgs(mode, state, output, dryRun);
    }

    private static bool ReadValue(string[] args, ref int i, out string? value)
    {
        value = null;
        if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal)) return false;
        value = args[i];
        return true;
    }
}
