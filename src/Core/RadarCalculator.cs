namespace IRacingOverlay.Core;

/// <param name="Left">Farbe der linken Spur, null = frei</param>
/// <param name="Stamp">Zeitpunkt der Messung auf der Stopwatch-Uhr in Sekunden, 0 = nicht weiterrechnen</param>
public sealed record Radar(string? Left, string? Right, IReadOnlyList<RadarCar> Cars, double Stamp = 0)
{
    public const string Red = "#e5534b", Yellow = "#d4a72c", Grey = "#9aa0a8";
    /// <summary>Meter nach vorn und hinten</summary>
    public const double Range = 14;
    /// <summary>Nur für die Testfahrt: Meldung des Spotters und Abstände, wie iRacing sie selbst angibt</summary>
    public double? Spotter { get; init; }
    public double? Front { get; init; }
    public double? Rear { get; init; }
}

/// <param name="Index">Nummer des Autos in iRacing, negativ = gemeldet, aber nicht zuzuordnen</param>
/// <param name="Lane">0 = links, 1 = eigene Spur, 2 = rechts</param>
/// <param name="Ahead">Meter, + = vor dem Fahrer</param>
/// <param name="Speed">Änderung von Ahead in Metern pro Sekunde, damit zwischen zwei Messungen weitergerechnet werden kann</param>
/// <param name="Raw">ungeglätteter Abstand</param>
public sealed record RadarCar(int Index, int Lane, double Ahead, string Color, double Speed = 0, double Raw = 0);

/// <summary>Radar. Bewusst besser als die Vorlage (Wunsch von Daniel): echte Abstände statt fester Plätze, geglättete Bewegung,
/// und ein Auto behält seine Seite, solange es daneben ist. iRacing liefert den Abstand längs genau, seitlich aber nur "links" oder "rechts".</summary>
public sealed class RadarCalculator
{
    private const int MaxCars = 64;
    /// <summary>Länge eines Autos in Metern: näher kann keines in der eigenen Spur sein</summary>
    private const double CarLength = 4.6;
    /// <summary>Ab dieser Entfernung in Metern erscheint das Radar (Wunsch von Daniel, vorher 8), und ab dieser verschwindet es wieder</summary>
    private const double ShowFrom = 12, HideFrom = 14;
    /// <summary>Anteil, mit dem eine neue Messung Abstand und Geschwindigkeit korrigiert</summary>
    private const double Follow = 0.3, FollowSpeed = 0.04;

    private sealed class Track
    {
        public double Ahead, Speed, Time, Raw;
        public int? Side;
        /// <summary>Anzahl der Messungen</summary>
        public int Count = 1;
    }

    private readonly Dictionary<int, Track> _cars = [];
    private int _side = 1;
    private double _sideAt = double.NegativeInfinity;
    private bool _shown;

    public void Reset()
    {
        _cars.Clear();
        (_side, _sideAt, _shown) = (1, double.NegativeInfinity, false);
    }

    /// <param name="length">Streckenlänge in Metern</param>
    /// <param name="now">fortlaufende Uhr in Sekunden</param>
    public Radar? Update(ITelemetry t, double length, double now)
    {
        int me = (int)(t.Get("PlayerCarIdx") ?? -1);
        int reported = (int)(t.Get("CarLeftRight") ?? 0);
        if (t.Get("CarIdxLapDistPct", me) is not (>= 0 and var mine))
        {
            Reset();
            return null;
        }
        // Auch in der Box mitrechnen, damit bei der Ausfahrt gleich alles stimmt
        for (int i = 0; i < MaxCars; i++) if (i != me) Measure(t, i, mine, length, now);
        if (t.Get("OnPitRoad") is > 0 || reported == 0)
        {
            (_side, _sideAt, _shown) = (1, double.NegativeInfinity, false);
            return null;
        }
        // Meldung des Spotters kurz halten, damit nichts flackert
        if (reported >= 2) (_side, _sideAt) = (reported, now);
        int side = reported >= 2 || now - _sideAt < 0.25 ? _side : 1;

        List<(int Index, Track Car)> beside = [.. _cars.Where(c => Math.Abs(c.Value.Ahead) < 12).Select(c => (c.Key, c.Value))];
        var cars = new List<RadarCar>();
        string? left = Assign(0, side switch { 2 or 4 => 1, 5 => 2, _ => 0 }, beside, cars, reported >= 2);
        string? right = Assign(2, side switch { 3 or 4 => 1, 6 => 2, _ => 0 }, beside, cars, reported >= 2);

        bool near = left is not null || right is not null;
        foreach ((int i, Track c) in _cars)
        {
            if (cars.Exists(r => r.Index == i)) continue;
            double d = c.Ahead, far = Math.Abs(d);
            near |= far < (_shown ? HideFrom : ShowFrom);        // etwas später ausblenden als einblenden, damit es an der Grenze nicht flackert
            int lane = 1;
            if (far < CarLength && c.Side is { } was) lane = was;       // war eben noch daneben
            else if (far < 3) continue;                                 // daneben, aber weit weg, und die Seite ist unbekannt
            else if (far < CarLength) d = CarLength * Math.Sign(d);
            cars.Add(new(i, lane, d, far < 7 ? Radar.Yellow : Radar.Grey, d == c.Ahead ? c.Speed : 0, c.Raw));
        }
        _shown = near;
        return near ? new(left, right, cars) { Spotter = reported, Front = t.Get("CarDistAhead"), Rear = t.Get("CarDistBehind") } : null;
    }

