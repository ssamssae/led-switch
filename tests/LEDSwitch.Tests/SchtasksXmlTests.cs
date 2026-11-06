using System;
using System.IO;
using LEDSwitch.Platform;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class SchtasksXmlTests
{
    [Fact]
    public void Service_task_xml_is_written_under_program_files_and_deleted()
    {
        var directory = Path.Combine(Path.GetTempPath(), "led-task-xml-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string? path = null;
        try
        {
            Assert.Equal(Path.Combine(AppPaths.ServiceDataDir, "service-task.xml"), Schtasks.ServiceXmlPath);
            var scheduler = new Schtasks("LED Switch", _ => (0, ""), name =>
            {
                Assert.Equal("LED Switch Service", name);
                path = Path.Combine(directory, "service-task.xml");
                return path;
            });
            scheduler.Register("LED Switch Service", "<Task>service</Task>");
            Assert.False(File.Exists(path));
            Assert.False(Directory.Exists(Path.Combine(AppPaths.ProgramFilesDir, "data")));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
