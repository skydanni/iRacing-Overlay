using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace IRacingOverlay.App;

/// <summary>Kleine Leiste mit "Fertig", solange die Positionen bearbeitet werden. Nimmt keinen Fokus.</summary>
public sealed class EditBar : Window
{
    private const double BottomGap = 40;

    public event Action? Done;

    public EditBar()
    {
        Title = "Positionen bearbeiten";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;

        var button = new Button { Content = "Fertig", Style = (Style)FindResource("PinkBtn"), Margin = new Thickness(18, 0, 0, 0), Focusable = false };
        button.Click += (_, _) => Done?.Invoke();
        Content = new Border
        {
            Background = (Brush)FindResource("Back"), BorderBrush = (Brush)FindResource("FieldLine"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 12, 14, 12),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Overlays mit der Maus an die gewünschte Stelle ziehen", VerticalAlignment = VerticalAlignment.Center,
                        Foreground = (Brush)FindResource("Fg"), FontFamily = new FontFamily("Segoe UI"), FontSize = 14,
                    },
                    button,
                },
            },
        };
        SourceInitialized += (_, _) => Native.ChangeExStyle(new WindowInteropHelper(this).Handle, Native.ExToolWindow | Native.ExNoActivate, 0);
        SizeChanged += (_, _) =>
        {
            Rect area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Bottom - ActualHeight - BottomGap;
        };
    }
}
