using System.Globalization;

namespace IRacingOverlay.Core;

/// <summary>Verbrauch je Runde aus dem Tankinhalt an der Ziellinie (Vorlage: FuelTracker).
/// Out- und Inlaps sowie Runden mit Tanken zählen nicht.</summary>
public sealed class FuelTracker
{
    private const int Keep = 5;
    private readonly List<double> _laps = [], _lapTimes = [];
    private double? _lapFuel, _lapStart;

    public void Reset()
    {
        _laps.Clear();
        _lapTimes.Clear();
        (_lapFuel, _lapStart) = (null, null);
    }

    /// <param name="crossed">Ergebnis von <see cref="LapTracker.Update"/></param>
    public void Update(bool? crossed, double? fuel, double? sessionTime)
    {
        if (fuel is not { } liters) return;
        if (liters > _lapFuel + 0.3) _lapFuel = null;       // nachgetankt
        if (crossed is null) return;
        if (crossed.Value && _lapFuel is { } before)
        {
            if (before - liters > 0.05) Add(_laps, before - liters);
            if (sessionTime - _lapStart is { } time) Add(_lapTimes, time);
        }
        (_lapFuel, _lapStart) = (liters, sessionTime);
    }

    /// <summary>Hochgerechneter Verbrauch der laufenden Runde, ab einem Viertel der Strecke</summary>
    public double? Current(double? fuel, double? position) =>
        position is >= 0.25 && _lapFuel - fuel is > 0 and var used ? used / position : null;

    public double? Average => _laps.Count > 0 ? _laps.Average() : null;
    public double? Last => _laps.Count > 0 ? _laps[^1] : null;
    public double? AverageLapTime => _lapTimes.Count > 0 ? _lapTimes.Average() : null;

    /// <summary>Tank, Verbrauch und Rennlänge zusammenfassen (Vorlage: fuel_info)</summary>
    /// <param name="sessionLaps">Text aus den Session-Daten: Rundenzahl oder "unlimited"</param>
    public FuelInfo Info(double? fuel, double? position, double? lapsDone, string? sessionLaps, double? timeRemaining, double? bestLap)
    {
        double progress = Math.Max(0, (int)(lapsDone ?? 0)) + (position is >= 0 ? position.Value : 0);
        int? total = null;
        bool estimated = false;
        string laps = (sessionLaps ?? "").Trim();
        if (laps.Length > 0 && !laps.Equals("unlimited", StringComparison.OrdinalIgnoreCase))
        {
            if (double.TryParse(laps, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n is > 0 and < 1e6)
                total = (int)n;
        }
        // Nach Ablauf der Zeit wird die laufende Runde noch zu Ende gefahren.
        else if (timeRemaining is > 0 and < 1e5 && (AverageLapTime ?? bestLap) is > 0 and var lapTime)
        {
            total = (int)Math.Ceiling(progress + timeRemaining.Value / lapTime);
            estimated = true;
        }
        return new()
        {
            Liters = fuel, Current = Current(fuel, position), Average = Average, Last = Last,
            Progress = progress, RaceLaps = total, Estimated = estimated,
        };
    }

    private static void Add(List<double> list, double value)
    {
        list.Add(value);
        if (list.Count > Keep) list.RemoveAt(0);
    }
}
