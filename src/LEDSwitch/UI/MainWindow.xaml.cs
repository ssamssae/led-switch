using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LEDSwitch.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel main;
    private readonly ScanViewModel? scan;
    private readonly DispatcherTimer transition = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool canClose;
    public MainWindow(MainViewModel main, ScanViewModel? scan)
    {
        this.main = main; this.scan = scan;
        InitializeComponent();
        FontFamily = new FontFamily(main.Text.IsKorean ? "Malgun Gothic" : "Segoe UI");
        DataContext = main;
        transition.Tick += (_, _) => { transition.Stop(); ShowMain(); };
        if (scan == null) ShowMain();
        else
        {
            Height = 560; MaximizeButton.Visibility = Visibility.Collapsed;
            Page.Content = new ScanView(scan); scan.PropertyChanged += ScanChanged;
            CheckScan();
        }
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            transition.Stop(); if (scan != null) scan.PropertyChanged -= ScanChanged;
            if (Page.Content is IDisposable view) view.Dispose();
        };
    }
    private void ScanChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Dispatcher.CheckAccess()) CheckScan();
        else Dispatcher.BeginInvoke(new Action(CheckScan));
    }
    private void CheckScan() { if (scan?.IsDone == true && Page.Content is ScanView && !transition.IsEnabled) transition.Start(); }
    private void ShowMain()
    {
        if (Page.Content is IDisposable previous) previous.Dispose();
        Height = 860; MaximizeButton.Visibility = Visibility.Visible;
        Page.Content = new MainView(main);
    }
    private void MinimizeClicked(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void HideClicked(object sender, RoutedEventArgs e) => Hide();
    private void OnClosing(object? sender, CancelEventArgs e) { if (!canClose) { e.Cancel = true; Hide(); } }
    public void Open() { Show(); WindowState = WindowState.Normal; Activate(); }
    public void CloseForExit() { canClose = true; Close(); }
}
