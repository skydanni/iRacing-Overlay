using System.Globalization;

namespace IRacingOverlay.Core;

/// <summary>Zahlen und Zeiten wie in der Vorlage, unabhängig von der Windows-Sprache.</summary>
public static class Formats
{
    /// <summary>Rundenzeit mit Platzhalter (Vorlage: fmt_lap)</summary>
    public static string Lap(double? t) => t is > 0 && double.IsFinite(t.Value) ? WithMinutes(t.Value) : "–:––.–––";

    /// <summary>Rundenzeit, unter einer Minute nur Sekunden (Vorlage: fmt_time)</summary>
    public static string Time(double? t)
    {
        if (t is not > 0 || !double.IsFinite(t.Value)) return "–";
        return t.Value >= 60 ? WithMinutes(t.Value) : Fixed(t.Value, 3);
    }

    public static string Fixed(double v, int digits) => v.ToString("F" + digits, CultureInfo.InvariantCulture);

    private static string WithMinutes(double t)
    {
        int m = (int)(t / 60);
        return string.Create(CultureInfo.InvariantCulture, $"{m}:{t - 60 * m:00.000}");
    }
}

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Farbe zwischen a und b, t von 0 bis 1 (Vorlage: mix)</summary>
    public static Rgb Mix(Rgb a, Rgb b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    public override string ToString() => $"#{R:x2}{G:x2}{B:x2}";
}
