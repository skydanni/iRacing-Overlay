using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Gemeinsame Grundlage der gezeichneten Anzeigen. Maße, Schriftgrößen (in Punkt) und Farben sind die
/// der Python-Vorlage. Eckenradien sind halbiert, weil Tk seine geglätteten Ecken nur halb so rund zeichnet.</summary>
public abstract class DrawnPanel : OverlayPanel
{
    protected enum Align { Left, Center, Right }

    protected static readonly Typeface Mono = Face("Consolas", FontWeights.Bold);
    protected static readonly Typeface Sans = Face("Segoe UI", FontWeights.Normal);
    protected static readonly Typeface SansBold = Face("Segoe UI", FontWeights.Bold);
    private static readonly ConcurrentDictionary<string, Brush> Brushes = new();
    private static readonly ConcurrentDictionary<(string, double), Pen> Pens = new();

    private double _w, _h;
    private double _scale = 1, _alpha = 1;
    private readonly Dictionary<(string, Typeface, double, string), FormattedText> _texts = [];
    private double _textScale;

    protected DrawnPanel(double width, double height)
    {
        (_w, _h) = (width, height);
        Scale = 1;
    }

    public sealed override double Scale
    {
        set
        {
            _scale = value;
            Width = _w * value;
            Height = _h * value;
            InvalidateVisual();
        }
    }

    public sealed override double Alpha { set { _alpha = value; InvalidateVisual(); } }

    protected double BaseWidth => _w;
    protected double BaseHeight => _h;

    /// <summary>Grundgröße an den Inhalt anpassen</summary>
    protected void Resize(double width, double height)
    {
        if (Math.Abs(width - _w) < 0.5 && Math.Abs(height - _h) < 0.5) return;
        (_w, _h) = (width, height);
        Scale = _scale;
    }

    /// <summary>In Grundgröße zeichnen, die Vergrößerung ist schon eingestellt.</summary>
    protected abstract void Draw(DrawingContext dc);

    /// <summary>Hervorhebung über der fertigen Anzeige, mit eigener Deckkraft</summary>
    protected virtual void DrawAbove(DrawingContext dc, double alpha) { }

    /// <summary>Wie oft wirklich gezeichnet wurde (für die Leistungsmessung)</summary>
    public int DrawCount { get; private set; }

    protected sealed override void OnRender(DrawingContext dc)
    {
        DrawCount++;
        dc.PushTransform(new ScaleTransform(_scale, _scale));
        dc.PushOpacity(_alpha);
        Draw(dc);
        dc.Pop();
        DrawAbove(dc, _alpha);
        dc.Pop();
    }

    protected static Brush Fill(string hex) => Brushes.GetOrAdd(hex, h =>
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h));
        b.Freeze();
        return b;
    });

    protected static Pen Line(string hex, double width = 1) => Pens.GetOrAdd((hex, width), k =>
    {
        var p = new Pen(Fill(k.Item1), k.Item2) { LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    });

    protected void Frame(DrawingContext dc, string fill, string border, double radius) =>
        dc.DrawRoundedRectangle(Fill(fill), Line(border), new Rect(2, 2, _w - 4, _h - 4), radius, radius);

    protected static void Bar(DrawingContext dc, string color, double x0, double y0, double x1, double y1)
    {
        if (x1 > x0) dc.DrawRectangle(Fill(color), null, new Rect(x0, y0, x1 - x0, y1 - y0));
    }

    /// <summary>Text, senkrecht mittig um y.</summary>
    protected void Text(DrawingContext dc, string text, double x, double y, Typeface face, double points, string color, Align align = Align.Center)
    {
        FormattedText ft = Layout(text, face, points, color);
        double w = ft.WidthIncludingTrailingWhitespace;
        dc.DrawText(ft, new Point(align switch { Align.Left => x, Align.Right => x - w, _ => x - w / 2 }, y - ft.Height / 2));
    }

    protected double TextWidth(string text, Typeface face, double points) => Layout(text, face, points, "#ffffff").WidthIncludingTrailingWhitespace;

    /// <summary>Text setzen. Fertige Texte werden behalten, denn die meisten ändern sich von Bild zu Bild nicht.</summary>
    private FormattedText Layout(string text, Typeface face, double points, string color)
    {
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip * _scale;
        if (scale != _textScale || _texts.Count > 400)
        {
            _texts.Clear();
            _textScale = scale;
        }
        if (_texts.TryGetValue((text, face, points, color), out FormattedText? known)) return known;
        return _texts[(text, face, points, color)] = new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, points * 96 / 72, Fill(color), scale);
    }

    private static Typeface Face(string family, FontWeight weight, FontStyle? style = null) =>
        new(new FontFamily(family), style ?? FontStyles.Normal, weight, FontStretches.Normal);
}

/// <summary>Anzeige, die nur bei sichtbaren Änderungen neu gezeichnet wird.</summary>
public abstract class ViewPanel<T>(double width, double height, Func<CarFrame, T> build) : DrawnPanel(width, height) where T : struct, IEquatable<T>
{
    private T? _view;

    public override void Update(CarFrame frame)
    {
        T view = build(frame);
        if (_view is { } old && old.Equals(view)) return;
        _view = view;
        Fit(view);
        InvalidateVisual();
    }

    /// <summary>Nach einer geänderten Option: Größe und Bild erneuern</summary>
    protected void Refresh()
    {
        if (_view is { } v) Fit(v);
        InvalidateVisual();
    }

    /// <summary>Bei Anzeigen mit wechselnder Größe: vor dem Zeichnen anpassen</summary>
    protected virtual void Fit(T v) { }

    protected sealed override void Draw(DrawingContext dc)
    {
        if (_view is { } v) Draw(dc, v);
    }

    protected abstract void Draw(DrawingContext dc, T v);
}
