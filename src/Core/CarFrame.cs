namespace IRacingOverlay.Core;

/// <summary>Fahrzeugwerte eines Augenblicks. null = das Auto oder iRacing liefert den Wert nicht.</summary>
public sealed record CarFrame
{
    public bool OnTrack { get; init; }
    /// <summary>Kennung des eigenen Autos (CarID), null = noch nicht bekannt</summary>
    public string? Car { get; init; }

    public int? Gear { get; init; }
    public double? Kmh { get; init; }
    public double? Rpm { get; init; }
    public double? ShiftRpm { get; init; }
    public double? Tc { get; init; }
    public double? Abs { get; init; }
    public bool TcActive { get; init; }
    public bool AbsActive { get; init; }

    /// <summary>In der Boxengasse oder am Stand</summary>
    public bool Pit { get; init; }
    public bool Limiter { get; init; }
    public bool OutLap { get; init; }
    /// <summary>Sekunden zur Vergleichsrunde, null = noch kein Vergleich möglich</summary>
    public double? Delta { get; init; }
    /// <summary>Delta ohne Glättung, nur zum Vergleichen</summary>
    public double? RawDelta { get; init; }
    public double? SessionTime { get; init; }
    /// <summary>Änderung des Deltas je Sekunde</summary>
    public double Trend { get; init; }
    public string DeltaRef { get; init; } = "own";
    public double? Best { get; init; }
    public double? LapTime { get; init; }

    /// <summary>Pedale 0 bis 1</summary>
    public double? Throttle { get; init; }
    public double? Brake { get; init; }
    /// <summary>Lenkwinkel in Bogenmaß, positiv = nach links</summary>
    public double? Steering { get; init; }

    public FuelInfo Fuel { get; init; } = new();
    /// <summary>Rangliste, Relative, Wetter und Infoleiste, null = noch nicht berechnet</summary>
    public Tables? Tables { get; init; }
    /// <summary>Karte, Radar, Flagge und Vorfall</summary>
    public Surroundings? Around { get; init; }
    /// <summary>Boxenmenü, null = keine Verbindung</summary>
    public PitMenu? PitMenu { get; init; }
}

/// <summary>Tank, Verbrauch je Runde und Renndistanz (Vorlage: fuel_info)</summary>
public sealed record FuelInfo
{
    public double? Liters { get; init; }
    public double? Current { get; init; }
    public double? Average { get; init; }
    public double? Last { get; init; }
    /// <summary>Gefahrene Runden mit Nachkommastellen</summary>
    public double Progress { get; init; }
    public int? RaceLaps { get; init; }
    public bool Estimated { get; init; }
}
