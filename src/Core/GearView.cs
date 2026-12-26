using System.Globalization;

namespace IRacingOverlay.Core;

public enum ShiftState { Normal, Soon, Now }

/// <summary>Fertig aufbereiteter Inhalt der Anzeige "Gang &amp; Tempo" (Vorlage: GearPanel.draw).
/// Vergleichbar, damit nur bei sichtbaren Änderungen neu gezeichnet wird.</summary>
public readonly record struct GearView(
    string Gear, ShiftState Shift, string Speed, string Tc, string Abs, bool TcActive, bool AbsActive)
{
    /// <summary>Ab diesem Anteil der Schaltdrehzahl wird der Gang gelb.</summary>
    public const double SoonFactor = 0.94;

    private const string Missing = "–";

    public static GearView From(CarFrame f) => new(
        GearText(f.Gear), ShiftOf(f.Rpm, f.ShiftRpm), SpeedText(f.Kmh),
        SettingText(f.Tc), SettingText(f.Abs), f.TcActive, f.AbsActive);

    public static string GearText(int? gear) => gear switch
    {
        -1 => "R",
        0 or null => "N",
        _ => gear.Value.ToString(CultureInfo.InvariantCulture),
    };

    public static ShiftState ShiftOf(double? rpm, double? shiftRpm)
    {
        if (rpm is not > 0 || shiftRpm is not > 0) return ShiftState.Normal;
        if (rpm >= shiftRpm) return ShiftState.Now;
        return rpm >= shiftRpm * SoonFactor ? ShiftState.Soon : ShiftState.Normal;
    }

    public static string SpeedText(double? kmh) =>
        kmh is { } v && double.IsFinite(v) ? Whole(v) : Missing;

    /// <summary>TC/ABS-Stufe: ganze Zahl, sonst eine Nachkommastelle.</summary>
    public static string SettingText(double? value)
    {
        if (value is not { } v || !double.IsFinite(v)) return Missing;
        return Math.Abs(v - Math.Round(v)) < 0.01 ? Whole(v) : v.ToString("F1", CultureInfo.InvariantCulture);
    }

    // Runden wie Python (zur geraden Zahl); long vermeidet "-0".
    private static string Whole(double v) =>
        ((long)Math.Round(v, MidpointRounding.ToEven)).ToString(CultureInfo.InvariantCulture);
}
