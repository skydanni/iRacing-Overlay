using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Zeitdifferenz zur Vergleichsrunde (Vorlage: DeltaPanel)</summary>
public sealed class DeltaPanel() : ViewPanel<DeltaView>(W, H, DeltaView.From)
{
    private const double W = 230, H = 92;

    protected override void Draw(DrawingContext dc, DeltaView v)
    {
        Frame(dc, v.Fill.ToString(), v.Border, 7);
        Text(dc, v.Main, W / 2, H * 0.42, Mono, v.MainSize, v.MainColor);
        if (v.Arrow != 0) Text(dc, v.Arrow < 0 ? "▼" : "▲", W - 16, H * 0.42, SansBold, 12, v.Arrow < 0 ? "#b6f5c8" : "#ffc9c9");
        Text(dc, v.Sub, W / 2, H * 0.82, v.SubBold ? SansBold : Sans, 9, v.SubColor);
    }
}

/// <summary>Tank, Verbrauch und Restrunden (Vorlage: FuelPanel)</summary>
public sealed class FuelPanel() : ViewPanel<FuelView>(W, H, f => FuelView.From(f.Fuel))
{
    private const double W = 320, H = 150, Head = 24, Bar0 = 106, Bar1 = 168;
    private static readonly Rgb Track = new(45, 51, 59), Green = new(63, 185, 80), Red = new(229, 83, 75);

    protected override void Draw(DrawingContext dc, FuelView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 6);
        Bar(dc, "#e5534b", 10, Head - 9, 14, Head + 9);
        Pump(dc);
        Text(dc, v.Tank, 98, Head, Mono, 12, "#ffffff", Align.Right);

        // Renndistanz: grau gefahren, farbig mit dem Sprit noch möglich, Strich = Tank leer
        Bar(dc, "#2d333b", Bar0, Head - 4, Bar1, Head + 4);
        if (v.Done is { } done)
        {
            double at = X(done);
            Bar(dc, "#8b949e", Bar0, Head - 4, at, Head + 4);
            if (v.Empty is { } empty)
            {
                double end = X(empty);
                Bar(dc, Rgb.Mix(Track, v.Enough ? Green : Red, 0.45).ToString(), at, Head - 4, end, Head + 4);
                dc.DrawLine(Line(v.Enough ? "#3fb950" : "#e5534b", 3), new Point(end, Head - 9), new Point(end, Head + 9));
            }
        }
        Text(dc, "LAP", 175, Head, SansBold, 8, "#8b949e", Align.Left);
        Text(dc, v.Laps, W - 10, Head, Mono, 12, "#ffffff", Align.Right);

        dc.DrawLine(Line("#30363d"), new Point(8, 40), new Point(W - 8, 40));
        Text(dc, "PRO RUNDE", 180, 50, SansBold, 7, "#8b949e");
        Text(dc, "RESTRUNDEN", 270, 50, SansBold, 7, "#8b949e");
        Row(dc, 68, "AKT", v.Current, "#e5534b");
        Row(dc, 88, "Ø", v.Average, "#a371f7");
        Row(dc, 108, "LETZTE", v.Last, "#539bf5");

        dc.DrawLine(Line("#30363d"), new Point(8, 122), new Point(W - 8, 122));
        Bar(dc, "#e5534b", 10, 129, 13, 143);
        Text(dc, "BOX", 20, 136, SansBold, 9, "#e6edf3", Align.Left);
        Text(dc, v.Box, 60, 136, Mono, 10, v.BoxColor, Align.Left);
    }

    private static double X(double share) => Bar0 + (Bar1 - Bar0) * share;

    private void Row(DrawingContext dc, double y, string name, FuelRow row, string color)
    {
        Bar(dc, color, 10, y - 7, 13, y + 7);
        Text(dc, name, 20, y, SansBold, 9, "#e6edf3", Align.Left);
        Text(dc, row.PerLap, 180, y, Mono, 10, "#ffffff");
        Text(dc, row.LapsLeft, 270, y, Mono, 10, "#ffffff");
    }

    /// <summary>Zapfsäule selbst gezeichnet: Das Schriftzeichen dafür sieht je nach Windows anders aus.</summary>
    private static void Pump(DrawingContext dc)
    {
        Brush b = Fill("#e6edf3");
        dc.DrawRoundedRectangle(null, Line("#e6edf3", 1.5), new Rect(21.5, Head - 7, 8, 13), 1.5, 1.5);
        dc.DrawRectangle(b, null, new Rect(23.5, Head - 5, 4, 3.5));
        dc.DrawRectangle(b, null, new Rect(20, Head + 5.5, 11, 1.8));
        var hose = Geometry.Parse("M29.5,24 L31.5,24 L31.5,28 A1.6,1.6 0 0 0 34.7,28 L34.7,21 L32,18");
        dc.DrawGeometry(null, Line("#e6edf3", 1.3), hose);
    }
}

