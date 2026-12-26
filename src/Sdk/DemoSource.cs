using System.Diagnostics;
using IRacingOverlay.Core;

namespace IRacingOverlay.Sdk;

/// <summary>Woher die Werte kommen: iRacing (ab Schritt 3) oder Demo.</summary>
public interface ICarSource
{
    /// <summary>Aktuelle Werte oder null, solange keine Verbindung besteht.</summary>
    CarFrame? Read();
}

/// <summary>Demo-Daten mit denselben Formeln wie Source.snapshot im Python-Skript.</summary>
public sealed class DemoSource : ICarSource
{
    private readonly long _start = Stopwatch.GetTimestamp();

    public CarFrame Read() => At(Stopwatch.GetElapsedTime(_start).TotalSeconds);

    CarFrame? ICarSource.Read() => Read();

    /// <param name="t">Sekunden seit dem Start</param>
    public static CarFrame At(double t)
    {
        if (t % 30 < 4)     // Outlap
            return new CarFrame { OnTrack = true, Gear = 3, Kmh = 80, Rpm = 6000, ShiftRpm = 7900, Tc = 5, Abs = 3 };

        double ph = t % 6 / 6;
        double pedal = Math.Sin(t * 1.3);
        return new CarFrame
        {
            OnTrack = true,
            Gear = 2 + (int)(ph * 5),
            Kmh = 90 + ph * 190,
            Rpm = 5200 + 3000 * (ph * 5 % 1),
            ShiftRpm = 7900,
            Tc = 5,
            Abs = 3,
            TcActive = pedal > 0.85,
            AbsActive = -pedal is > 0.75 and < 0.98,
        };
    }
}
