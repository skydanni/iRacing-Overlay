namespace IRacingOverlay.Core;

/// <summary>Restzeit als Uhr (Vorlage: fmt_clock) und gekürzte Namen (Vorlage: short_name)</summary>
public static class Labels
{
    public static string Clock(double? seconds)
    {
        if (seconds is not (>= 0 and <= 1e6)) return "–:––";
        int t = (int)seconds.Value;
        return t >= 3600 ? $"{t / 3600}:{t / 60 % 60:00}:{t % 60:00}" : $"{t / 60}:{t % 60:00}";
    }

    public static string ShortName(string name, int length = 11)
    {
        string[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (name.Length > length && parts.Length > 1) name = $"{parts[0][0]}. {parts[^1]}";
        return name.Length <= length ? name : name[..(length - 1)] + "…";
    }

    public static string Sof(double? sof) => sof is > 0 ? Formats.Fixed(sof.Value / 1000, 1) + "k" : "–";
}

/// <summary>Inhalt der Anzeige "Wetter" (Vorlage: WeatherPanel)</summary>
public readonly record struct WeatherView(string State, string StateColor, string Forecast, string ForecastColor)
{
    public static WeatherView From(Weather w)
    {
        (string state, string color) = w.Wetness switch
        {
            1 or 2 => ("TROCKEN", "#e6edf3"),
            3 or 4 => ("FEUCHT", "#9ecbff"),
            5 => ("NASS", "#539bf5"),
            6 => ("SEHR NASS", "#539bf5"),
            7 => ("EXTREM NASS", "#539bf5"),
            _ => ("–", "#8b949e"),
        };
        (string text, string textColor) = w switch
        {
            { Rain: > 0.02 } => ("ES REGNET", "#539bf5"),
            { Wetness: >= 3 } => ("STRECKE TROCKNET AB", "#9ecbff"),
            { RainChance: null } => ("VORHERSAGE UNBEKANNT", "#8b949e"),
            { RainChance: <= 0 } => ("TROCKEN BIS ZUM ENDE", "#c9d1d9"),
            _ => ($"REGEN MÖGLICH ({Formats.Fixed(w.RainChance.Value * 100, 0)} %)", "#ffd33d"),
        };
        return new(state, color, text, textColor);
    }

    /// <summary>Kopfzeile im Relative</summary>
    public static string Header(Weather w)
    {
        var parts = new List<string>();
        if (w.Air is { } air) parts.Add($"Luft {Formats.Fixed(air, 0)}°");
        if (w.Track is { } track) parts.Add($"Strecke {Formats.Fixed(track, 0)}°");
        if (w.Humidity is { } humidity) parts.Add($"Feuchte {Formats.Fixed(humidity * 100, 0)} %");
        if (w.RainChance is { } rain) parts.Add($"Regen {Formats.Fixed(rain * 100, 0)} %");
        return string.Join("   ", parts);
    }
}

/// <summary>Inhalt der Anzeige "Grip" und der Fußzeile im Relative: nur, was iRacing wirklich meldet, keine geschätzte Prozentzahl</summary>
/// <param name="Level">Gummi 1 bis 9, 0 = unbekannt</param>
public readonly record struct GripView(int Level, string Name, string Color, string State, string StateColor, string Track)
{
    /// <summary>Gefüllte Felder im Nässe-Balken: 0 = trocken oder unbekannt, 6 = extrem nass</summary>
    public int Wet { get; init; }

    /// <summary>Felder im Nässe-Balken, und nach wie vielen der Strich für Regenreifen sitzt.
    /// Der Strich ist ein Richtwert (ab "moderately wet"), iRacing nennt keine Grenze.</summary>
    public const int WetSteps = 6, RainTyres = 3;

    /// <summary>TrackWetness 1 bis 7, feiner benannt als in der Anzeige "Wetter"</summary>
    private static readonly string[] WetNames = ["TROCKEN", "FAST TROCKEN", "LEICHT FEUCHT", "FEUCHT", "NASS", "SEHR NASS", "EXTREM NASS"];

    /// <summary>So nennt iRacing die Stufen (SessionTrackRubberState), aufsteigend</summary>
    public static readonly string[] Reported =
        ["clean", "slight usage", "low usage", "moderately low usage", "moderate usage", "moderately high usage", "high usage", "extensive usage", "maximum usage"];
    private static readonly string[] Names = ["SAUBER", "SEHR WENIG", "WENIG", "EHER WENIG", "MITTEL", "EHER VIEL", "VIEL", "SEHR VIEL", "MAXIMAL"];

    public static GripView From(Weather w)
    {
        int level = w.Rubber ?? 0;
        // Auf nasser Strecke hilft das Gummi nicht, deshalb dann ohne Farbe
        string color = level == 0 || w.Wetness >= 3 ? "#8b949e" : level <= 3 ? "#ffa657" : level <= 6 ? "#ffd33d" : "#3fb950";
        WeatherView weather = WeatherView.From(w);
        bool known = w.Wetness is >= 1 and <= 7;
        return new(level, level == 0 ? "UNBEKANNT" : Names[level - 1], color, known ? WetNames[(int)w.Wetness - 1] : weather.State, weather.StateColor,
            w.Track is { } t ? $"Strecke {Formats.Fixed(t, 0)}°" : "") { Wet = known ? (int)w.Wetness - 1 : 0 };
    }
}

/// <summary>Inhalt der Infoleiste (Vorlage: InfoPanel)</summary>
public readonly record struct InfoView(string Clock, string Remain, string Session, string Sof, string Incidents, string IncidentColor)
{
    public static InfoView From(SessionInfo i, DateTime now)
    {
        int count = i.Incidents ?? 0;
        int? limit = i.IncidentLimit is > 0 ? i.IncidentLimit : null;
        return new(now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), Labels.Clock(i.Remain), i.Session, Labels.Sof(i.Sof),
            $"{count}x" + (limit is null ? "" : $" / {limit}x"),
            count >= limit * 0.75 ? "#ff7b72" : count >= limit * 0.5 ? "#ffd33d" : "#ffffff");
    }
}

/// <summary>Inhalt der Anzeige "Setup" (Vorlage: SetupPanel)</summary>
public readonly record struct SetupView(string Name, string State, string Color)
{
    public static SetupView From(SessionInfo i) => new(
        i.Setup.Length > 22 ? i.Setup[..21] + "…" : i.Setup, i.SetupModified ? "GEÄNDERT" : "ORIGINAL", i.SetupModified ? "#ffd33d" : "#3fb950");
}