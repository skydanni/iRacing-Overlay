namespace IRacingOverlay.Core;

/// <summary>Fahrzeugwerte eines Augenblicks. null = das Auto oder iRacing liefert den Wert nicht.</summary>
public sealed record CarFrame
{
    public bool OnTrack { get; init; }
    public int? Gear { get; init; }
    public double? Kmh { get; init; }
    public double? Rpm { get; init; }
    public double? ShiftRpm { get; init; }
    public double? Tc { get; init; }
    public double? Abs { get; init; }
    public bool TcActive { get; init; }
    public bool AbsActive { get; init; }
}
