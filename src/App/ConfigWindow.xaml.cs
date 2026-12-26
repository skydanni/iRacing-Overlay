using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace IRacingOverlay.App;

public partial class ConfigWindow : Window
{
    public event Action? EditRequested;
    public event Action? TrackAgainRequested;

    public ConfigWindow(ConfigModel model)
    {
        InitializeComponent();
        DataContext = model;
        MaxHeight = SystemParameters.WorkArea.Height + 14;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SourceInitialized += (_, _) => Native.RoundCorners(new WindowInteropHelper(this).Handle);
        // Maximierte Fenster ohne Rahmen ragen sonst über den Bildschirmrand hinaus.
        StateChanged += (_, _) => Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnTrackAgain(object sender, RoutedEventArgs e)
    {
        TrackAgainRequested?.Invoke();
        ((Button)sender).Content = "Wird neu aufgezeichnet";
        ((Button)sender).IsEnabled = false;
    }

    private void OnEdit(object sender, RoutedEventArgs e) => EditRequested?.Invoke();
}
