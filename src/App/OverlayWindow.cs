using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Inhalt eines Overlays.</summary>
public abstract class OverlayPanel : FrameworkElement
{
    /// <summary>1 = Grundgröße</summary>
    public abstract double Scale { set; }
    /// <summary>Deckkraft 0 bis 1. Nicht Opacity: Hervorhebungen dürfen deckender sein als der Rest.</summary>
    public abstract double Alpha { set; }
    public abstract void Update(CarFrame frame);
}

/// <summary>Rahmenloses, durchsichtiges Fenster, das immer vorn liegt und nie den Fokus nimmt.
/// Klicks gehen durch, außer beim Bearbeiten der Positionen. Um die Anzeige herum ist immer ein
/// unsichtbarer Rand, damit Rahmen und Name beim Bearbeiten Platz haben.</summary>
public sealed class OverlayWindow : Window
{
    private const double Side = 8, TopBottom = 32, FrameGap = 5;

    private readonly Rectangle _frame;
    private readonly Border _label;
    private readonly nint _hwnd;
    private (int X, int Y) _wanted, _grab;
    private bool _editing;

    public OverlayPanel Panel { get; }

    /// <summary>Der Nutzer hat die Anzeige verschoben (neue Position in Bildschirmpixeln).</summary>
    public event Action<int, int>? Moved;

    public OverlayWindow(string name, OverlayPanel panel)
    {
        Title = name;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;

        Panel = panel;
        panel.Margin = new Thickness(Side, TopBottom, Side, TopBottom);
        var pink = (Brush)new BrushConverter().ConvertFromString("#e0379b")!;
        _frame = new Rectangle
        {
            Margin = new Thickness(Side - FrameGap, TopBottom - FrameGap, Side - FrameGap, TopBottom - FrameGap),
            Stroke = pink, StrokeThickness = 2, StrokeDashArray = [4, 2],
            Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),     // auch die Lücke ist greifbar
            Visibility = Visibility.Collapsed,
        };
        _label = new Border
        {
            Background = pink, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 1, 8, 3),
            Margin = new Thickness(Side - FrameGap, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = name, Foreground = Brushes.White, FontFamily = new("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold },
        };
        Content = new Grid { Children = { _frame, panel, _label } };

        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        Native.ChangeExStyle(_hwnd, Native.ExTransparent | Native.ExToolWindow | Native.ExNoActivate, 0);
    }

    public bool Editing
    {
        set
        {
            if (_editing == value) return;
            _editing = value;
            _frame.Visibility = _label.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            Cursor = value ? Cursors.SizeAll : null;
            if (value) PlaceLabel();
            else if (IsMouseCaptured) ReleaseMouseCapture();
            Native.ChangeExStyle(_hwnd, value ? 0 : Native.ExTransparent, value ? Native.ExTransparent : 0);
        }
    }

    /// <summary>Linke obere Ecke der Anzeige (ohne den unsichtbaren Rand) in Bildschirmpixeln.</summary>
    public void MoveTo(int x, int y)
    {
        _wanted = (x, y);
        (int dx, int dy) = Offset();
        Native.Move(_hwnd, x - dx, y - dy);
        PlaceLabel();
    }

    /// <summary>Liegt die Anzeige außerhalb aller Monitore, auf den Hauptmonitor holen.</summary>
    public void Rescue()
    {
        PixelRect now = PanelBounds();
        (int x, int y) = ScreenPlacement.Rescue(now, Native.Monitors());
        if ((x, y) == (now.X, now.Y)) return;
        MoveTo(x, y);
        Moved?.Invoke(x, y);
    }

    private PixelRect PanelBounds()
    {
        PixelRect w = Native.Bounds(_hwnd);
        (int dx, int dy) = Offset();
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new(w.X + dx, w.Y + dy, (int)Math.Round(Panel.Width * dpi), (int)Math.Round(Panel.Height * dpi));
    }

    private (int X, int Y) Offset()
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        return ((int)Math.Round(Side * dpi.DpiScaleX), (int)Math.Round(TopBottom * dpi.DpiScaleY));
    }

    /// <summary>Name über der Anzeige, am oberen Bildschirmrand darunter.</summary>
    private void PlaceLabel()
    {
        PixelRect w = Native.Bounds(_hwnd);
        bool cut = Native.Monitors().FirstOrDefault(m => w.X + w.Width / 2 >= m.X && w.X + w.Width / 2 < m.Right
            && w.Y + w.Height / 2 >= m.Y && w.Y + w.Height / 2 < m.Bottom) is { Width: > 0 } screen && w.Y < screen.Y;
        _label.VerticalAlignment = cut ? VerticalAlignment.Bottom : VerticalAlignment.Top;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (!IsMouseCaptured) MoveTo(_wanted.X, _wanted.Y);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!_editing) return;
        PixelRect w = Native.Bounds(_hwnd);
        (int cx, int cy) = Native.MessageCursor();
        _grab = (cx - w.X, cy - w.Y);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) FollowCursor();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        FollowCursor();     // bei schnellen Bewegungen fehlt sonst das letzte Stück
        ReleaseMouseCapture();
    }

    private void FollowCursor()
    {
        (int cx, int cy) = Native.MessageCursor();
        Native.Move(_hwnd, cx - _grab.X, cy - _grab.Y);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        PixelRect p = PanelBounds();
        _wanted = (p.X, p.Y);
        PlaceLabel();
        Moved?.Invoke(p.X, p.Y);
        Rescue();
    }
}