/// <summary>Aktuelle, beste und hochgerechnete Rundenzeit, so hoch wie Sprit (Vorlage: LapTimesPanel).
/// Auf Wunsch von Daniel senkrechte Balken statt Schrägstrichen und kein roter Punkt.</summary>
public sealed class LapTimesPanel() : ViewPanel<LapTimesView>(W, H, LapTimesView.From)
{
    private const double W = 160, H = 150, Top = 26, RowHeight = (H - 30) / 3;

    protected override void Draw(DrawingContext dc, LapTimesView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 5);
        Text(dc, "LAP TIMES", 10, 14, SansBold, 7, "#c9d1d9", Align.Left);
        Row(dc, 0, "CURRENT", v.Current, "#ffffff", "#ffffff");
        Row(dc, 1, "BEST", v.Best, "#c9d1d9", "#c9d1d9");
        Row(dc, 2, "PREDICTED", v.Predicted, "#8b949e", v.PredictedColor);
    }

    private void Row(DrawingContext dc, int index, string label, string time, string bar, string color)
    {
        double y = Top + index * RowHeight;
        if (index > 0) dc.DrawLine(Line("#30363d"), new Point(8, y), new Point(W - 8, y));
        Bar(dc, bar, 10, y + 7, 13, y + RowHeight - 6);
        Text(dc, label, 20, y + RowHeight * 0.28, SansBold, 7, "#8b949e", Align.Left);
        Text(dc, time, 20, y + RowHeight * 0.65, SansBold, 14, color, Align.Left);
    }
}

/// <summary>Pedalverlauf über 5 Sekunden, Balken, Gang/Tempo und Lenkrad (Vorlage: InputPanel)</summary>
public sealed class InputPanel() : DrawnPanel(W, H)
{
    private const double W = 380, H = 80, Window = 5, MaxGap = 0.5;
    // Ursprung der Zeichenfläche liegt in der Vorlage bei (6, 6)
    private const double X0 = 10, X1 = 188, Y0 = 10, Y1 = 70, BarTop = 22, GearX = 272, WheelX = 342, Mid = 40;

    private readonly List<(double Time, double Throttle, double Brake, bool Abs)> _history = [];
    private CarFrame _frame = new();
    private double _now;

    public override void Update(CarFrame frame) => Update(frame, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    public void Update(CarFrame frame, double now)
    {
        // War die Anzeige ausgeblendet, keinen Strich über die Lücke ziehen.
        if (_history.Count > 0 && now - _history[^1].Time > MaxGap) _history.Clear();
        _history.Add((now, Pedal(frame.Throttle), Pedal(frame.Brake), frame.AbsActive));
        _history.RemoveAll(p => now - p.Time > Window + 0.3);
        (_frame, _now) = (frame, now);
        InvalidateVisual();
    }

    private static double Pedal(double? v) => v is { } x ? Math.Clamp(x, 0, 1) : 0;

    protected override void Draw(DrawingContext dc)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 5);
        for (int q = 1; q <= 3; q++)
        {
            double y = Y1 - (Y1 - Y0) * q / 4;
            dc.DrawLine(Line("#262b33", 0.6), new Point(X0, y), new Point(X1, y));
        }
        if (_history.Count == 0) return;

