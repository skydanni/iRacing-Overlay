namespace IRacingOverlay.Core;

/// <summary>Alles, was die Tabellen und Infozeilen zeigen. Wird viermal pro Sekunde neu berechnet.</summary>
public sealed record Tables(Standings? Standings, Relative Relative, Weather Weather, SessionInfo Info);

/// <summary>Rangliste nach Klassen (Vorlage: Source.standings)</summary>
/// <param name="Remain">Restzeit in Sekunden</param>
public sealed class Standings(string session, double? remain, bool isRace, IReadOnlyList<ClassTable> classes)
{
    public string Session => session;
    public double? Remain => remain;
    public bool IsRace => isRace;
    public IReadOnlyList<ClassTable> Classes => classes;
    public bool Multiclass => classes.Count > 1;

    /// <summary>Absolut schnellste Runde der Session, alle Fahrer und Klassen</summary>
    public double? Fastest { get; } = classes.SelectMany(c => c.Rows).Where(r => r.Best is > 0).Min(r => r.Best);
}

/// <param name="Lap">laufende Runde des Führenden</param>
/// <param name="Laps">Renndistanz, null = unbekannt</param>
public sealed record ClassTable(string Name, string Color, double? Sof, int Lap, int? Laps, bool Estimated, IReadOnlyList<StandingsRow> Rows)
{
    /// <summary>Welche Zeilen gezeigt werden: Spitze und das Umfeld des Fahrers. null = ausgelassene Plätze (Vorlage: pick)</summary>
    public IReadOnlyList<StandingsRow?> Visible(bool multiclass)
    {
        if (!multiclass && Rows.Count <= 12) return Rows;
        int me = Rows.ToList().FindIndex(r => r.Me), span = multiclass ? 1 : 3;
        int top = me < 0 && !multiclass ? 10 : 3;
        var shown = new List<StandingsRow?>();
        int last = -1;
        for (int i = 0; i < Rows.Count; i++)
        {
            if (i >= top && (me < 0 || Math.Abs(i - me) > span)) continue;
            if (i > last + 1) shown.Add(null);
            shown.Add(Rows[i]);
            last = i;
        }
        return shown;
    }
}

public sealed record StandingsRow
{
    public int Index { get; init; }
    public int Position { get; init; }
    /// <summary>Gewonnene Plätze seit dem Start, nur im Rennen</summary>
    public int? Gain { get; init; }
    public string Car { get; init; } = "";
    public string Number { get; init; } = "";
    public string Name { get; init; } = "";
    public License License { get; init; } = License.None;
    /// <summary>Voraussichtliche Änderung des iRatings, nur im Rennen</summary>
    public int? RatingChange { get; init; }
    public bool WetTyres { get; init; }
    /// <summary>Runden seit dem letzten Boxenstopp</summary>
    public int? TyreLaps { get; init; }
    /// <summary>Abstand zum Klassenführenden in Sekunden</summary>
    public double? Gap { get; init; }
    /// <summary>Rückstand in ganzen Runden</summary>
    public int LapsDown { get; init; }
    public double? Best { get; init; }
    public double? Last { get; init; }
    /// <summary>PIT, TOW oder leer</summary>
    public string Status { get; init; } = "";
    /// <summary>Standzeit beim letzten Boxenstopp in Sekunden</summary>
    public double? Stand { get; init; }
    public bool Me { get; init; }

    public string GapText => LapsDown > 0 ? $"+{LapsDown}L" : Gap switch { null => "–", 0 => "—", { } g => Formats.Fixed(g, 1) };
}

/// <summary>Lizenzklasse mit Safety Rating, Farbe und iRating</summary>
public sealed record License(string Text, string Color, int Rating)
{
    public const string Unknown = "#57606a";
    public static readonly License None = new("", Unknown, 0);
}

