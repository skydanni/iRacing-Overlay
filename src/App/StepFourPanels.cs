using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Inhalt, der nur neu gezeichnet wird, wenn die Tabellen neu berechnet wurden</summary>
public readonly record struct TableView<T>(T? Data, string Extra = "", GripView Grip = default) where T : class;

/// <summary>Gemeinsames von Standings und Relative</summary>
public abstract class TablePanel<T>(double width, double height, Func<CarFrame, TableView<T>> build)
    : ViewPanel<TableView<T>>(width, height, build) where T : class
{
    protected void Back(DrawingContext dc) => Box(dc, 0.75, 0.75, BaseWidth - 0.75, BaseHeight - 0.75, 9.25, "#1b1e24", "#3a3f48", 1.5);

    protected static void Box(DrawingContext dc, double x0, double y0, double x1, double y1, double radius, string? fill, string? border = null, double width = 1) =>
        dc.DrawRoundedRectangle(fill is null ? null : Fill(fill), border is null ? null : Line(border, width), new Rect(x0, y0, x1 - x0, y1 - y0), radius, radius);

    /// <summary>Oval: links Safety Rating auf Lizenzfarbe, rechts iRating weiß auf Schwarz, Rand in Lizenzfarbe (Vorlage: lic_pill)</summary>
    protected void LicensePill(DrawingContext dc, License license, double x0, double split, double x1, double y, double half, double border)
    {
        var shape = new RectangleGeometry(new Rect(x0, y - half, x1 - x0, 2 * half), half, half);
        dc.PushClip(shape);
        dc.DrawRectangle(Fill(license.Color), null, new Rect(x0, y - half, split - x0, 2 * half));
        dc.DrawRectangle(Fill("#000000"), null, new Rect(split, y - half, x1 - split, 2 * half));
        dc.Pop();
        dc.DrawRoundedRectangle(null, Line(license.Color, border), new Rect(x0 + border / 2, y - half + border / 2, x1 - x0 - border, 2 * half - border), half - border / 2, half - border / 2);
        Text(dc, license.Text.Length > 0 ? license.Text : "–", (x0 + split) / 2 + 1, y, Mono, 7.5, Palette.TextOn(license.Color));
        Text(dc, license.Rating.ToString(CultureInfo.InvariantCulture), (split + x1) / 2 - 1, y, Mono, 7.5, "#ffffff");
    }

    /// <summary>Roter Ring D = trocken, blauer Ring W = Regen</summary>
    protected void Tyre(DrawingContext dc, double x, double y, double radius, bool wet, double points, double width)
    {
        dc.DrawEllipse(null, Line(wet ? "#539bf5" : "#e5534b", width), new Point(x, y), radius - width / 2, radius - width / 2);
        Text(dc, wet ? "W" : "D", x, y, SansBold, points, "#e6edf3");
    }

    protected static string ClassTint(string color, double strength) => Rgb.Mix(new(27, 30, 36), Palette.Parse(color), strength).ToString();
}

/// <summary>Rangliste (Vorlage: StandingsPanel)</summary>
public sealed class StandingsPanel() : TablePanel<Standings>(W * Zoom, 160 * Zoom, f => new(f.Tables?.Standings))
{
    private const double W = 516, Zoom = 1.13, RowHeight = 18, ClassHeight = 20, Top = 34;

    protected override void Fit(TableView<Standings> v)
    {
        int rows = 1, heads = 0;
        if (v.Data is { } s)
            (rows, heads) = (s.Classes.Sum(c => c.Visible(s.Multiclass).Count), s.Multiclass ? s.Classes.Count : 0);
        Resize(W * Zoom, (Top + 14 + rows * RowHeight + heads * ClassHeight + 8) * Zoom);
    }

    protected override void Draw(DrawingContext dc, TableView<Standings> v)
    {
        Back(dc);
        dc.PushTransform(new ScaleTransform(Zoom, Zoom));
        if (v.Data is { } s) Content(dc, s);
        else Text(dc, "STANDINGS · keine Daten", W / 2, 37, SansBold, 9, "#8b949e");
        dc.Pop();
    }

