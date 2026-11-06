using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class ScreenRendererTests
{
    [Fact]
    public void Render_screens_writes_eight_pngs()
    {
        var folder = Path.Combine(Path.GetTempPath(), "LEDSwitch-screens-" + Guid.NewGuid().ToString("N"));
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                ScreenRenderer.RenderAll(Path.Combine(folder, "ko"), new CultureInfo("ko-KR"));
                ScreenRenderer.RenderAll(Path.Combine(folder, "en"), new CultureInfo("en-US"));
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        try
        {
            thread.Start(); Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Rendering timed out.");
            Assert.Null(failure);
            var files = Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories);
            Assert.Equal(8, files.Length);
            foreach (var file in files)
            {
                var bytes = File.ReadAllBytes(file);
                Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes.Take(8));
                Assert.Equal(880, Number(bytes, 16));
                Assert.Equal(Path.GetFileName(file) == "Scan.png" ? 1120 : 1720, Number(bytes, 20));
                Assert.True(bytes.Length > 10000, "The screen should contain rendered content.");
            }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    private static int Number(byte[] bytes, int offset)
        => bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3];
}
