using Xunit;

namespace LEDSwitch.Tests;

public sealed class ProgramArgsTests
{
    [Theory]
    [InlineData("", ProgramMode.Ui, null, null, false)]
    [InlineData("--startup", ProgramMode.Startup, null, null, false)]
    [InlineData("--off", ProgramMode.CliOff, null, null, false)]
    [InlineData("--on", ProgramMode.CliOn, null, null, false)]
    [InlineData("--render-screens|C:\\screen shots", ProgramMode.RenderScreens, null, "C:\\screen shots", false)]
    [InlineData("--service|--state|C:\\a b\\state.json", ProgramMode.Service, "C:\\a b\\state.json", null, false)]
    [InlineData("--admin-step|--state|state.json", ProgramMode.AdminStep, "state.json", null, false)]
    [InlineData("--admin-step|--state|state.json|--dry-run", ProgramMode.AdminStep, "state.json", null, true)]
    [InlineData("--uninstall-admin", ProgramMode.UninstallAdmin, null, null, false)]
    public void ProgramArgs_parses_all_modes(string command, ProgramMode mode, string? state, string? output, bool dryRun)
    {
        var result = ProgramArgs.Parse(command.Length == 0 ? System.Array.Empty<string>() : command.Split('|'));
        Assert.Equal(new ProgramArgs(mode, state, output, dryRun), result);
    }

    [Theory]
    [InlineData("--off|--on")]
    [InlineData("--off|--off")]
    [InlineData("--unknown")]
    [InlineData("--render-screens")]
    [InlineData("--render-screens|--off")]
    [InlineData("--service")]
    [InlineData("--admin-step|--state")]
    [InlineData("--admin-step|--state|--dry-run")]
    [InlineData("--off|--state|x")]
    [InlineData("--on|--dry-run")]
    [InlineData("--service|--state|x|--dry-run")]
    [InlineData("--admin-step|--state|x|--state|y")]
    [InlineData("--admin-step|--state|x|--dry-run|--dry-run")]
    [InlineData("--state|x")]
    public void Invalid_arguments_are_rejected(string command)
        => Assert.Equal(ProgramMode.Invalid, ProgramArgs.Parse(command.Split('|')).Mode);

    // Service, admin-step, and uninstall-admin do real Windows work.
    // Fake tests cover them. This suite must not call Program.Main for those modes.
    [Fact]
    public void Unknown_mode_exits_3_without_work()
        => Assert.Equal(3, Program.Main(new[] { "--unknown" }));
}
