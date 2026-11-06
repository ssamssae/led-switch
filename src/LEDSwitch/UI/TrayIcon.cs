using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using LEDSwitch.Core;
using Forms = System.Windows.Forms;

namespace LEDSwitch.UI;

public sealed class TrayIcon : IDisposable
{
    private readonly IAppController controller;
    private readonly TrayMenuModel model;
    private readonly MainViewModel main;
    private readonly Strings text;
    private readonly Forms.NotifyIcon icon;
    private readonly Forms.ContextMenuStrip menu;
    private readonly Forms.ToolStripMenuItem header, power;
    private readonly List<Image> images = new();
    private readonly Icon appIcon;
    private bool disposed;
    public TrayIcon(IAppController controller, MainViewModel main, Strings text, Action open, Action quit)
    {
        this.controller = controller; this.main = main; this.text = text; model = new TrayMenuModel(controller, text);
        menu = new Forms.ContextMenuStrip { ShowImageMargin = true, BackColor = Color.FromArgb(22, 25, 32), ForeColor = Color.FromArgb(232, 234, 237),
            Font = new Font(text.IsKorean ? "Malgun Gothic" : "Segoe UI", 10), Renderer = new Forms.ToolStripProfessionalRenderer(new MenuColors()) };
        header = new Forms.ToolStripMenuItem { Enabled = false };
        power = new Forms.ToolStripMenuItem(); power.Click += (_, _) => main.ToggleClicked();
        var colors = new Forms.ToolStripMenuItem(model.ColorsText);
        colors.DropDown.ForeColor = menu.ForeColor; colors.DropDown.BackColor = menu.BackColor;
        colors.DropDown.Font = menu.Font; colors.DropDown.Renderer = menu.Renderer;
        for (var i = 0; i < Palette.Colors.Count; i++)
        {
            var index = i; var color = Palette.Colors[i]; var swatch = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(swatch))
            using (var brush = new SolidBrush(Color.FromArgb(color.R, color.G, color.B))) graphics.FillRectangle(brush, 2, 2, 12, 12);
            images.Add(swatch);
            colors.DropDownItems.Add(new Forms.ToolStripMenuItem(model.ColorNames[i], swatch, (_, _) => main.ColorClicked(index)));
        }
        menu.Items.Add(header); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add(power); menu.Items.Add(colors);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem(model.OpenText, null, (_, _) => open()));
        menu.Items.Add(new Forms.ToolStripMenuItem(model.QuitText, null, (_, _) => quit()));
        appIcon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location) ?? (Icon)SystemIcons.Application.Clone();
        icon = new Forms.NotifyIcon { Icon = appIcon, ContextMenuStrip = menu, Text = text["app.name"], Visible = true };
        icon.DoubleClick += (_, _) => open(); menu.Opening += (_, _) => Refresh(); controller.Changed += Refresh; Refresh();
    }
    private void Refresh()
    {
        if (disposed) return;
        header.Text = model.HeaderText; power.Text = model.PowerItemText;
        icon.Text = model.HeaderText.Length <= 63 ? model.HeaderText : text["app.name"];
    }
    public void Notify(string message)
    {
        if (disposed) return;
        icon.BalloonTipTitle = text["app.name"]; icon.BalloonTipText = message; icon.BalloonTipIcon = Forms.ToolTipIcon.Info; icon.ShowBalloonTip(3000);
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true; controller.Changed -= Refresh;
        icon.Visible = false; icon.Dispose(); menu.Dispose(); appIcon.Dispose(); foreach (var item in images) item.Dispose();
    }
    private sealed class MenuColors : Forms.ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(22, 25, 32);
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        public override Color MenuItemSelected => Color.FromArgb(42, 59, 85);
        public override Color MenuItemBorder => Color.FromArgb(61, 90, 133);
        public override Color MenuBorder => Color.FromArgb(35, 39, 47);
    }
}