    private void Content(DrawingContext dc, Standings s)
    {
        const double head = 17;
        Box(dc, 8, head - 8, 11, head + 8, 1.5, "#e5534b");
        Text(dc, s.Session, 16, head, SansBold, 12, "#ffffff", Align.Left);
        Text(dc, Labels.Clock(s.Remain), W - 10, head, Mono, 12, "#ffffff", Align.Right);
        dc.DrawLine(Line("#30363d", 1.2), new Point(6, Top - 4), new Point(W - 6, Top - 4));
        Text(dc, "REIFEN", 266, Top + 4, SansBold, 7, "#8b949e", Align.Left);
        foreach ((string text, double x) in new[] { ("GAP", 332.0), ("BESTE", 390), ("LETZTE", 448), ("BOX", 510) })
            Text(dc, text, x, Top + 4, SansBold, 7, "#8b949e", Align.Right);

        if (!s.Multiclass && s.Classes.Count > 0)
            ClassInfo(dc, s, s.Classes[0], head, 16 + TextWidth(s.Session, SansBold, 12) + 12, W - 70);

        double y = Top + 12;
        foreach (ClassTable c in s.Classes)
        {
            if (s.Multiclass)
            {
                double mid = y + ClassHeight / 2;
                Box(dc, 8, mid - 6, 14, mid + 6, 1.5, c.Color);
                Text(dc, c.Name, 20, mid, SansBold, 10, "#ffffff", Align.Left);
                ClassInfo(dc, s, c, mid, Math.Max(86, 20 + TextWidth(c.Name, SansBold, 10) + 10), W - 10);
                y += ClassHeight;
            }
            foreach (StandingsRow? r in c.Visible(s.Multiclass))
            {
                if (r is null) Text(dc, "···", 15, y + RowHeight / 2, Mono, 10, "#8b949e");
                else Row(dc, s, c, r, y);
                y += RowHeight;
            }
            if (s.Multiclass) dc.DrawLine(Line("#30363d", 1.2), new Point(6, y + 1), new Point(W - 6, y + 1));
        }
    }

    private void ClassInfo(DrawingContext dc, Standings s, ClassTable c, double y, double left, double right)
    {
        People(dc, left, y);
        Text(dc, $"{c.Rows.Count} · SoF {Labels.Sof(c.Sof)}", left + 17, y, SansBold, 9, "#c9d1d9", Align.Left);
        if (!s.IsRace) return;
        Text(dc, $"{c.Lap}/{(c.Laps is { } n ? (c.Estimated ? "~" : "") + n : "–")}", right, y, Mono, 10, "#ffffff", Align.Right);
        Text(dc, "LAP", right - 52, y, SansBold, 8, "#8b949e", Align.Right);
    }

    /// <summary>Zwei Personen, selbst gezeichnet: Das Schriftzeichen sieht je nach Windows anders aus.</summary>
    private static void People(DrawingContext dc, double x, double y)
    {
        Brush b = Fill("#c9d1d9");
        foreach (double cx in new[] { x + 4, x + 10 })
        {
            dc.DrawEllipse(b, null, new Point(cx, y - 2.6), 2, 2);
            dc.PushClip(new RectangleGeometry(new Rect(cx - 3, y, 6, 4)));
            dc.DrawEllipse(b, null, new Point(cx, y + 4), 2.7, 3.6);
            dc.Pop();
        }
    }

