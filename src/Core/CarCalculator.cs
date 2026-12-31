using System.Globalization;

namespace IRacingOverlay.Core;

/// <summary>Zugriff auf die Rohwerte von iRacing, austauschbar für Tests.</summary>
public interface ITelemetry
{
    /// <summary>Wert einer Variable, null wenn es sie bei diesem Auto nicht gibt (Ja/Nein als 1/0)</summary>
    double? Get(string name);
    /// <summary>Wert eines bestimmten Autos aus einer Liste wie CarIdxPosition</summary>
    double? Get(string name, int index) => null;
    SessionNode Session { get; }
}

/// <summary>Macht aus Rohwerten die Fahrzeugwerte für die Anzeigen (Vorlage: Source.snapshot).
/// Muss bei jedem neuen Messpunkt aufgerufen werden, auch wenn gerade nichts angezeigt wird.</summary>
/// <param name="mapFolder">Streckenkarten, null = weder lesen noch schreiben</param>
public sealed class CarCalculator(string? referenceFolder, string? mapFolder = null)
{
    private const int LimiterBit = 0x10;
    private readonly LapTracker _laps = new();
    private readonly FuelTracker _fuel = new();
    private readonly TcDetector _tc = new();
    private string? _session;
    private SessionNode? _track;
    private double? _shownDelta;
    private double _lastNow;

    /// <summary>own, optimal oder session</summary>
    public string DeltaRef { get; set; } = "own";

    public LapTracker Laps => _laps;
    public TrackMapper Mapper { get; } = new(mapFolder);
    public PitLoss PitLoss { get; } = new();

    /// <summary>Selbst gemessene Bestzeit</summary>
    public double? OwnBest => _laps.Best;

    /// <summary>Nach einer Trennung von iRacing alles vergessen. Die Bestrunde kommt aus der Datei zurück.</summary>
    public void Reset()
    {
        _laps.Reset();
        _fuel.Reset();
        Mapper.Reset();
        _session = null;
        _shownDelta = null;
    }

    /// <param name="now">fortlaufende Uhr in Sekunden</param>
    public CarFrame Update(ITelemetry t, double now)
    {
        SessionNode info = t.Session;
        CheckSession(t, info);

        bool pit = Is(t, "OnPitRoad") || Is(t, "PlayerCarInPitStall");
        double? pct = t.Get("LapDistPct"), st = t.Get("SessionTime"), fuel = t.Get("FuelLevel");
        bool? crossed = _laps.Update(pct, st, pit);
        _fuel.Update(crossed, fuel, st);
        if (!ReferenceEquals(info, _track))
        {
            Mapper.SetTrack((_track = info)["WeekendInfo"]);
            _car = OwnCar(info["DriverInfo"]);
        }
        Mapper.Update(crossed, pct, st, t.Get("VelocityX"), t.Get("VelocityY"), t.Get("Yaw"), pit);
        PitLoss.Update(Is(t, "OnPitRoad"), Is(t, "PlayerCarInPitStall"), pct, st, fuel, t.Get("PitSvFlags"), _laps);

        string reference = DeltaRef;
        double? delta, best;
        double trend;
        if (reference is "optimal" or "session")
        {
            string name = reference == "optimal" ? "LapDeltaToOptimalLap" : "LapDeltaToSessionBestLap";
            delta = Is(t, name + "_OK") ? t.Get(name) : null;
            trend = t.Get(name + "_DD") ?? 0;
            best = null;
        }
        else
        {
            double? official = t.Get("LapBestLapTime") is > 0 and var o ? o : null;
            (delta, trend) = _laps.Delta(now, official);
            best = official is { } a && _laps.Best is { } b ? Math.Min(a, b) : official ?? _laps.Best;
        }

        double? sessionNum = t.Get("SessionNum");
        return new CarFrame
        {
            OnTrack = Is(t, "IsOnTrack"),
            Car = _car,
            Gear = t.Get("Gear") is { } g ? (int)g : null,
            Kmh = t.Get("Speed") * 3.6,
            Rpm = t.Get("RPM"),
            ShiftRpm = info["DriverInfo"]["DriverCarSLShiftRPM"].Number is > 0 and var s ? s : null,
            Tc = t.Get("dcTractionControl"),
            Abs = t.Get("dcABS"),
            TcActive = _tc.Update(t, now),
            AbsActive = Is(t, "BrakeABSactive"),
            Pit = pit,
            Limiter = ((int)(t.Get("EngineWarnings") ?? 0) & LimiterBit) != 0,
            OutLap = _laps.OutLap,
            Delta = Smooth(delta, now),
            RawDelta = delta,
            SessionTime = st,
            Trend = trend,
            DeltaRef = reference,
            Best = best,
            LapTime = st - _laps.LapStart ?? t.Get("LapCurrentLapTime"),
            Throttle = t.Get("ThrottleRaw") ?? t.Get("Throttle"),
            Brake = t.Get("BrakeRaw") ?? t.Get("Brake"),        // nur das eigene Pedal
            Steering = t.Get("SteeringWheelAngle"),
            Fuel = _fuel.Info(fuel, pct, t.Get("LapCompleted"),
                sessionNum is { } n ? info["SessionInfo"]["Sessions"][(int)n]["SessionLaps"].Text : null,
                t.Get("SessionTimeRemain"), _laps.Best),
        };
    }

