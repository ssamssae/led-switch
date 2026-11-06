using System;
using System.IO;
using System.Threading;
using LEDSwitch.Platform;
using LEDSwitch.UI;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class AdminCopyTests
{
    [Fact]
    public void Admin_copy_keeps_user_files_out_of_program_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "led-copy-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "src");
        var destination = Path.Combine(root, "dest");
        Directory.CreateDirectory(Path.Combine(source, "OpenRGB"));
        Directory.CreateDirectory(Path.Combine(source, "openrgb-config"));
        File.WriteAllText(Path.Combine(source, "LEDSwitch.exe"), "exe");
        File.WriteAllText(Path.Combine(source, "LEDSwitch.exe.config"), "cfg");
        File.WriteAllText(Path.Combine(source, "helper.dll"), "dll");
        File.WriteAllText(Path.Combine(source, "LICENSE.txt"), "mit");
        File.WriteAllText(Path.Combine(source, "state.json"), "secret");
        File.WriteAllText(Path.Combine(source, "led-switch.log"), "log");
        File.WriteAllText(Path.Combine(source, "OpenRGB", "OpenRGB.exe"), "rgb");
        File.WriteAllText(Path.Combine(source, "openrgb-config", "OpenRGB.json"), "user");
        try
        {
            new FileSystem().CopyProduct(source, destination);
            Assert.Equal("exe", File.ReadAllText(Path.Combine(destination, "LEDSwitch.exe")));
            Assert.Equal("cfg", File.ReadAllText(Path.Combine(destination, "LEDSwitch.exe.config")));
            Assert.Equal("dll", File.ReadAllText(Path.Combine(destination, "helper.dll")));
            Assert.Equal("mit", File.ReadAllText(Path.Combine(destination, "LICENSE.txt")));
            Assert.Equal("rgb", File.ReadAllText(Path.Combine(destination, "OpenRGB", "OpenRGB.exe")));
            Assert.False(File.Exists(Path.Combine(destination, "state.json")));
            Assert.False(File.Exists(Path.Combine(destination, "led-switch.log")));
            Assert.False(Directory.Exists(Path.Combine(destination, "openrgb-config")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Admin_confirm_uses_continue_and_cancel_is_default()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var text = Strings.For(new System.Globalization.CultureInfo("ko-KR"));
                var window = UserDialogs.Create(text, text["admin.confirm"] + "\n\n" + text["admin.risk"], "admin.proceed");
                var panel = (System.Windows.Controls.StackPanel)window.Content;
                var buttons = (System.Windows.Controls.StackPanel)panel.Children[1];
                var accept = (System.Windows.Controls.Button)buttons.Children[0];
                var cancel = (System.Windows.Controls.Button)buttons.Children[1];
                Assert.Equal("계속", accept.Content);
                Assert.False(accept.IsDefault);
                Assert.True(cancel.IsDefault);
                Assert.True(cancel.IsCancel);
                Assert.Equal("취소", cancel.Content);
                Assert.Contains(text["admin.confirm"], ((System.Windows.Controls.TextBlock)panel.Children[0]).Text);
                Assert.Contains(text["admin.risk"], ((System.Windows.Controls.TextBlock)panel.Children[0]).Text);
            }
            catch (Exception thrown) { error = thrown; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(5000));
        Assert.Null(error?.ToString());
    }
}
