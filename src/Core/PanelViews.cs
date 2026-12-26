namespace IRacingOverlay.Core;

/// <summary>Inhalt der Anzeige "Delta" (Vorlage: DeltaPanel). Mono = Zahl in Consolas.</summary>
public readonly record struct DeltaView(string Main, string Sub, Rgb Fill, string Border, string MainColor, string SubColor,
    double MainSize, bool SubBold = false, int Arrow = 0)
{
    private const double FullAt = 0.5;      // Sekunden, ab denen die Farbe voll ist
    private static readonly Rgb Neutral = new(40, 44, 52), Green = new(26, 160, 70), Red = new(200, 40, 40);
    private static readonly Rgb Grey = new(0x5b, 0x61, 0x6b), Pink = new(0xe0, 0x37, 0x9b);

    public static DeltaView From(CarFrame f)
    {
        string name = f.DeltaRef switch { "optimal" => "Optimale Runde", "session" => "Session-Best alle Fahrer", _ => "Bestrunde" };
        if (f.Pit)
            return f.Limiter
                ? new("PIT", "Limiter an", Pink, "#ff8fcf", "#ffffff", "#ffffff", 30, SubBold: true)
                : new("PIT", "Boxengasse", Grey, "#8b949e", "#ffffff", "#e6edf3", 30);
        if (f.OutLap) return new("OUTLAP", "keine Wertung", Grey, "#8b949e", "#ffffff", "#e6edf3", 28);
        if (f.Delta is not { } d || !double.IsFinite(d))
            return new("±–.–––", "Noch keine " + name, Neutral, "#57606a", "#8b949e", "#c9d1d9", 24);

        double size = Math.Abs(d);
        double k = size >= 0.005 ? 0.35 + 0.65 * Math.Min(1, size / FullAt) : 0;
        return new((d < 0 ? "−" : "+") + (size < 100 ? Formats.Fixed(size, 3) : "99.999"),
            f.Best is > 0 ? $"{name}  {Formats.Lap(f.Best)}" : name,
            Rgb.Mix(Neutral, d < 0 ? Green : Red, k), k > 0.9 ? "#ffffff" : "#57606a", "#ffffff", "#f0f6fc", 30,
            Arrow: Math.Abs(f.Trend) > 0.02 ? Math.Sign(f.Trend) : 0);
    }
}

/// <summary>Inhalt der Anzeige "Sprit" (Vorlage: FuelPanel). Balkenwerte als Anteil 0 bis 1.</summary>
public readonly record struct FuelView(string Tank, string Laps, FuelRow Current, FuelRow Average, FuelRow Last,
    double? Done, double? Empty, bool Enough, string Box, string BoxColor)
{
    public static FuelView From(FuelInfo f)
    {
        double? per = Positive(f.Average) ?? Positive(f.Current) ?? Positive(f.Last);
        double? fuelLaps = f.Liters / per;
        int? total = f.RaceLaps is > 0 ? f.RaceLaps : null;
        (string box, string color) = ("--", "#8b949e");
        if (total - f.Progress is { } remaining && per is { } use && f.Liters is { } liters)
        {
            double need = remaining * use + 0.5 * use - liters;     // halbe Runde Reserve
            (box, color) = need > 0 ? ($"+{Formats.Fixed(need, 1)} L nachtanken", "#ffb3ad") : ("reicht bis ins Ziel", "#7ee2a8");
        }
        return new(
            f.Liters is { } l ? Formats.Fixed(l, 1) + " L" : "-- L",
            $"{(fuelLaps is { } n ? Formats.Fixed(n, 1) : "--")} / {(total is null ? "--" : (f.Estimated ? "~" : "") + total)}",
            Row(f, f.Current), Row(f, f.Average), Row(f, f.Last),
            Share(f.Progress, total), Share(f.Progress + fuelLaps, total), f.Progress + fuelLaps >= total, box, color);
    }

    private static double? Positive(double? v) => v is > 0 ? v : null;

    // auf Tausendstel gerundet, damit nicht wegen unsichtbarer Änderungen neu gezeichnet wird
    private static double? Share(double? laps, int? total) =>
        laps / total is { } v ? Math.Round(Math.Clamp(v, 0, 1), 3) : null;

    private static FuelRow Row(FuelInfo f, double? use) => new(
        use is > 0 ? Formats.Fixed(use.Value, 2) + " L" : "--",
        use is > 0 && f.Liters is { } l ? Formats.Fixed(l / use.Value, 1) : "--");
}

public readonly record struct FuelRow(string PerLap, string LapsLeft);

/// <summary>Inhalt der Anzeige "Lap Times" (Vorlage: LapTimesPanel)</summary>
public readonly record struct LapTimesView(string Current, string Best, string Predicted, string PredictedColor)
{
    public static LapTimesView From(CarFrame f)
    {
        double? predicted = !f.OutLap && !f.Pit && f.Best is > 0 ? f.Best + f.Delta : null;
        return new(Text(f.LapTime), Text(f.Best), Text(predicted),
            predicted is not > 0 ? "#8b949e" : predicted < f.Best ? "#3fb950" : "#ff7b72");
    }

    private static string Text(double? t) => t is > 0 ? Formats.Time(t) : "––";
}