    private void Row(DrawingContext dc, Standings s, ClassTable c, StandingsRow r, double top)
    {
        double y = top + RowHeight / 2;
        if (r.Me) Box(dc, 5, top + 1, W - 5, top + RowHeight - 1, 5, "#2d333b", "#8b949e");
        Box(dc, 6, top + 2, 24, top + RowHeight - 2, 4, ClassTint(c.Color, 0.55));
        Text(dc, r.Position.ToString(CultureInfo.InvariantCulture), 15, y, Mono, 9, "#ffffff");
        if (r.Gain is { } gain and not 0) Text(dc, Signed(gain), 33, y, Mono, 8, gain > 0 ? "#3fb950" : "#e5534b");

        (string key, string shortMake) = CarMake.Of(r.Car);
        if (Logos.Get(key) is { } logo)
        {
            double fit = Math.Min(20 / logo.Width, 14 / logo.Height), w = logo.Width * fit, h = logo.Height * fit;
            dc.DrawImage(logo, new Rect(50 - w / 2, y - h / 2, w, h));
        }
        else
        {
            Box(dc, 41, top + 3, 59, top + RowHeight - 3, 3, "#2d333b");
            Text(dc, shortMake, 50, y, SansBold, 6, "#c9d1d9");
        }
        Text(dc, r.Number, 62, y, Mono, 8, "#8b949e", Align.Left);
        Text(dc, Labels.ShortName(r.Name), 80, y, SansBold, 9, r.Me ? "#ffd33d" : "#ffffff", Align.Left);
        LicensePill(dc, r.License, 158, 201, 234, y, 7.5, 1.6);
        if (r.RatingChange is { } change) Text(dc, change == 0 ? "+0" : Signed(change), 250, y, Mono, 8, change > 0 ? "#3fb950" : change < 0 ? "#e5534b" : "#8b949e");
        Tyre(dc, 271.5, y, 5.5, r.WetTyres, 6, 1.6);
        if (r.TyreLaps is { } laps) Text(dc, laps.ToString(CultureInfo.InvariantCulture), 281, y, Mono, 8, "#c9d1d9", Align.Left);
        Text(dc, r.GapText, 332, y, Mono, 9, "#ffffff", Align.Right);
        if (r.Best is { } best && best == s.Fastest) Box(dc, 338, y - 7.5, 393, y + 7.5, 4, "#e0379b");
        Text(dc, Formats.Time(r.Best), 390, y, Mono, 8, "#ffffff", Align.Right);
        Text(dc, Formats.Time(r.Last), 448, y, Mono, 8, "#c9d1d9", Align.Right);
        if (r.Status.Length > 0)
        {
            Box(dc, 457, y - 5.5, 477, y + 5.5, 3, r.Status == "PIT" ? "#d4a72c" : "#e5534b");
            Text(dc, r.Status, 467, y, SansBold, 6, "#1b1e24");
        }
        if (r.Stand is > 0 and var stand) Text(dc, Formats.Fixed(stand, 1), 510, y, Mono, 8, "#d4a72c", Align.Right);
    }

    private static string Signed(int v) => v.ToString("+0;-0;0", CultureInfo.InvariantCulture);
}

/// <summary>Eigene Herstellerlogos des Nutzers, z. B. "bmw.png". Mitgeliefert werden keine.</summary>
internal static class Logos
{
    private static readonly Dictionary<string, BitmapSource?> Cache = [];

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "iRacing Overlay", "logos");

    public static BitmapSource? Get(string make)
    {
        if (Cache.TryGetValue(make, out BitmapSource? known)) return known;
        BitmapSource? image = null;
        if (make.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            foreach (string file in new[] { ".png", ".gif" }.Select(e => Path.Combine(Folder, make + e)).Where(File.Exists))
            {
                try
                {
                    var b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.DecodePixelHeight = 64;
                    b.UriSource = new Uri(file);
                    b.EndInit();
                    b.Freeze();
                    image = b;
                    break;
                }
                catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FileFormatException) { }
            }
        return Cache[make] = image;
    }
}

