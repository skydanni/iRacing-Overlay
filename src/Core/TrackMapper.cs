using System.Numerics;
using System.Text.Json;

namespace IRacingOverlay.Core;

/// <summary>Zeichnet die Strecke selbst auf (Vorlage: TrackMapper): Aus Geschwindigkeit und Fahrtrichtung wird während einer
/// sauberen Runde die Streckenform berechnet und je Strecke gespeichert. Dateien gemeinsam mit dem Python-Overlay.</summary>
/// <param name="folder">null = Karten weder lesen noch schreiben</param>
public sealed class TrackMapper(string? folder)
{
    public const int Points = 600;

    private string? _key;
    private List<(double At, double X, double Y)>? _lap;
    private double _x, _y;
    private double? _last;

    /// <summary>Punkte für gleichmäßige Streckenanteile, null = noch nicht aufgezeichnet</summary>
    public IReadOnlyList<MapPoint>? Shape { get; private set; }

    /// <summary>Aufgezeichneter Anteil der Runde, null = gerade keine Aufzeichnung</summary>
    public double? Progress => Shape is null && _lap is { Count: > 0 } l ? l[^1].At : null;

    /// <summary>Laufende Aufzeichnung verwerfen</summary>
    public void Reset() => (_lap, _x, _y, _last) = (null, 0, 0, null);

    /// <summary>Neu aufzeichnen. Die gespeicherte Karte wird erst ersetzt, wenn die neue fertig ist.</summary>
    public void Again()
    {
        Shape = null;
        Reset();
    }