    /// <summary>Abstand eines Autos mitführen: glätten und dabei seine Geschwindigkeit bestimmen</summary>
    private void Measure(ITelemetry t, int i, double mine, double length, double now)
    {
        double ahead = double.NaN;
        if (t.Get("CarIdxLapDistPct", i) is >= 0 and var p && t.Get("CarIdxTrackSurface", i) is not (-1 or 1) && t.Get("CarIdxOnPitRoad", i) is not > 0)
            ahead = (p - mine + 0.5 - Math.Floor(p - mine + 0.5) - 0.5) * length;
        if (!(Math.Abs(ahead) <= 40))
        {
            _cars.Remove(i);
            return;
        }
        if (!_cars.TryGetValue(i, out Track? c) || now - c.Time > 0.3)
        {
            _cars[i] = new() { Ahead = ahead, Raw = ahead, Time = now };
            return;
        }
        double dt = now - c.Time;
        if (dt <= 0) return;
        double expected = c.Ahead + c.Speed * dt, error = ahead - expected;
        if (Math.Abs(error) > 5) (c.Ahead, c.Speed, c.Count) = (ahead, 0, 1);       // versetzt worden
        else
        {
            // Bei den ersten Messungen stärker folgen: Die Geschwindigkeit ist noch unbekannt.
            double n = ++c.Count, follow = Math.Max(Follow, 2 * (2 * n - 1) / (n * (n + 1))), speed = Math.Max(FollowSpeed, 6 / (n * (n + 1)));
            (c.Ahead, c.Speed) = (expected + Math.Min(follow, 1) * error, c.Speed + Math.Min(speed, 1) * error / dt);
        }
        (c.Raw, c.Time) = (ahead, now);
        if (Math.Abs(c.Ahead) > 7) c.Side = null;
    }

    /// <summary>Den gemeldeten Autos einer Seite echte Autos zuordnen. Wer schon auf der Seite war, bleibt dort.</summary>
    private static string? Assign(int side, int count, List<(int Index, Track Car)> beside, List<RadarCar> cars, bool certain)
    {
        if (count == 0) return null;
        List<(int Index, Track Car)> mine = [.. beside.OrderBy(b => b.Car.Side == side ? 0 : b.Car.Side is null ? 1 : 2).ThenBy(b => Math.Abs(b.Car.Ahead)).Take(count)];
        bool red = false;
        foreach ((int i, Track c) in mine)
        {
            c.Side = side;
            bool close = Math.Abs(c.Ahead) < 3;
            red |= close;
            cars.Add(new(i, side, c.Ahead, close ? Radar.Red : Radar.Yellow, c.Speed, c.Raw));
        }
        beside.RemoveAll(mine.Contains);
        if (mine.Count == 0)        // gemeldet, aber kein Auto in der Nähe zu finden
        {
            if (!certain) return Radar.Yellow;      // Meldung klingt nur noch aus: Spur noch kurz markieren, aber kein Auto erfinden
            red = true;
            cars.Add(new(-1 - side, side, 0, Radar.Red));
        }
        return red ? Radar.Red : Radar.Yellow;
    }
}