/// <summary>Drei Autos vor und drei hinter dem Fahrer (Vorlage: RelativePanel), darunter der Grip</summary>
public sealed class RelativePanel() : TablePanel<Relative>(W, 192 + Foot,
    f => f.Tables is { } t ? new(t.Relative, WeatherView.Header(t.Weather), GripView.From(t.Weather)) : default)
{
    private const double W = 440, RowHeight = 22, Top = 30, Foot = 20;

    protected override void Fit(TableView<Relative> v) => Resize(W, Top + Math.Max(1, v.Data?.Rows.Count ?? 0) * RowHeight + 8 + Foot);

    protected override void Draw(DrawingContext dc, TableView<Relative> v)
    {
        Back(dc);
        const double head = 15;
        Box(dc, 8, head - 6, 11, head + 6, 1.5, "#e5534b");
        Text(dc, "RELATIVE", 16, head, SansBold, 8, "#ffffff", Align.Left);
        Text(dc, v.Extra ?? "", W - 10, head, SansBold, 8, "#c9d1d9", Align.Right);
        if (v.Grip.Name is not null)
        {
            double foot = BaseHeight - 14;
            dc.DrawLine(Line("#3a3f48"), new Point(8, foot - 11), new Point(W - 8, foot - 11));
            Text(dc, "GUMMI", 10, foot, SansBold, 7, "#8b949e", Align.Left);
            GripPanel.Steps(dc, v.Grip, 50, foot, 11, 3);
            Text(dc, v.Grip.Name, 182, foot, SansBold, 8, v.Grip.Color, Align.Left);
            Text(dc, v.Grip.State, W - 10, foot, SansBold, 8, v.Grip.StateColor, Align.Right);
        }
        if (v.Data is not { Rows.Count: > 0 } data)
        {
            Text(dc, "keine Daten", W / 2, Top + 11, SansBold, 9, "#8b949e");
            return;
        }
        double y = Top;
        foreach (RelativeRow r in data.Rows)
        {
            Row(dc, data, r, y);
            y += RowHeight;
        }
    }

    private void Row(DrawingContext dc, Relative data, RelativeRow r, double top)
    {
        double y = top + RowHeight / 2;
        bool dim = !r.Me && r.Badge == "PIT";
        if (r.Me) Box(dc, 5, top + 1, W - 5, top + RowHeight - 1, 5, "#3a3f48", "#8b949e");
        Box(dc, 8, top + 3, 34, top + RowHeight - 3, 4, data.Multiclass ? ClassTint(r.ClassColor, 0.5) : "#2d333b");
        Text(dc, r.Position?.ToString(CultureInfo.InvariantCulture) ?? "–", 21, y, Mono, 9, "#ffffff");
        Text(dc, "#" + r.Number, 42, y, Mono, 8, "#8b949e", Align.Left);

        int laps = data.IsRace ? r.Laps : 0;        // rot = überrundet dich, blau = von dir überrundet
        string name = dim ? "#8b949e" : r.Me ? "#ffd33d" : laps > 0 ? "#ff7b72" : laps < 0 ? "#79c0ff" : "#ffffff";
        Text(dc, Labels.ShortName(r.Name, 18), 84, y, SansBold, 9, name, Align.Left);

        // etwas weiter links als in der Vorlage, dort stieß das Schild an das Lizenz-Oval
        if (r.Flag is { } flag)
        {
            (string back, string front) = flag switch
            {
                "REPAIR" => ("#ff8c00", "#000000"), "WARN" => ("#ffffff", "#000000"), "BLUE" => ("#2f6fed", "#ffffff"), _ => ("#000000", "#ffffff"),
            };
            Box(dc, 216, y - 7, 270, y + 7, 4, back, "#e5534b");
            dc.DrawLine(Line(front, 1.2), new Point(221, y - 4), new Point(221, y + 4.5));
            dc.DrawRectangle(Fill(front), null, new Rect(221, y - 4, 6, 4.5));
            Text(dc, flag, 248, y, SansBold, 6, front);
        }
        else if (r.Badge.Length > 0)
        {
            Box(dc, 227, y - 7, 259, y + 7, 4, r.Badge == "OUT" ? "#e6edf3" : "#d4a72c");
            Text(dc, r.Badge, 243, y, SansBold, 6, "#1b1e24");
        }
        LicensePill(dc, r.License, 276, 320, 354, y, 8, 1.8);
        Tyre(dc, 368, y, 7, r.WetTyres, 5, 2);
        Text(dc, r.GapText, W - 10, y, Mono, 9, dim ? "#8b949e" : "#ffffff", Align.Right);
    }
}

