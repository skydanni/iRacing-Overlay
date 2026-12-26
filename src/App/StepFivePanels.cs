using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Anzeige, die sich auch ohne neue Werte bewegt. Zeichnet höchstens so oft wie angegeben.</summary>
public abstract class MovingPanel<T>(double width, double height, double fps, Func<CarFrame, T?> build) : DrawnPanel(width, height) where T : class
{
    private T? _data;
    private double _drawn = double.NegativeInfinity;

    /// <summary>Fortlaufende Sekunden für Bewegungen</summary>
    protected double Now { get; private set; }

    public override void Update(CarFrame frame) => Update(frame, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    public void Update(CarFrame frame, double now)
    {
        if (now - _drawn < 1 / fps - 0.004) return;     // etwas Spielraum, sonst fällt jedes zweite Bild aus
        if (build(frame) is not { } data) return;
        (_data, _drawn, Now) = (data, now, now);
        InvalidateVisual();
    }

    protected sealed override void Draw(DrawingContext dc)
    {
        if (_data is { } d) Draw(dc, d);
    }

    protected abstract void Draw(DrawingContext dc, T d);

    protected static StreamGeometry Path(IReadOnlyList<Point> points, bool closed = false)
    {
        var g = new StreamGeometry();
        using (StreamGeometryContext c = g.Open())
        {
            c.BeginFigure(points[0], false, closed);
            c.PolyLineTo([.. points.Skip(1)], true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Linie mit runden Enden</summary>
    protected static Pen RoundLine(string color, double width) => RoundPens.TryGetValue((color, width), out Pen? known) ? known : RoundPens[(color, width)] = NewRound(color, width);

    private static readonly Dictionary<(string, double), Pen> RoundPens = [];

    private static Pen NewRound(string color, double width)
    {
        var p = new Pen(Fill(color), width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }
}

/// <summary>Streckenkarte mit allen Autos und dem Rückkehrpunkt nach einem Boxenstopp (Vorlage: TrackPanel)</summary>
public sealed class TrackPanel() : MovingPanel<TrackView>(W, H, 30, f => f.Around?.Track)
{
    private const double W = 330, H = 240, Pad = 18, Car = 9, LabelGap = 17;
    private const double LossWidth = 200, LossHeight = 18;

    private int _rotation;
    private bool _flip;
    private IReadOnlyList<MapPoint>? _shape;
    private Point[] _points = [];
    private Geometry? _line;
    private Rect _lossAt;
    private int _boxSide = 1;

    /// <summary>0, 90, 180 oder 270 Grad</summary>
    public int Rotation { set { if (_rotation != value) { _rotation = value; _shape = null; InvalidateVisual(); } } }
    public bool Flip { set { if (_flip != value) { _flip = value; _shape = null; InvalidateVisual(); } } }

    private void Prepare(IReadOnlyList<MapPoint> shape)
    {
        _shape = shape;
        Point[] p = [.. shape.Select(m =>
        {
            (double x, double y) = (_flip ? -m.X : m.X, m.Y);
            for (int i = 0; i < _rotation / 90; i++) (x, y) = (-y, x);
            return new Point(x, -y);        // Bildschirm: y nach unten
        })];
        double x0 = p.Min(q => q.X), x1 = p.Max(q => q.X), y0 = p.Min(q => q.Y), y1 = p.Max(q => q.Y);
        Point[] Fit(double height)
        {
            double zoom = Math.Min((W - 2 * Pad) / Math.Max(x1 - x0, 1e-6), (height - 2 * Pad) / Math.Max(y1 - y0, 1e-6));
            return [.. p.Select(q => new Point(W / 2 + (q.X - (x0 + x1) / 2) * zoom, height / 2 + (q.Y - (y0 + y1) / 2) * zoom))];
        }
        _points = Fit(H);

        // Text zum Boxenstopp in eine freie Ecke, am liebsten unten rechts wie in der Vorlage.
        // Ist keine frei, wird die Strecke etwas kleiner und der Text steht darunter.
        Rect[] corners = [new(W - LossWidth, H - LossHeight, LossWidth, LossHeight), new(0, H - LossHeight, LossWidth, LossHeight), new(W - LossWidth, 0, LossWidth, LossHeight), new(0, 0, LossWidth, LossHeight)];
        int free = Array.FindIndex(corners, c => !_points.Any(q => Rect.Inflate(c, Car + 5, Car + 5).Contains(q)));
        if (free < 0) _points = Fit(H - LossHeight + 4);
        _lossAt = corners[Math.Max(free, 0)];
        _line = Path(_points, true);
    }

    /// <summary>Punkt auf der Karte zu einem Streckenanteil</summary>
    private Point At(double share)
    {
        double f = (share - Math.Floor(share)) * _points.Length;
        int i = (int)f % _points.Length;
        Point a = _points[i], b = _points[(i + 1) % _points.Length];
        return a + (b - a) * (f - Math.Floor(f));
    }

    private Vector Across(double share)
    {
        Vector v = At(share + 0.004) - At(share - 0.004);
        if (v.Length < 1e-6) return new(0, -1);
        v.Normalize();
        return new(-v.Y, v.X);
    }

    protected override void Draw(DrawingContext dc, TrackView d)
    {
        if (d.Shape is not { } shape)
        {
            _shape = null;
            Frame(dc, "#1b1e24", "#3a3f48", 6);
            Text(dc, "STRECKENKARTE", W / 2, H * 0.38, SansBold, 12, "#8b949e");
            if (d.Message is { } m) Text(dc, m, W / 2, H * 0.6, SansBold, 9, "#c9d1d9");
            else
            {
                Text(dc, "Fahr eine saubere Runde,", W / 2, H * 0.57, SansBold, 9, "#c9d1d9");
                Text(dc, "dann wird die Strecke aufgezeichnet.", W / 2, H * 0.64, SansBold, 9, "#c9d1d9");
            }
            return;
        }
        if (!ReferenceEquals(shape, _shape)) Prepare(shape);
        dc.DrawGeometry(null, Line("#000000", 9), _line);
        dc.DrawGeometry(null, Line("#f0f0f0", 4.5), _line);
        Point start = At(0);
        Vector across = Across(0);
        dc.DrawLine(Line("#000000", 5), start - across * 9, start + across * 9);
        dc.DrawLine(Line("#ffffff", 2.5), start - across * 8, start + across * 8);

        if (d.Box is var (from, to))
        {
            double span = to - from - Math.Floor(to - from);
            StreamGeometry bar = Path([.. Enumerable.Range(0, 25).Select(q => At(from + span * q / 24))]);
            dc.DrawGeometry(null, Line("#000000", 12), bar);
            dc.DrawGeometry(null, Line("#ff9f1c", 8), bar);
        }
        foreach (TrackCar car in d.Cars.Where(c => !c.Me).OrderByDescending(c => c.Place ?? 999))
        {
            Point p = At(car.At);
            dc.DrawEllipse(Fill("#000000"), null, p, Car + 1.5, Car + 1.5);
            dc.DrawEllipse(Fill("#f0f0f0"), null, p, Car, Car);
            dc.DrawEllipse(Fill(d.Multiclass ? car.Color : "#2d333b"), null, p, Car - 1.6, Car - 1.6);
            Text(dc, Place(car), p.X, p.Y, SansBold, 7, d.Multiclass ? Palette.TextOn(car.Color) : "#ffffff");
        }
        if (d.Box is var (a, b)) BoxLabel(dc, a + (b - a - Math.Floor(b - a)) / 2);
        if (d.Cars.FirstOrDefault(c => c.Me) is { } me)
        {
            Point p = At(me.At);
            dc.DrawEllipse(Fill("#000000"), null, p, Car * 1.25 + 2, Car * 1.25 + 2);
            dc.DrawEllipse(Fill("#ffffff"), null, p, Car * 1.25, Car * 1.25);
            Text(dc, Place(me), p.X, p.Y, SansBold, 9, "#000000");
        }
        if (d.Loss is { } loss)
        {
            string text = $"Box ≈ {Formats.Fixed(loss, 0)} s" + (d.Split is var (lane, service) ? $"  ({Formats.Fixed(lane, 0)} Gasse + {Formats.Fixed(service, 0)} Service)" : "");
            bool right = _lossAt.X > 0;
            Text(dc, text, right ? W - 8 : 8, _lossAt.Y + LossHeight / 2 + (_lossAt.Y > 0 ? -3 : 3), SansBold, 8, "#ff9f1c", right ? Align.Right : Align.Left);
        }
    }

    private static string Place(TrackCar car) => car.Place?.ToString(CultureInfo.InvariantCulture) ?? "–";

    /// <summary>Beschriftung neben den Balken, auf die Seite mit mehr Platz. In der Vorlage lag sie teils auf Strecke und Autos.</summary>
    private void BoxLabel(DrawingContext dc, double share)
    {
        Point mid = At(share);
        Vector across = Across(share);
        Point Spot(int side)
        {
            Point p = mid + across * (side * LabelGap);
            p.X += Math.Sign(across.X * side) * Math.Abs(across.X) * 6;     // waagerecht ist der Text breiter
            return new(Math.Clamp(p.X, 14, W - 14), Math.Clamp(p.Y, 8, H - 8));
        }
        double Room(int side) => Spot(side) is var s ? _points.Where((_, i) => i % 5 == 0).Min(p => (p - s).Length) : 0;
        if (Room(-_boxSide) > Room(_boxSide) + 5) _boxSide = -_boxSide;     // nicht bei jeder Kleinigkeit die Seite wechseln
        Point at = Spot(_boxSide);
        Text(dc, "BOX", at.X, at.Y, SansBold, 8, "#ff9f1c");
    }
}

/// <summary>Autos direkt neben, vor und hinter dem Fahrer. Gelb = daneben, rot = Überlappung (Aussehen: RadarPanel der Vorlage)</summary>
public sealed class RadarPanel() : MovingPanel<Radar>(W, H, 60, f => f.Around?.Radar)
{
    private const double W = 110, H = 150, Edge = 6, Inner = W - 2 * Edge, Tall = H - 2 * Edge, Lane = Inner / 3;
    private const double PerMeter = (Tall / 2 - 6) / Radar.Range, CarLength = 4.6 * PerMeter, CarWidth = Lane * 0.42;

    private readonly Dictionary<int, double> _lanes = [];
    private double _before;

    protected override void Draw(DrawingContext dc, Radar d)
    {
        // Seit der Messung ist etwas Zeit vergangen: weiterrechnen, sonst ruckelt es, weil Bild und Messung nicht im selben Takt laufen.
        double since = d.Stamp > 0 ? Math.Clamp(Now - d.Stamp, 0, 0.1) : 0;
        double step = Now - _before, slide = 1 - Math.Exp(-Math.Max(step, 0) / 0.07);
        if (step > 0.3) _lanes.Clear();
        _before = Now;
        foreach (int gone in _lanes.Keys.Where(i => !d.Cars.Any(c => c.Index == i)).ToArray()) _lanes.Remove(gone);

        Frame(dc, "#4a4d53", "#5c6067", 5);
        dc.PushTransform(new TranslateTransform(Edge, Edge));
        for (int q = 1; q < 8; q++) dc.DrawLine(Line("#53565c", 0.6), new Point(0, Tall * q / 8), new Point(Inner, Tall * q / 8));
        Side(dc, d.Left, 0);
        Side(dc, d.Right, 2 * Lane);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, Inner, Tall)));
        foreach (RadarCar c in d.Cars) {
            // Seitenwechsel als kurze Bewegung statt als Sprung
            double lane = _lanes.TryGetValue(c.Index, out double old) ? old + (c.Lane - old) * slide : c.Lane;
            _lanes[c.Index] = lane;
            CarAt(dc, lane, c.Ahead + c.Speed * since, c.Color);
        }
        CarAt(dc, 1, 0, "#f0f0f0");
        dc.Pop();
        dc.Pop();
    }

    private static void Side(DrawingContext dc, string? color, double x)
    {
        if (color is null) return;
        string tint = Rgb.Mix(Palette.Parse("#4a4d53"), Palette.Parse(color), 0.4).ToString();
        dc.DrawRoundedRectangle(Fill(tint), null, new Rect(x + 3, 2, Lane - 6, Tall - 4), 5, 5);
    }

    private static void CarAt(DrawingContext dc, double lane, double ahead, string color)
    {
        double x = Lane * (lane + 0.5), y = Tall / 2 - ahead * PerMeter;
        dc.DrawRoundedRectangle(Fill(color), null, new Rect(x - CarWidth / 2, y - CarLength / 2, CarWidth, CarLength), CarWidth * 0.35, CarWidth * 0.35);
        const double glass = CarLength * 0.13;
        dc.DrawRoundedRectangle(Fill("#3a3d42"), null, new Rect(x - CarWidth * 0.28, y - CarLength * 0.12 - glass, CarWidth * 0.56, glass), glass / 2, glass / 2);
    }
}

/// <summary>Aktuelle Flagge als LED-Punktmatrix (Vorlage: FlagPanel)</summary>
public sealed class FlagPanel() : MovingPanel<FlagState>(W, H, 30, f => f.Around?.Flag)
{
    private const double W = 210, H = 140, Edge = 7;
    private const int Nx = 30, Ny = 19, Shades = 24;
    private const string Dark = "#18191c";

    protected override void Draw(DrawingContext dc, FlagState f)
    {
        Frame(dc, "#3a3d43", "#55595f", 5);
        const double px = (W - 2 * Edge) / Nx, py = (H - 2 * Edge) / Ny;
        const double radius = (px < py ? px : py) * 0.36;
        for (int y = 0; y < Ny; y++)
            for (int x = 0; x < Nx; x++)
            {
                string color = Led(f.Name, x, y) ?? "#4d5158";
                if (f.Waving && color != Dark)
                {
                    // Welle läuft durch die Fahne. Wenige Helligkeitsstufen, damit nicht ständig neue Farben entstehen.
                    double light = Math.Round((0.68 + 0.32 * Math.Sin(x * 0.45 - y * 0.2 - Now * 7)) * Shades) / Shades;
                    color = Rgb.Mix(new(0, 0, 0), Palette.Parse(color), light).ToString();
                }
                dc.DrawEllipse(Fill(color), null, new Point(Edge + (x + 0.5) * px, Edge + (y + 0.5) * py), radius, radius);
            }
    }

    private static string? Led(string name, int x, int y)
    {
        const string white = "#ffffff", yellow = "#ffd400", red = "#ff2a2a";
        double u = x / (Nx - 1.0), v = y / (Ny - 1.0);
        return name switch
        {
            "GREEN" => "#2ecc40",
            "YELLOW" or "CAUTION" => yellow,
            "RED" => red,
            "WHITE" => white,
            "CHECKERED" => (x / 4 + y / 4) % 2 == 0 ? white : Dark,
            "BLUE" => Math.Abs((x - Nx / 2.0) * Ny / Nx + (y - Ny / 2.0)) < 1.8 ? yellow : "#1f6fff",       // gelber Schrägstreifen
            "DEBRIS" => x / 3 % 2 == 1 ? red : yellow,
            "BLACK" => x is 0 or Nx - 1 || y is 0 or Ny - 1 ? white : Dark,
            "REPAIR" => Math.Pow(x - Nx / 2.0 + 0.5, 2) + Math.Pow(y - Ny / 2.0 + 0.5, 2) < Math.Pow(Ny * 0.32, 2) ? "#ff8c00" : Dark,
            "FURLED" => x / (double)Nx > y / (double)Ny ? white : Dark,         // Verwarnung schwarz/weiß
            "DSQ" => Math.Abs(u - v) < 0.07 || Math.Abs(u + v - 1) < 0.07 ? white : Dark,
            _ => null,
        };
    }
}

/// <summary>Was der Vorfall zum Zeichnen braucht: Warnung und Streckenform</summary>
public sealed record IncidentScene(Incident Incident, IReadOnlyList<MapPoint>? Shape);

/// <summary>Warnung vor einem Auto voraus, mit Streckenausschnitt (Vorlage: IncidentPanel)</summary>
public sealed class IncidentPanel() : MovingPanel<IncidentScene>(W, H, 60, f => f.Around is { Incident: { } i } a ? new(i, a.Track.Shape) : null)
{
    private const double W = 240, H = 210, Head = 30, MinSpan = 350;      // mindestens so viele Meter zeigen
    private static readonly double[] Weights = [1, 4, 7, 10, 7, 4, 1];

    private IReadOnlyList<MapPoint>? _shape;
    private Point[] _smooth = [];
    private bool _flip;

    public bool Flip { set { if (_flip != value) { _flip = value; _shape = null; InvalidateVisual(); } } }

    protected override void Draw(DrawingContext dc, IncidentScene d)
    {
        Incident i = d.Incident;
        string color = i.Status == "STOPPED" ? "#e5534b" : "#f5c518";
        var body = new Rect(0.75, 0.75, W - 1.5, H - 1.5);
        dc.DrawRoundedRectangle(Fill("#2b2d31"), Line("#141518", 1.5), body, 9, 9);
        dc.PushClip(new RectangleGeometry(Rect.Inflate(body, -0.75, -0.75), 8.5, 8.5));
        dc.DrawRectangle(Fill(color), null, new Rect(0, 0, W, Head));
        dc.Pop();
        dc.DrawLine(Line("#45484e", 1.2), new Point(8, H - 54), new Point(W - 8, H - 54));

        double right = W - 12;
        if (i.Class.Length > 0)
        {
            double w = TextWidth(i.Class, SansBold, 7);
            dc.DrawRoundedRectangle(Fill("#111111"), null, new Rect(W - 19 - w, Head / 2 - 6, w + 10, 13), 2, 2);
            Text(dc, i.Class, W - 14, Head / 2 + 0.5, SansBold, 7, color, Align.Right);
            right = W - 24 - w;
        }
        // Lange Namen kürzen, statt in das Klassenschild zu laufen
        string name = $"P{i.Place?.ToString(CultureInfo.InvariantCulture) ?? "–"} · #{i.Number} {i.Name}";
        while (name.Length > 8 && TextWidth(name, SansBold, 9) > right - 12) name = name.TrimEnd('…')[..^1].TrimEnd() + "…";
        Text(dc, name, 12, Head / 2, SansBold, 9, "#111111", Align.Left);

        Road(dc, d, color);

        const double low = H - 28;
        string meters = Formats.Fixed(i.Distance, 0);
        Text(dc, meters, 12, low, SansBold, 19, "#ffffff", Align.Left);
        Text(dc, "m", 15 + TextWidth(meters, SansBold, 19), low + 5, SansBold, 8, "#c9d1d9", Align.Left);
        Text(dc, i.Status, W - 12, low - 8, SansBold, 9, color, Align.Right);
        int seconds = (int)i.Duration;
        Text(dc, (i.Material.Length > 0 ? i.Material + " · " : "") + string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}"),
            W - 12, low + 8, SansBold, 7, "#9aa0a8", Align.Right);
    }

    private void Road(DrawingContext dc, IncidentScene d, string color)
    {
        Incident i = d.Incident;
        if (!ReferenceEquals(d.Shape, _shape) || (d.Shape is not null && _smooth.Length == 0)) Smooth(d.Shape);
        // Ohne Karte ein gerades Stück
        Point P(double share) => _smooth.Length > 0 ? OnCurve(share) : new(0, -(share - i.Mine + 0.5 - Math.Floor(share - i.Mine + 0.5) - 0.5) * i.TrackLength);

        double extra = Math.Max(0, MinSpan - i.Distance - 115);
        double back = (45 + extra * 0.4) / i.TrackLength, ahead = (70 + extra * 0.6) / i.TrackLength, span = i.His - i.Mine - Math.Floor(i.His - i.Mine);
        Point me = P(i.Mine), him = P(i.His);
        // So drehen, dass das andere Auto oben ist
        double angle = (him - me).Length > 1e-9 ? Math.Atan2(him.X - me.X, -(him.Y - me.Y)) : 0;
        (double sin, double cos) = Math.SinCos(-angle);
        Point Turn(Point q) => new((q.X - me.X) * cos - (q.Y - me.Y) * sin, (q.X - me.X) * sin + (q.Y - me.Y) * cos);

        const int n = 120;
        Point[] line = [.. Enumerable.Range(0, n + 1).Select(q => Turn(P(i.Mine - back + (span + back + ahead) * q / n)))];
        double x0 = line.Min(q => q.X), x1 = line.Max(q => q.X), y0 = line.Min(q => q.Y), y1 = line.Max(q => q.Y);
        const double pad = 16, left = 10, top = Head + 8, width = W - 20, height = H - 60 - top;
        double zoom = Math.Min((width - 2 * pad) / Math.Max(x1 - x0, 1e-9), (height - 2 * pad) / Math.Max(y1 - y0, 1e-9));
        Point Screen(Point q) => new(left + width / 2 + (q.X - (x0 + x1) / 2) * zoom, top + height / 2 + (q.Y - (y0 + y1) / 2) * zoom);

        StreamGeometry road = Path([.. line.Select(Screen)]);
        dc.DrawGeometry(null, RoundLine("#ebebeb", 18), road);
        dc.DrawGeometry(null, RoundLine("#111111", 12), road);

        Point at = Screen(Turn(him)), mine = Screen(Turn(me));
        double r = 12 + 1.5 * Math.Sin(Now * 6);
        for (int q = 0; q < 8; q++)         // drehender Strichkreis
        {
            double from = (q * 45 + Now * 110) % 360 * Math.PI / 180, to = from + 24 * Math.PI / 180;
            Point On(double a) => new(at.X + r * Math.Cos(a), at.Y + r * Math.Sin(a));
            dc.DrawGeometry(null, Line(color, 2.2), Path([On(from), On((from + to) / 2), On(to)]));
        }
        dc.DrawEllipse(Fill(color), null, at, 6.5, 6.5);
        dc.DrawEllipse(Fill("#ffffff"), null, mine, 5.5, 5.5);
        // Beschriftung dorthin, wo sie nicht auf der Straße liegt, am liebsten rechts
        Point[] shown = [.. line.Select(Screen)];
        double Room(double x) => shown.Min(q => (q - new Point(mine.X + x, mine.Y)).Length);
        double[] spots = [23, -23, 34, -34];
        int spot = Array.FindIndex(spots, x => Room(x) >= 19);
        Text(dc, "YOU", mine.X + (spot < 0 ? spots.MaxBy(Room) : spots[spot]), mine.Y, SansBold, 6, "#c9d1d9");
    }

    /// <summary>Messpunkte einmal glätten, damit der vergrößerte Ausschnitt nicht zittert</summary>
    private void Smooth(IReadOnlyList<MapPoint>? shape)
    {
        _shape = shape;
        if (shape is null) { _smooth = []; return; }
        int n = shape.Count;
        double total = Weights.Sum();
        _smooth = [.. Enumerable.Range(0, n).Select(j =>
        {
            double x = 0, y = 0;
            for (int o = 0; o < Weights.Length; o++)
            {
                MapPoint p = shape[(j + o - 3 + n) % n];
                (x, y) = (x + p.X * Weights[o], y + p.Y * Weights[o]);
            }
            return new Point((_flip ? -x : x) / total, -y / total);
        })];
    }

    /// <summary>Glatte Kurve durch die Punkte (Catmull-Rom)</summary>
    private Point OnCurve(double share)
    {
        int n = _smooth.Length;
        double f = (share - Math.Floor(share)) * n;
        int i = (int)f;
        double t = f - i;
        Point a = _smooth[(i - 1 + n) % n], b = _smooth[i % n], c = _smooth[(i + 1) % n], d = _smooth[(i + 2) % n];
        double Mix(double p0, double p1, double p2, double p3) =>
            0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t * t * t);
        return new(Mix(a.X, b.X, c.X, d.X), Mix(a.Y, b.Y, c.Y, d.Y));
    }
}
