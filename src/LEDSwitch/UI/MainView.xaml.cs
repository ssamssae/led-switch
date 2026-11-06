using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using LEDSwitch.Core;
using LightEffect = LEDSwitch.Core.Effect;

namespace LEDSwitch.UI;

public partial class MainView : UserControl, IDisposable
{
    private readonly MainViewModel model;
    private bool syncing = true, disposed;
    public MainView(MainViewModel model)
    {
        this.model = model;
        InitializeComponent(); DataContext = model;
        for (var i = 0; i < Palette.Colors.Count; i++)
        {
            var index = i;
            var button = new Button { Width = 36, Height = 36, Padding = new Thickness(0), BorderThickness = new Thickness(3),
                Style = (Style)FindResource("PillButton"), Background = Brush(Palette.Colors[i]), ToolTip = model.Text["color." + i] };
            System.Windows.Automation.AutomationProperties.SetName(button, model.Text["color." + i]);
            button.Click += (_, _) => model.ColorClicked(index); Colors.Children.Add(button);
        }
        foreach (LightEffect effect in Enum.GetValues(typeof(LightEffect)))
        {
            var button = new Button { Content = model.Text.EffectName(effect), Tag = effect,
                Style = (Style)FindResource("PillButton"), Margin = new Thickness(0, 0, 8, 0) };
            button.Click += (_, _) => model.EffectClicked(effect); Effects.Children.Add(button);
        }
        BrightnessSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => model.BrightnessReleased()));
        model.PropertyChanged += Changed;
        UpdateAppearance();
    }
    private static SolidColorBrush Brush(Rgb color) => new(Color.FromRgb(color.R, color.G, color.B));
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (Dispatcher.CheckAccess()) UpdateAppearance();
        else Dispatcher.BeginInvoke(new Action(UpdateAppearance));
    }
    private void UpdateAppearance()
    {
        if (disposed) return;
        syncing = true;
        try
        {
            var accent = Brush(Palette.Colors[model.SelectedEffect is LightEffect.Rainbow or LightEffect.Original ? 6 : model.SelectedColorIndex]);
            PowerButton.BorderBrush = model.IsOn ? accent : (Brush)FindResource("TextSecondary");
            PowerButton.Effect = new DropShadowEffect { Color = accent.Color, BlurRadius = 48, ShadowDepth = 0, Opacity = model.IsOn ? .33 : 0 };
            StatusDot.Fill = model.IsOn ? accent : (Brush)FindResource("TextSecondary");
            PreviewStrip.Background = accent;
            for (var i = 0; i < Colors.Children.Count; i++)
                ((Button)Colors.Children[i]).BorderBrush = (Brush)FindResource(i == model.SelectedColorIndex ? "LinkBrush" : "PanelBackground");
            foreach (Button button in Effects.Children)
                button.Style = (Style)FindResource((LightEffect)button.Tag == model.SelectedEffect ? "SelectedButton" : "PillButton");
            BrightnessSlider.Value = model.Brightness;
        }
        finally { syncing = false; }
    }
    private void ToggleClicked(object sender, RoutedEventArgs e) => model.ToggleClicked();
    private void BrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!syncing) model.BrightnessChanging((int)Math.Round(e.NewValue)); }
    private void BrightnessMouseReleased(object sender, MouseButtonEventArgs e) => model.BrightnessReleased();
    private void BrightnessKeyReleased(object sender, KeyEventArgs e) => model.BrightnessReleased();
    private void IncludeClicked(object sender, RoutedEventArgs e) => model.IncludeClicked((string)((Button)sender).Tag);
    private void RescanClicked(object sender, RoutedEventArgs e) => model.RescanClicked();
    private void AdminClicked(object sender, RoutedEventArgs e) => model.AdminClicked();
    private void UninstallClicked(object sender, RoutedEventArgs e) => model.UninstallClicked();
    public void Dispose() { disposed = true; model.PropertyChanged -= Changed; }
}