/// <summary>Streckenzustand und Vorhersage in einer Zeile (Vorlage: WeatherPanel).
/// Senkrechter Balken statt Schrägstrich, wie bei Lap Times von Daniel gewünscht.</summary>
public sealed class WeatherPanel() : ViewPanel<WeatherView>(300, H, f => WeatherView.From(f.Tables?.Weather ?? new()))
{
    private const double H = 30, Y = H / 2, Left = 20;

    protected override void Fit(WeatherView v) => Resize(Math.Max(300, Forecast(v) + TextWidth(v.Forecast, SansBold, 9) + 12), H);

    private double Forecast(WeatherView v) => Left + TextWidth(v.State, SansBold, 10) + 20;

    protected override void Draw(DrawingContext dc, WeatherView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 4);
        Bar(dc, v.StateColor, 11, Y - 7, 14, Y + 7);
        Text(dc, v.State, Left, Y, SansBold, 10, "#ffffff", Align.Left);
        double x = Forecast(v);
        dc.DrawLine(Line("#57606a"), new Point(x - 10, Y - 8), new Point(x - 10, Y + 8));
        Text(dc, v.Forecast, x, Y, SansBold, 9, v.ForecastColor, Align.Left);
    }
}

/// <summary>Gummi und Nässe als Balken, dazu die Streckentemperatur</summary>
public sealed class GripPanel() : ViewPanel<GripView>(W, H, f => GripView.From(f.Tables?.Weather ?? new()))
{
    private const double W = 326, H = 72, Bars = 66;

    /// <summary>Neun Felder, gefüllt bis zur gemeldeten Stufe</summary>
    internal static void Steps(DrawingContext dc, GripView v, double x, double y, double width, double half) =>
        Steps(dc, GripView.Reported.Length, v.Level, v.Color, x, y, width, half);

    private static void Steps(DrawingContext dc, int count, int filled, string color, double x, double y, double width, double half)
    {
        for (int i = 0; i < count; i++)
            dc.DrawRoundedRectangle(Fill(i < filled ? color : "#3a3f48"), null, new Rect(x + i * (width + 3), y - half, width, 2 * half), 1.5, 1.5);
    }

    protected override void Draw(DrawingContext dc, GripView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 4);
        Text(dc, "GUMMI", 12, 16, SansBold, 7.5, "#ffffff", Align.Left);
        Steps(dc, v, Bars, 16, 14, 4.5);
        Text(dc, v.Name, W - 12, 16, SansBold, 9, v.Color, Align.Right);

        const double width = 22.5;      // sechs Felder, so breit wie die neun darüber
        Text(dc, "NÄSSE", 12, 37, SansBold, 7.5, "#ffffff", Align.Left);
        Steps(dc, GripView.WetSteps, v.Wet, v.StateColor, Bars, 37, width, 4.5);
        double line = Bars + GripView.RainTyres * (width + 3) - 1.5;
        dc.DrawLine(Line("#ffd33d", 2), new Point(line, 29), new Point(line, 45));
        Text(dc, v.State, W - 12, 37, SansBold, 9, v.StateColor, Align.Right);

        Text(dc, "Gummi beim Start", 12, 58, Sans, 8, "#8b949e", Align.Left);
        Text(dc, v.Track, W - 12, 58, SansBold, 8, "#c9d1d9", Align.Right);
    }
}

/// <summary>Uhrzeit, Restzeit, Session, SoF und Incidents (Vorlage: InfoPanel), ohne den roten Punkt der Vorlage</summary>
public sealed class InfoPanel() : ViewPanel<InfoView>(400, H, f => f.Tables is { } t ? InfoView.From(t.Info, DateTime.Now) : default)
{
    private const double H = 30, Y = H / 2, Icon = 15;
    private static readonly Typeface Italic = new(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal);

