using System.Globalization;
using System.Windows;
using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Zeichnet TC | Gang | km/h | ABS. Maße und Farben aus GearPanel im Python-Skript.
/// Die Eckenradien sind halbiert, weil Tk seine geglätteten Ecken nur halb so rund zeichnet.</summary>
public sealed class GearPanel : OverlayPanel
{
    private const double W = 330, H = 92;

    private static readonly Typeface Mono = Bold("Consolas");
    private static readonly Typeface SansBold = Bold("Segoe UI");
    private static readonly Typeface Sans = new("Segoe UI");

    private static readonly Brush Back = Solid("#282c34"), Tile = Solid("#22262e"), White = Solid("#ffffff");
    private static readonly Brush Muted = Solid("#8b949e"), Unit = Solid("#c9d1d9");
    private static readonly Brush Yellow = Solid("#ffd33d"), Red = Solid("#ff4d4d"), Blue = Solid("#539bf5");
    private static readonly Brush TcTint = Solid("#4a3f12"), AbsTint = Solid("#15335c");
    private static readonly Pen Border = Line("#57606a"), Divider = Line("#3a3f48");

    private double _scale;
    private GearView? _view;

    public GearPanel(double scale) => Scale = scale;

    public override double Scale
    {
        set
        {
            _scale = value;
            Width = W * value;
            Height = H * value;
            InvalidateVisual();
        }
    }

    public override void Update(CarFrame frame) => Show(GearView.From(frame));

    /// <summary>Neuen Inhalt anzeigen. Zeichnet nur, wenn sich etwas Sichtbares geändert hat.</summary>
    public bool Show(GearView view)
    {
        if (_view == view) return false;
        _view = view;
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_view is not { } v) return;
        dc.PushTransform(new ScaleTransform(_scale, _scale));
        dc.DrawRoundedRectangle(Back, Border, new Rect(2, 2, W - 4, H - 4), 7, 7);

        Setting(dc, 26, "TC", v.Tc, Yellow, v.TcActive ? TcTint : null);

        dc.DrawRoundedRectangle(Tile, null, new Rect(54, 10, 98, H - 20), 5, 5);
        Brush gear = v.Shift switch { ShiftState.Now => Red, ShiftState.Soon => Yellow, _ => White };
        Text(dc, v.Gear, 103, H * 0.47, Mono, 44, gear);
        Text(dc, "GANG", 103, H * 0.86, Sans, 7, Muted);

        Text(dc, v.Speed, 222, H * 0.42, Mono, 30, White);
        Text(dc, "km/h", 222, H * 0.80, Sans, 9, Unit);

        dc.DrawLine(Divider, new Point(278, 16), new Point(278, H - 16));
        Setting(dc, W - 26, "ABS", v.Abs, Blue, v.AbsActive ? AbsTint : null);
        dc.Pop();
    }

    private void Setting(DrawingContext dc, double x, string label, string value, Brush color, Brush? tint)
    {
        if (tint is not null)
            dc.DrawRoundedRectangle(tint, null, new Rect(x - 19, 9, 38, H - 18), 4, 4);
        Text(dc, value, x, H * 0.44, Mono, 24, color);
        Text(dc, label, x, H * 0.80, SansBold, 8, Muted);
    }

    /// <summary>Text mittig um (x, y). Größe in Punkt wie in der Vorlage.</summary>
    private void Text(DrawingContext dc, string text, double x, double y, Typeface face, double points, Brush color)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face,
            points * 96 / 72, color, VisualTreeHelper.GetDpi(this).PixelsPerDip * _scale);
        dc.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
    }

    private static Typeface Bold(string family) =>
        new(new FontFamily(family), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static SolidColorBrush Solid(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private static Pen Line(string hex)
    {
        var p = new Pen(Solid(hex), 1);
        p.Freeze();
        return p;
    }
}
