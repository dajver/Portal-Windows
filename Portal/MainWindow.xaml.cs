//
//  MainWindow.xaml.cs
//  Portal
//

using System.Windows;

namespace Portal;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        Loaded += async (_, _) => await _model.RefreshDevicesAsync();
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e) =>
        await _model.RefreshDevicesAsync();

    private void CastClicked(object sender, RoutedEventArgs e) =>
        _model.Toggle();

    protected override void OnClosed(EventArgs e)
    {
        _model.Shutdown();
        base.OnClosed(e);
    }
}
