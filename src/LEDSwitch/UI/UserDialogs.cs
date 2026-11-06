using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LEDSwitch.UI;

internal static class UserDialogs
{
    public static bool ConfirmRemoval(Strings text, string message) => Create(text, message, "uninstall.button").ShowDialog() == true;
    public static bool ConfirmAdmin(Strings text, string message) => Create(text, message, "admin.proceed").ShowDialog() == true;
    public static void Acknowledge(Strings text, string message) => Create(text, message, null).ShowDialog();

    internal static Window Create(Strings text, string message, string? acceptKey)
    {
        var confirm = acceptKey != null;
        var owner = Application.Current?.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible);
        var window = new Window
        {
            Title = text["app.name"], Width = 420, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ShowInTaskbar = owner == null, FontFamily = new FontFamily("Segoe UI"), FontSize = 14
        };
        if (owner != null) window.Owner = owner;
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/LEDSwitch;component/UI/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        window.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 22) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var accept = new Button { Content = text[acceptKey ?? "common.ok"], IsDefault = !confirm, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        accept.SetResourceReference(FrameworkElement.StyleProperty, "SelectedButton");
        accept.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(accept);
        if (confirm)
        {
            var cancel = new Button { Content = text["common.cancel"], IsCancel = true, IsDefault = true, MinWidth = 80 };
            cancel.SetResourceReference(FrameworkElement.StyleProperty, "PillButton");
            buttons.Children.Add(cancel);
        }
        panel.Children.Add(buttons); window.Content = panel;
        return window;
    }
}
