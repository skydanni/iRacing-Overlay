using System.Diagnostics;
using IRacingOverlay.Core;

namespace IRacingOverlay.Sdk;

/// <summary>Woher die Werte kommen: iRacing oder Demo.</summary>
public interface ICarSource : IDisposable
{
    /// <summary>Aktuelle Werte oder null, solange keine Verbindung besteht.</summary>
    CarFrame? Read();
    /// <summary>own, optimal oder session</summary>
    string DeltaRef { set; }
}

/// <summary>Demo-Daten mit denselben Formeln wie Source.snapshot im Python-Skript.</summary>
public sealed class DemoSource : ICarSource
{
    private readonly long _start = Stopwatch.GetTimestamp();
    private string _deltaRef = "own";

    public string DeltaRef { set => _deltaRef = value; }

    public CarFrame Read() => At(Stopwatch.GetElapsedTime(_start).TotalSeconds) with { DeltaRef = _deltaRef };

    CarFrame? ICarSource.Read() => Read();

    public void Dispose() { }

    /// <param name="t">Sekunden seit dem Start</param>
    public static CarFrame At(double t)
    {
        const double best = 105.432;
        if (t % 30 < 4)
            return new CarFrame
            {
                OnTrack = true, OutLap = true, Best = best, Gear = 3, Kmh = 80, Rpm = 6000, ShiftRpm = 7900, Tc = 5, Abs = 3,
                Throttle = 0.4, Brake = 0, Steering = 0,
                Fuel = new() { Liters = 58, Average = 2.39, Last = 2.44, Progress = 3, RaceLaps = 24, Estimated = true },
            };

        double ph = t % 6 / 6;
        double pedal = Math.Sin(t * 1.3);
        return new CarFrame
        {
            OnTrack = true,
            Delta = 0.45 * Math.Sin(t / 3) + 0.1 * Math.Sin(t * 1.3),
            Trend = 0.45 / 3 * Math.Cos(t / 3) + 0.13 * Math.Cos(t * 1.3),
            Best = best,
            LapTime = t % 105,
            Gear = 2 + (int)(ph * 5),
            Kmh = 90 + ph * 190,
            Rpm = 5200 + 3000 * (ph * 5 % 1),
            ShiftRpm = 7900,
            Tc = 5,
            Abs = 3,
            TcActive = pedal > 0.85,
            AbsActive = -pedal is > 0.75 and < 0.98,
            Throttle = Math.Max(0, pedal),
            Brake = Math.Sqrt(Math.Max(0, -pedal)),
            Steering = 0.6 * Math.Sin(t * 0.9),
            Fuel = new()
            {
                Liters = Math.Max(0, 58 - t * 0.6), Current = 2.41, Average = 2.39, Last = 2.44,
                Progress = 3 + t / 20, RaceLaps = 24, Estimated = true,
            },
        };
    }
}