    // Ziffern sind gleich breit: Die Breite springt nicht mit jeder Sekunde.
    protected override void Fit(InfoView v) => Resize(Lay(null, v), H);

    protected override void Draw(DrawingContext dc, InfoView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 4);
        Lay(dc, v);
    }

    /// <summary>Alles nebeneinander setzen. Ohne Zeichenfläche wird nur gemessen.</summary>
    private double Lay(DrawingContext? dc, InfoView v)
    {
        if (v.Clock is null) return 400;
        double x = 12;
        void Put(string text, Typeface face, double points, string color, double gap)
        {
            if (dc is not null) Text(dc, text, x, Y, face, points, color, Align.Left);
            x += TextWidth(text, face, points) + gap;
        }
        void Divide()
        {
            dc?.DrawLine(Line("#3a3f48"), new Point(x, Y - 8), new Point(x, Y + 8));
            x += 10;
        }
        Pen grey = Line("#8b949e", 1.3);
        dc?.DrawEllipse(null, grey, new Point(x + 5, Y), 5, 5);
        dc?.DrawGeometry(null, grey, Hands(x + 5, Y));
        x += Icon;
        Put(v.Clock, SansBold, 10, "#ffffff", 10);
        Divide();
        dc?.DrawEllipse(null, grey, new Point(x + 5, Y + 1), 4.5, 4.5);
        dc?.DrawLine(grey, new Point(x + 5, Y + 1), new Point(x + 7, Y - 1));
        dc?.DrawLine(grey, new Point(x + 5, Y - 3.5), new Point(x + 5, Y - 6));
        dc?.DrawLine(grey, new Point(x + 3, Y - 6), new Point(x + 7, Y - 6));
        x += Icon;
        Put(v.Remain, SansBold, 10, "#ffffff", 10);
        Divide();
        Put(v.Session, Italic, 12, "#ffffff", 12);
        Divide();
        Put("SoF", SansBold, 9, "#8b949e", 4);
        Put(v.Sof, SansBold, 10, "#ffffff", 10);
        Divide();
        dc?.DrawGeometry(Fill("#8b949e"), null, Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{x + 6},{Y - 5} L{x + 12},{Y + 5} L{x},{Y + 5} Z")));
        dc?.DrawLine(Line("#1b1e24", 1.3), new Point(x + 6, Y - 1.8), new Point(x + 6, Y + 1.6));
        dc?.DrawLine(Line("#1b1e24", 1.3), new Point(x + 6, Y + 2.6), new Point(x + 6, Y + 3.9));
        x += Icon + 1;
        Put(v.Incidents, SansBold, 10, v.IncidentColor, 14);
        return x;
    }

    private static Geometry Hands(double x, double y) =>
        Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{x},{y - 3} L{x},{y} L{x + 2.2},{y + 1.2}"));
}

/// <summary>Geladenes Setup, nur in Box oder Garage sichtbar (Vorlage: SetupPanel)</summary>
public sealed class SetupPanel() : ViewPanel<SetupView>(W, H, f => f.Tables is { } t ? SetupView.From(t.Info) : new("–", "", "#8b949e"))
{
    private const double W = 180, H = 50;

    protected override void Fit(SetupView v) => Resize(Math.Max(W, 24 + TextWidth(v.Name, SansBold, 11)), H);

    protected override void Draw(DrawingContext dc, SetupView v)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 5);
        Text(dc, "SETUP", 12, 15, SansBold, 7, "#8b949e", Align.Left);
        if (v.State.Length > 0) Text(dc, "· " + v.State, 12 + TextWidth("SETUP", SansBold, 7) + 4, 15, SansBold, 7, v.Color, Align.Left);
        Text(dc, v.Name, 12, 34, SansBold, 11, "#ffffff", Align.Left);
    }
}