    private string? _car;

    /// <summary>In der Fahrerliste können Nummern fehlen, deshalb nach CarIdx suchen statt nach der Stelle.</summary>
    private static string? OwnCar(SessionNode info) => info["DriverCarIdx"].Text is { Length: > 0 } me
        && info["Drivers"].Items.FirstOrDefault(d => d["CarIdx"].Text == me) is { } own && own["CarID"].Text is { Length: > 0 } id ? id : null;

    private static bool Is(ITelemetry t, string name) => t.Get(name) is { } v && v != 0;

    /// <summary>Neue Session, Strecke oder neues Auto: neue Bestrunde. Dateiname wie in der Vorlage.
    /// Testfahrten haben alle dieselbe Kennung (SubSessionID 0). Deshalb gilt dort eine Datei nur, wenn sie seit dem
    /// Beginn der laufenden Session geschrieben wurde. Eigener Name, damit die Dateien des Python-Overlays bleiben.</summary>
    private void CheckSession(ITelemetry t, SessionNode info)
    {
        SessionNode weekend = info["WeekendInfo"];
        string? car = info["DriverInfo"]["Drivers"][(int)(t.Get("PlayerCarIdx") ?? -1)]["CarID"].Text;
        string key = string.Create(CultureInfo.InvariantCulture,
            $"{weekend["SubSessionID"].Text ?? "0"}_{weekend["TrackID"].Text ?? "0"}_{car ?? "0"}_{t.Get("SessionNum") ?? 0}_{t.Get("SessionUniqueID") ?? 0}");
        if (key == _session) return;
        Reset();
        _session = key;
        if (referenceFolder is null || weekend["TrackID"].Text is null || car is null) return;
        bool test = weekend["SubSessionID"].Text is null or "0";
        DateTime? since = test ? DateTime.UtcNow.AddSeconds(-Math.Clamp(t.Get("SessionTime") ?? 0, 0, 1e7)) : null;
        _laps.UseReferenceFile(Path.Combine(referenceFolder, (test ? "test_" : "") + key + ".json"), since);
    }

    /// <summary>Glättung wie in der Vorlage (halber Abstand je 33 ms), aber unabhängig von der Bildrate</summary>
    private double? Smooth(double? delta, double now)
    {
        double step = Math.Clamp(now - _lastNow, 0, 1);
        _lastNow = now;
        if (delta is not { } d) return _shownDelta = null;
        return _shownDelta = _shownDelta is { } shown ? shown + (d - shown) * (1 - Math.Pow(0.5, step / 0.033)) : d;
    }
}

/// <summary>Schätzung: iRacing meldet keinen TC-Eingriff. Liegt das Gas am Motor deutlich unter dem Pedal
/// und wird gerade nicht geschaltet, greift vermutlich die TC (Vorlage: tc_active).</summary>
public sealed class TcDetector
{
    private int? _gear;
    private double _shift = double.NegativeInfinity, _until = double.NegativeInfinity;
    private double? _cutSince;

    public bool Update(ITelemetry t, double now)
    {
        int? gear = (int?)t.Get("Gear");
        if (gear != _gear) (_gear, _shift) = (gear, now);
        double? raw = t.Get("ThrottleRaw"), actual = t.Get("Throttle");
        if (raw is null || actual is null || t.Get("dcTractionControl") is null or 0) return false;
        bool cut = raw > 0.25 && raw - actual > 0.08 && t.Get("Speed") * 3.6 > 15 && now - _shift > 0.35;
        _cutSince = cut ? _cutSince ?? now : null;
        if (now - _cutSince >= 0.03) _until = now + 0.2;        // kurz nachleuchten, kein Flackern
        return now < _until;
    }
}
