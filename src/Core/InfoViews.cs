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