using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LEDSwitch.Apply;
using LEDSwitch.Core;
using LEDSwitch.State;

namespace LEDSwitch.UI;

public static class ScreenRenderer
{
    public static void RenderAll(string outDir, CultureInfo ui)
    {
        Directory.CreateDirectory(outDir);
        foreach (var name in new[] { "Scan", "Main-on", "Main-off", "Main-partial" })
        {
            var controller = new PreviewController(name);
            var strings = Strings.For(ui);
            using var main = new MainViewModel(controller, strings);
            using var scan = name == "Scan" ? new ScanViewModel(controller, strings) : null;
            var window = new MainWindow(main, scan);
            try
            {
                // Render the real window content without Show(), a desktop handle, or hardware.
                var content = (FrameworkElement)window.Content;
                var size = new Size(440, name == "Scan" ? 560 : 860);
                content.Width = size.Width; content.Height = size.Height;
                content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(outDir, name + ".png"));
                encoder.Save(output);
            }
            finally { window.CloseForExit(); }
        }
    }

    // Only fields displayed by the UI are needed here. Names/kinds match the Task 2 fixtures.
    private sealed class PreviewController : IAppController
    {
        public AppState State { get; }
        public ApplyReport? LastReport { get; }
        public ConnectionStatus Connection => ConnectionStatus.Connected;
        public IReadOnlyList<DeviceInfo> CurrentDevices { get; }
        public bool Detecting { get; }
        public event Action? Changed { add { } remove { } }
        public PreviewController(string name)
        {
            CurrentDevices = new[]
            {
                Device(0, "GALAX GeForce RTX 2070 SUPER EX Gamer Black", DeviceKind.Gpu),
                Device(1, "MSI MPG X570 GAMING EDGE WIFI (MS-7C37)", DeviceKind.Motherboard),
                Device(2, "Razer DeathAdder V2 Pro", DeviceKind.Mouse)
            };
            State = FirstScan.Merge(new AppState(), CurrentDevices, DeviceKeys.Assign(CurrentDevices), false);
            Detecting = name == "Scan";
            State.Power = name is "Main-off" or "Main-partial" ? Power.Off : Power.On;
            State.LastLook = new Look(Effect.Solid, 6, 80);
            LastReport = new ApplyReport(State.Power, State.Devices.Where(d => d.Included).Select((d, index) =>
                new DeviceResult(d.Key, d.Name, name == "Main-partial" && index == 0 ? DeviceOutcome.Failed : DeviceOutcome.Done,
                    name == "Main-partial" && index == 0 ? "verify-failed" : "off-mode", null)).ToArray());
        }
        private static DeviceInfo Device(int index, string name, DeviceKind kind)
            => new(index, name, "", "", "", "preview:" + index, kind, 0, Array.Empty<ModeInfo>(), Array.Empty<Rgb>());
        public void SetPower(Power p) { }
        public void SetLook(Look l) { }
        public void SetIncluded(string key, bool included) { }
        public void Rescan() { }
        public bool AdminMode => State.AdminStep == AdminStepState.Done;
        public void StartAdminStep() { }
        public void Uninstall() { }
    }
}