    public void SetTrack(SessionNode weekend)
    {
        if (weekend["TrackID"].Text is null) return;
        string? config = weekend["TrackConfigName"].Text;
        if (config is null or "" or "null" or "~") config = weekend["TrackName"].Text ?? "";
        string key = string.Concat($"{weekend["TrackID"].Text}_{config}".Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        if (key == _key) return;
        _key = key;
        Shape = Load(key);
        Reset();
    }

    /// <param name="crossed">Rückgabe von <see cref="LapTracker.Update"/></param>
    public void Update(bool? crossed, double? position, double? sessionTime, double? forward, double? sideways, double? yaw, bool onPit)
    {
        if (Shape is not null || _key is null) return;
        if (crossed is { } full)
        {
            if (full && _lap is { Count: > 200 }) Finish(_lap);
            _lap = onPit ? null : [(0, 0, 0)];
            (_x, _y, _last) = (0, 0, sessionTime);
            return;
        }
        if (onPit) _lap = null;
        if (_lap is null || position is not { } pct || sessionTime is not { } st || forward is not { } vx || sideways is not { } vy || yaw is not { } angle) return;
        double dt = st - _last ?? 0;
        _last = st;
        if (dt is <= 0 or > 0.5) return;
        (double sin, double cos) = Math.SinCos(angle);
        _x += (vx * cos - vy * sin) * dt;
        _y += (vx * sin + vy * cos) * dt;
        if (pct > _lap[^1].At) _lap.Add((pct, _x, _y));
    }

    private void Finish(List<(double At, double X, double Y)> lap)
    {
        lap.Add((1, _x, _y));
        (double ex, double ey) = (_x - lap[0].X, _y - lap[0].Y);      // Schließfehler über die Runde verteilen
        var points = new MapPoint[Points];
        for (int k = 0, i = 1; k < Points; k++)
        {
            double p = k / (double)Points;
            while (i < lap.Count - 1 && lap[i].At < p) i++;
            var (a, b) = (lap[i - 1], lap[i]);
            double f = (p - a.At) / (b.At - a.At is var d && d != 0 ? d : 1e-9);
            points[k] = new(Math.Round(a.X + (b.X - a.X) * f - ex * p, 2), Math.Round(a.Y + (b.Y - a.Y) * f - ey * p, 2));
        }
        Shape = points;
        Save(points);
    }

    private sealed record MapFile(double[][] pts);      // Dateiformat der Vorlage

    private MapPoint[]? Load(string key)
    {
        if (folder is null) return null;
        try
        {
            string path = Path.Combine(folder, key + ".json");
            if (!File.Exists(path) || JsonSerializer.Deserialize<MapFile>(File.ReadAllText(path)) is not { pts.Length: >= 10 } file
                || file.pts.Any(p => p is not { Length: >= 2 })) return null;
            return [.. file.pts.Select(p => new MapPoint(p[0], p[1]))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void Save(MapPoint[] points)
    {
        if (folder is null) return;
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, _key + ".json");
            File.WriteAllText(path + ".neu", JsonSerializer.Serialize(new MapFile([.. points.Select(p => new[] { p.X, p.Y })])));
            File.Move(path + ".neu", path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Zeitverlust durch einen Boxenstopp: Fahrt durch die Gasse plus Service für das, was gerade im Boxenmenü angehakt ist.
/// Gelernt wird bei den eigenen Stopps (Vorlage: PitLoss).</summary>
public sealed class PitLoss
{
    private const double DefaultLane = 20, DefaultFuelRate = 4, DefaultTires = 13;
    private const int Tires = 0x0F, Fuel = 0x10, FastRepair = 0x40;

    private double? _lane, _fuelRate, _tireTime;
    private (double At, double Time)? _entry;
    private double? _stallStart, _lastFuel;
    private (double Time, double Fuel)? _fuelStart, _fuelEnd;
    private double _stall, _fueling;
    private int _tires;

    public void Update(bool onPitRoad, bool inStall, double? position, double? sessionTime, double? fuel, double? service, LapTracker laps)
    {
        if (sessionTime is { } st)
        {
            if (onPitRoad && _entry is null && position is { } at)
            {
                _entry = (at, st);
                (_stall, _fueling, _tires) = (0, 0, BitOperations.PopCount((uint)(service ?? 0) & Tires));
            }
            if (_entry is not null) Stand(inStall, st, fuel);
        }
        if (onPitRoad || _entry is not { } entry) return;

        (_entry, _stallStart) = (null, null);
        if (position is not { } exit || sessionTime is not { } end || laps.TimeAt(exit) is not { } b || laps.TimeAt(entry.At) is not { } a) return;
        double normal = b - a;
        if (normal < 0) normal += laps.Best!.Value;
        double lane = end - entry.Time - _stall - normal;
        if (lane is > 3 and < 90) _lane = lane;
    }

    /// <summary>Standzeit und Tankzeit messen</summary>
    private void Stand(bool inStall, double st, double? fuel)
    {
        if (inStall)
        {
            if (_stallStart is null) (_stallStart, _fuelStart, _lastFuel) = (st, null, fuel);
            if (fuel is { } f && _lastFuel is { } last && f > last + 0.01)
            {
                _fuelStart ??= (st, last);
                _fuelEnd = (st, f);
            }
            _lastFuel = fuel;
        }
        else if (_stallStart is { } start)
        {
            _stall = st - start;
            if (_fuelStart is { } a && _fuelEnd is { } b && b.Time - a.Time > 1 && b.Fuel - a.Fuel > 1)
                (_fuelRate, _fueling) = ((b.Fuel - a.Fuel) / (b.Time - a.Time), b.Time - a.Time);
            if (_tires == 4 && _stall - _fueling - 1 is > 3 and < 60 and var change) _tireTime = change;
            _stallStart = null;
        }
    }

    /// <summary>Boxengasse und Service für die gewählten Boxenoptionen, in Sekunden</summary>
    public (double Lane, double Service) Estimate(double? service, double? fuel)
    {
        int flags = (int)(service ?? 0);
        double time = (_tireTime ?? DefaultTires) * BitOperations.PopCount((uint)flags & Tires) / 4;
        if ((flags & Fuel) != 0 && fuel is > 0) time += fuel.Value / (_fuelRate ?? DefaultFuelRate);
        if ((flags & FastRepair) != 0) time += 2;
        return (_lane ?? DefaultLane, time > 0 ? time + 1 : 0);      // 1 s Anhalten und Losfahren
    }
}
