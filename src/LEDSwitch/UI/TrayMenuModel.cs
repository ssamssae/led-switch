using System.Collections.Generic;
using System.Linq;
using LEDSwitch.State;

namespace LEDSwitch.UI;

public sealed class TrayMenuModel
{
    private readonly IAppController controller;
    private readonly Strings text;
    public TrayMenuModel(IAppController c, Strings s) { controller = c; text = s; }
    public string HeaderText => text.Format("tray.header", MainViewModel.Status(controller, text));
    public string PowerItemText => text[controller.State.Power == Power.On ? "button.off" : "button.on"];
    public IReadOnlyList<string> ColorNames => Enumerable.Range(0, 8).Select(i => text["color." + i]).ToArray();
    public string ColorsText => text["tray.colors"];
    public string OpenText => text["tray.open"];
    public string QuitText => text["tray.quit"];
}
