using System.Windows;
using System.Windows.Controls;

namespace LEDSwitch.UI;

public partial class ScanView : UserControl
{
    private readonly ScanViewModel model;
    public ScanView(ScanViewModel model) { this.model = model; InitializeComponent(); DataContext = model; }
    private void AdminClicked(object sender, RoutedEventArgs e) => model.AdminClicked();
}
