namespace IRacingOverlay.Core;

/// <summary>
/// Reihenfolge im Rennen nach gefahrener Strecke. iRacing meldet die Plätze nur an der Ziellinie neu.
/// Zählt die Zieldurchfahrten selbst mit, weil Rundenzahl und Streckenposition nicht immer im selben Moment umspringen.
/// </summary>
public sealed class RaceOrder
{
    private const int Racing = 4, Checkered = 5;
    /// <summary>So weit muss ein Auto vorn sein, damit es den Platz bekommt (Rundenanteil, 2,5 m auf 5 km). Sonst springen Autos nebeneinander hin und her.</summary>
    private const double Margin = 0.0005;
    /// <summary>So lange darf die Rundenzahl von iRacing der eigenen Zählung widersprechen</summary>
    private const double Patience = 3;

    private sealed class Car
    {
        public double? At, Way, Doubt, Held;
        public int? HeldLap;
        public bool Finished;
        public double Progress => Finished ? Math.Floor(Way ?? -1) : Way is { } w && Held is { } h ? Math.Min(w, h) : Way ?? -1;
    }

    private readonly Dictionary<int, Car> _cars = [];
    private readonly Dictionary<string, List<int>> _order = [];
    private int _state;

    /// <summary>false = es gelten die Plätze von iRacing: vor dem Start, nach dem Rennen oder ohne Angaben zum Rennstand</summary>
    public bool Live { get; private set; }

    public void Reset()
    {
        _cars.Clear();
        _order.Clear();
        (_state, Live) = (0, false);
    }

    /// <summary>Gefahrene Runden samt Anteil der laufenden, vor der Startlinie negativ</summary>
    public double Progress(int car) => _cars.GetValueOrDefault(car)?.Progress ?? -1;

    /// <summary>Die Autos einer Klasse, vorn zuerst</summary>
    public IReadOnlyList<int> Of(string carClass) => _order.GetValueOrDefault(carClass) ?? [];

    public void Update(ITelemetry t, ILookup<string, int> classes)
    {
        int[] cars = [.. classes.SelectMany(c => c)];
        int state = (int)(t.Get("SessionState") ?? 0);
        double now = t.Get("SessionTime") ?? 0;
        foreach (int i in cars)
        {
            if (!_cars.TryGetValue(i, out Car? c)) _cars[i] = c = new();
            double before = Math.Floor(c.Way ?? double.MaxValue);
            Move(c, t, i, now);
            if (state != Checkered) c.Finished = false;
            else if (_state == Checkered && Math.Floor(c.Way ?? -1) > before) c.Finished = true;        // ab jetzt zählt nur noch die Zieldurchfahrt
        }
        if (state == Checkered && _state == Racing)
        {
            // Der Führende ist gerade im Ziel, mit ihm alle, die in seiner Runde schon über die Linie sind.
            double lap = cars.Max(i => Math.Floor(_cars[i].Way ?? -1));
            foreach (int i in cars) if (_cars[i].Way is { } w && Math.Floor(w) == lap && w - lap < 0.1) _cars[i].Finished = true;
        }
        Live = state == Racing || (state == Checkered && (_state == Racing || Live));
        _state = state;
        if (!Live) _order.Clear();
        else foreach (var c in classes) Sort(t, _order.TryGetValue(c.Key, out List<int>? order) ? order : _order[c.Key] = [], [.. c]);
    }

    private static void Move(Car c, ITelemetry t, int i, double now)
    {
        int lap = (int)(t.Get("CarIdxLapCompleted", i) ?? -1);
        if (c.HeldLap != lap) c.Held = null;
        if (t.Get("CarIdxLapDistPct", i) is not (>= 0 and var at))
        {
            // Auto ist weg (Garage, Verbindung, Abschleppen): bleibt, wo es war
            c.At = null;
            c.Way ??= lap >= 0 ? lap : null;
            return;
        }
        // In der Startaufstellung stehen die Autos vor der Linie, also vor Runde 0.
        double told = lap <= 0 && t.Get("CarIdxLap", i) == 0 && at > 0.5 ? at - 1 : Math.Max(0, lap) + at;
        double step = c.At is { } last ? at - last - Math.Round(at - last) : 1;
        if (Math.Abs(step) < 0.1) c.Way += step;
        else
        {
            // Neu, wieder da oder versetzt. Wer in die Box geschleppt wird, gewinnt dadurch keine Strecke.
            if (c.Way is { } way && (t.Get("CarIdxOnPitRoad", i) is > 0 || t.Get("CarIdxTrackSurface", i) == 1)) (c.Held, c.HeldLap) = (c.Held ?? way, lap);
            (c.Way, c.Doubt) = (told, null);
        }
        c.At = at;
        if (Math.Abs(c.Way!.Value - told) < 0.5 || now < c.Doubt || now - c.Doubt >= Patience) (c.Way, c.Doubt) = (told, null);
        else c.Doubt ??= now;
        if (c.Way <= c.Held) c.Held = null;
    }

    private void Sort(ITelemetry t, List<int> order, int[] cars)
    {
        if (order.Count == 0)
            order.AddRange(cars.OrderByDescending(Progress).ThenBy(i => t.Get("CarIdxPosition", i) is > 0 and var p ? p : double.MaxValue));
        else
        {
            order.RemoveAll(i => !cars.Contains(i));
            order.AddRange(cars.Except(order).ToList());
        }
        // Vom bisherigen Stand aus nur dort tauschen, wo ein Auto wirklich vorbei ist
        for (bool again = true; again;)
        {
            again = false;
            for (int k = 1; k < order.Count; k++)
            {
                if (Progress(order[k]) <= Progress(order[k - 1]) + Margin) continue;
                (order[k], order[k - 1], again) = (order[k - 1], order[k], true);
            }
        }
    }
}
