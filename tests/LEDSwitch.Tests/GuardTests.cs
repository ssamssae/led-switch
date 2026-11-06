using System.IO;
using System.Linq;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class GuardTests
{
    [Fact]
    public void Source_has_no_save_or_internet_calls()
    {
        var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "LEDSwitch.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var sources = Directory.GetFiles(Path.Combine(directory!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
        foreach (var file in sources)
            foreach (var forbidden in new[] { "1102", "SaveMode", "SAVEMODE", "HttpClient", "WebClient", "WebRequest" })
                Assert.DoesNotContain(forbidden, File.ReadAllText(file));
    }
}
