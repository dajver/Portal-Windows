//
//  MainWindow.xaml.cs
//  Portal
//

using System.Windows;

namespace Portal;

public partial class MainWindow : Window
{
    private readonly ScreenCaster _caster = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _caster;
        Loaded += async (_, _) => await _caster.RefreshDevicesAsync();
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e) =>
        await _caster.RefreshDevicesAsync();

    private void CastClicked(object sender, RoutedEventArgs e) =>
        _caster.Toggle();

    protected override void OnClosed(EventArgs e)
    {
        _caster.Stop();
        base.OnClosed(e);
    }
}