        dc.PushClip(new RectangleGeometry(new Rect(X0 - 2, Y0 - 3, X1 - X0 + 3, Y1 - Y0 + 6)));
        Curve(dc, "#3fb950", 0, _history.Count - 1, p => p.Throttle);
        // Bremse rot, orange solange das ABS eingreift
        for (int from = 0; from < _history.Count - 1;)
        {
            int to = from + 1;
            while (to < _history.Count - 1 && _history[to].Abs == _history[from].Abs) to++;
            Curve(dc, _history[from].Abs ? "#ff9f1c" : "#e5534b", from, to, p => p.Brake);
            from = to;
        }
        dc.Pop();

        var last = _history[^1];
        PedalBar(dc, 198, last.Brake, last.Abs ? "#ff9f1c" : "#e5534b", last.Abs ? "#ffb35c" : "#ff7b72");
        PedalBar(dc, 220, last.Throttle, "#3fb950", "#56d364");

        const double r = 27.5;
        var arc = new StreamGeometry();
        using (StreamGeometryContext g = arc.Open())
        {
            double x = r * Math.Cos(50 * Math.PI / 180), y = r * Math.Sin(50 * Math.PI / 180);
            g.BeginFigure(new Point(GearX - x, Mid + y), false, false);
            g.ArcTo(new Point(GearX + x, Mid + y), new Size(r, r), 0, true, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, Line("#57606a", 3), arc);
        Text(dc, GearView.GearText(_frame.Gear), GearX, Mid - 4, SansBold, 18, "#ffffff");
        Text(dc, GearView.SpeedText(_frame.Kmh) + " km/h", GearX, Mid + 18, SansBold, 7, "#c9d1d9");

        Wheel(dc, _frame.Steering ?? 0);
    }

    private void Curve(DrawingContext dc, string color, int from, int to, Func<(double Time, double Throttle, double Brake, bool Abs), double> value)
    {
        if (to <= from) return;
        Point At(int i) => new(X1 - (_now - _history[i].Time) / Window * (X1 - X0), Y1 - (Y1 - Y0) * value(_history[i]));
        var line = new StreamGeometry();
        using (StreamGeometryContext g = line.Open())
        {
            g.BeginFigure(At(from), false, false);
            for (int i = from + 1; i <= to; i++) g.LineTo(At(i), true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, Line(color, 2.2), line);
    }

    private void PedalBar(DrawingContext dc, double x, double value, string color, string textColor)
    {
        dc.DrawRoundedRectangle(Fill("#2d333b"), null, new Rect(x, BarTop, 13, Y1 - BarTop), 3, 3);
        double h = (Y1 - BarTop) * value;
        if (value > 0.01) dc.DrawRoundedRectangle(Fill(color), null, new Rect(x, Y1 - h, 13, h), Math.Min(3, h / 2), Math.Min(3, h / 2));
        Text(dc, Formats.Fixed(value * 100, 0), x + 6.5, 13, SansBold, 7, textColor);
    }

    /// <summary>iRacing: Lenkwinkel positiv = nach links; der Bildschirm dreht positiv im Uhrzeigersinn.</summary>
    private static void Wheel(DrawingContext dc, double steering)
    {
        const double r = 24.75, hub = 7;
        dc.PushTransform(new RotateTransform(-steering * 180 / Math.PI, WheelX, Mid));
        Pen grey = Line("#c9d1d9", 4.5);
        dc.DrawEllipse(null, grey, new Point(WheelX, Mid), r, r);
        dc.DrawEllipse(Fill("#c9d1d9"), null, new Point(WheelX, Mid), hub, hub);
        dc.DrawLine(grey, new Point(WheelX - r, Mid), new Point(WheelX - hub, Mid));
        dc.DrawLine(grey, new Point(WheelX + hub, Mid), new Point(WheelX + r, Mid));
        dc.DrawLine(grey, new Point(WheelX, Mid + hub), new Point(WheelX, Mid + r));
        dc.DrawLine(Line("#e5534b", 5.2), new Point(WheelX, Mid - 28.9), new Point(WheelX, Mid - 20.7));
        dc.Pop();
    }
}