/// <summary>Die Autos um den Fahrer herum auf der Strecke, weit vorn zuerst (Vorlage: Source.relative)</summary>
public sealed class Relative(bool isRace, bool multiclass, IReadOnlyList<RelativeRow> rows)
{
    public bool IsRace => isRace;
    public bool Multiclass => multiclass;
    public IReadOnlyList<RelativeRow> Rows => rows;
}

public sealed record RelativeRow
{
    public int? Position { get; init; }
    public string Number { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>PIT, OUT oder leer</summary>
    public string Badge { get; init; } = "";
    /// <summary>DSQ, BLACK, REPAIR, WARN, BLUE oder null</summary>
    public string? Flag { get; init; }
    public License License { get; init; } = License.None;
    public bool WetTyres { get; init; }
    /// <summary>Sekunden, + = vor dem Fahrer</summary>
    public double? Gap { get; init; }
    /// <summary>+1 = eine Runde vor dem Fahrer</summary>
    public int Laps { get; init; }
    public bool Me { get; init; }
    public string ClassColor { get; init; } = Palette.Grey;

    public string GapText => Gap is { } g ? (g < 0 ? "" : "+") + Formats.Fixed(g, 1) : "—";
}

/// <param name="Wetness">0 = unbekannt, 1 = trocken bis 7 = extrem nass</param>
public sealed record Weather(int Wetness = 0, double? Rain = null, double? RainChance = null, double? Air = null, double? Track = null, double? Humidity = null)
{
    /// <summary>Gummi auf der Strecke, 1 (sauber) bis 9 (maximal), null = unbekannt. iRacing nennt nur den Stand beim Start der Session.</summary>
    public int? Rubber { get; init; }
}

/// <summary>Werte der Infoleiste und das geladene Setup (Vorlage: Source.info)</summary>
public sealed record SessionInfo(string Session, double? Remain, double? Sof, int? Incidents, int? IncidentLimit, string Setup, bool SetupModified, bool InBox);

public static class Palette
{
    public const string Grey = "#8b949e";

    /// <summary>Farbe aus den Session-Daten, z. B. 0xffda59</summary>
    public static string From(string? text, string fallback = Grey)
    {
        text = text?.Trim() ?? "";
        bool hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return long.TryParse(hex ? text[2..] : text, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out long v) ? $"#{v & 0xFFFFFF:x6}" : fallback;
    }

    public static Rgb Parse(string hex) =>
        hex.Length == 7 && int.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int v)
            ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v) : new(90, 90, 90);

    /// <summary>Gut lesbare Schriftfarbe auf einer Hintergrundfarbe (Vorlage: text_on)</summary>
    public static string TextOn(string background)
    {
        static double Linear(byte b) => b / 255.0 is var c && c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        Rgb x = Parse(background);
        return 0.2126 * Linear(x.R) + 0.7152 * Linear(x.G) + 0.0722 * Linear(x.B) > 0.28 ? "#111111" : "#ffffff";
    }
}

/// <summary>Hersteller zu einem Autonamen: Dateiname des Logos und Kürzel (Vorlage: make_of)</summary>
public static class CarMake
{
    private static readonly (string Key, string Short)[] Known =
    [
        ("lamborghini", "LAM"), ("bmw", "BMW"), ("porsche", "POR"), ("ferrari", "FER"), ("mercedes", "MER"), ("mclaren", "MCL"),
        ("aston", "AST"), ("ford", "FOR"), ("chevrolet", "CHE"), ("corvette", "CHE"), ("acura", "ACU"), ("audi", "AUD"),
        ("cadillac", "CAD"), ("toyota", "TOY"), ("dallara", "DAL"), ("oreca", "ORE"), ("hyundai", "HYU"), ("honda", "HON"),
        ("mazda", "MAZ"), ("lexus", "LEX"), ("nissan", "NIS"),
    ];

    public static (string Key, string Short) Of(string car)
    {
        string name = car.ToLowerInvariant();
        foreach (var make in Known)
            if (name.Contains(make.Key, StringComparison.Ordinal)) return make;
        string first = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "?";
        return (first, first[..Math.Min(3, first.Length)].ToUpperInvariant());
    }
}