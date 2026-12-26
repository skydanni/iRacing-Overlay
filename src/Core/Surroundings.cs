namespace IRacingOverlay.Core;

/// <summary>Karte, Radar, Flagge und Vorfall. Wird bei jedem Messpunkt neu berechnet. null = gerade nichts zu zeigen.</summary>
public sealed record Surroundings(TrackView Track, Radar? Radar = null, FlagState? Flag = null, Incident? Incident = null);

/// <summary>Daten der Streckenkarte (Vorlage: Source.trackmap)</summary>
public sealed record TrackView
{
    /// <summary>Streckenform, gleichmäßig über die Runde verteilt. null = noch nicht aufgezeichnet</summary>
    public IReadOnlyList<MapPoint>? Shape { get; init; }
    /// <summary>Fortschritt der Aufzeichnung, null = noch nicht begonnen</summary>
    public string? Message { get; init; }
    public IReadOnlyList<TrackCar> Cars { get; init; } = [];
    public bool Multiclass { get; init; }
    /// <summary>Wo der Fahrer nach einem Boxenstopp jetzt herauskäme (Streckenanteile von, bis)</summary>
    public (double From, double To)? Box { get; init; }
    /// <summary>Geschätzter Zeitverlust in Sekunden</summary>
    public double? Loss { get; init; }
    /// <summary>Davon Boxengasse und Service, null bei festem Zeitverlust</summary>
    public (double Lane, double Service)? Split { get; init; }
}

public readonly record struct MapPoint(double X, double Y);

/// <param name="At">Streckenanteil 0 bis 1</param>
public sealed record TrackCar(double At, int? Place, bool Me, string Color);

/// <param name="Left">Farbe der linken Spur, null = frei</param>
public sealed record Radar(string? Left, string? Right, IReadOnlyList<RadarCar> Cars)
{
    public const string Red = "#e5534b", Yellow = "#d4a72c", Grey = "#9aa0a8";
    /// <summary>Meter nach vorn und hinten</summary>
    public const double Range = 14;
}

/// <param name="Lane">0 = links, 1 = eigene Spur, 2 = rechts</param>
/// <param name="Ahead">Meter, + = vor dem Fahrer</param>
public sealed record RadarCar(int Lane, double Ahead, string Color);

/// <param name="Name">GREEN, YELLOW, CAUTION, RED, WHITE, CHECKERED, BLUE, DEBRIS, BLACK, REPAIR, FURLED oder DSQ</param>
public sealed record FlagState(string Name, bool Waving);

/// <summary>Auto voraus neben der Strecke oder sehr langsam</summary>
public sealed record Incident
{
    public int? Place { get; init; }
    public string Number { get; init; } = "";
    public string Name { get; init; } = "";
    public string Class { get; init; } = "";
    /// <summary>Meter voraus</summary>
    public double Distance { get; init; }
    /// <summary>OFF TRACK, STOPPED oder SLOW</summary>
    public string Status { get; init; } = "";
    public string Material { get; init; } = "";
    /// <summary>Sekunden</summary>
    public double Duration { get; init; }
    /// <summary>Streckenanteile des Fahrers und des anderen Autos</summary>
    public double Mine { get; init; }
    public double His { get; init; }
    /// <summary>Meter</summary>
    public double TrackLength { get; init; }
}

/// <summary>Berechnet Karte, Radar, Flagge und Vorfall (Vorlage: trackmap, radar, flags, incident)</summary>
public sealed class SurroundingsCalculator
{
    private const int MaxCars = 64;
    private const double IncidentRange = 800;

    private static readonly (long Bit, string Name)[] FlagOrder =
    [
        (0x20000, "DSQ"), (0x10000, "BLACK"), (0x100000, "REPAIR"), (0x80000, "FURLED"), (0x10, "RED"), (0x1, "CHECKERED"), (0x2, "WHITE"),
        (0x8000, "CAUTION"), (0x4000, "CAUTION"), (0x100, "YELLOW"), (0x8, "YELLOW"), (0x40, "DEBRIS"), (0x20, "BLUE"),
    ];

    private static readonly (int To, string Name)[] Materials =
    [
        (0, ""), (4, "ASPHALT"), (6, "CONCRETE"), (8, "DIRT"), (10, "PAINT"), (14, "KERB"), (18, "GRASS"), (22, "DIRT"), (23, "SAND"),
        (25, "GRAVEL"), (26, "GRASSCRETE"), (27, "ASTROTURF"),
    ];

    private sealed class Car
    {
        public double At, Time;
        public double? Kmh, Since;
    }

    private readonly Dictionary<int, Car> _cars = [];
    private SessionNode? _info;
    private double? _sessionNum, _sessionId;
    private double _length = 4000;
    private bool _solo;
    private int _side = 1;
    private double _sideAt = double.NegativeInfinity, _incidentAt;
    private double? _greenSince, _whiteSince;
    private Incident? _incident;

    /// <summary>Fester Zeitverlust eines Boxenstopps in Sekunden, 0 = automatisch</summary>
    public int PitLoss { get; set; }

    public void Reset()
    {
        _cars.Clear();
        (_info, _incident, _greenSince, _whiteSince, _side) = (null, null, null, null, 1);
    }

    /// <param name="car">schon auf demselben Stand wie die Telemetrie</param>
    /// <param name="tables">liefert Plätze, Namen und Klassen, damit alle Anzeigen dasselbe zeigen</param>
    /// <param name="now">fortlaufende Uhr in Sekunden</param>
    public Surroundings Update(ITelemetry t, CarCalculator car, Tables? tables, double now)
    {
        CheckSession(t);
        int me = (int)(t.Get("PlayerCarIdx") ?? -1);
        double? mine = At(t, me);
        return new(Track(t, car, tables?.Standings, me, mine), _solo ? null : FindRadar(t, me, mine, now), FindFlag(t, now),
            _solo ? null : FindIncident(t, tables?.Standings, me, mine, now));
    }

    private void CheckSession(ITelemetry t)
    {
        (double? num, double? id) = (t.Get("SessionNum"), t.Get("SessionUniqueID"));
        if ((num, id) != (_sessionNum, _sessionId)) Reset();
        else if (ReferenceEquals(t.Session, _info)) return;
        (_info, _sessionNum, _sessionId) = (t.Session, num, id);

        // Einzel-Qualifying und Testfahrt: Andere fahren nur als Geister.
        string type = (_info["SessionInfo"]["Sessions"][(int)(num ?? -1)]["SessionType"].Text ?? "").ToLowerInvariant();
        _solo = type.Contains("lone", StringComparison.Ordinal) || type.Contains("offline", StringComparison.Ordinal);

        string[] length = (_info["WeekendInfo"]["TrackLength"].Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _length = length.Length > 0 && double.TryParse(length[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 0
            ? v * (length.Length > 1 && length[1].StartsWith("mi", StringComparison.OrdinalIgnoreCase) ? 1609.34 : 1000) : 4000;
    }

    /// <summary>Streckenanteil eines Autos, null = nicht auf der Strecke</summary>
    private static double? At(ITelemetry t, int car) => t.Get("CarIdxLapDistPct", car) is >= 0 and var p ? p : null;

    private static double Wrap(double v) => v - Math.Floor(v);

    private TrackView Track(ITelemetry t, CarCalculator car, Standings? standings, int me, double? mine)
    {
        if (car.Mapper.Shape is not { } shape)
            return new() { Message = car.Mapper.Progress is { } p ? $"Strecke wird aufgezeichnet … {(int)(p * 100)} %" : null };

        var cars = new List<TrackCar>();
        foreach (ClassTable c in standings?.Classes ?? [])
            foreach (StandingsRow r in c.Rows)
            {
                if (At(t, r.Index) is not { } at || t.Get("CarIdxTrackSurface", r.Index) == -1) continue;
                if (r.Index != me && t.Get("CarIdxOnPitRoad", r.Index) is > 0) continue;       // Autos in der Boxengasse ausblenden
                cars.Add(new(at, r.Position > 0 ? r.Position : null, r.Index == me, c.Color));
            }

        (double lane, double service) = car.PitLoss.Estimate(t.Get("PitSvFlags"), t.Get("PitSvFuel"));
        double loss = PitLoss > 0 ? PitLoss : lane + service;
        (double, double)? box = null;
        if (mine is { } m)
        {
            if (car.Laps.TimeAt(m) is { } time) box = (car.Laps.PositionAt(time - loss - 2)!.Value, car.Laps.PositionAt(time - loss + 2)!.Value);
            // noch keine eigene Runde als Vorlage: grob über die geschätzte Rundenzeit
            else if (t.Session["DriverInfo"]["DriverCarEstLapTime"].Number is > 10 and var lap) box = (Wrap(m - (loss + 2) / lap), Wrap(m - (loss - 2) / lap));
        }
        return new()
        {
            Shape = shape, Cars = cars, Multiclass = standings?.Multiclass ?? false, Box = box, Loss = loss,
            Split = PitLoss > 0 ? null : (lane, service),
        };
    }

    private Radar? FindRadar(ITelemetry t, int me, double? mine, double now)
    {
        int reported = (int)(t.Get("CarLeftRight") ?? 0);
        if (mine is not { } m || t.Get("OnPitRoad") is > 0 || reported == 0) return null;
        // Meldung des Spotters kurz halten, damit nichts flackert
        if (reported >= 2) (_side, _sideAt) = (reported, now);
        int side = reported >= 2 || now - _sideAt < 0.25 ? _side : 1;

        var near = new List<double>();
        for (int i = 0; i < MaxCars; i++)
        {
            if (i == me || At(t, i) is not { } p || t.Get("CarIdxTrackSurface", i) is -1 or 1 || t.Get("CarIdxOnPitRoad", i) is > 0) continue;
            double ahead = (Wrap(p - m + 0.5) - 0.5) * _length;
            if (Math.Abs(ahead) <= Radar.Range) near.Add(ahead);
        }
        near = [.. near.OrderBy(Math.Abs)];

        // Die Streckenposition ist in Kurven ungenau. Für die Seiten deshalb die nächsten Autos nehmen, die iRacing als "neben dir" meldet.
        int left = side switch { 2 or 4 => 1, 5 => 2, _ => 0 }, right = side switch { 3 or 4 => 1, 6 => 2, _ => 0 };
        List<double> beside = [.. near.Where(d => Math.Abs(d) < 12)];
        List<double> lefts = [.. beside.Take(left)], rights = [.. beside.Skip(left).Take(right)];
        List<double> rest = [.. near.Skip(lefts.Count + rights.Count)];
        if (left > 0 && lefts.Count == 0) lefts.Add(0);
        if (right > 0 && rights.Count == 0) rights.Add(0);
        if (lefts.Count == 0 && rights.Count == 0 && !rest.Exists(d => Math.Abs(d) < 8)) return null;

        static string Danger(double d) => Math.Abs(d) < 3 ? Radar.Red : Radar.Yellow;
        static string? Lane(List<double> cars) => cars.Count == 0 ? null : cars.Exists(d => Math.Abs(d) < 3) ? Radar.Red : Radar.Yellow;
        return new(Lane(lefts), Lane(rights),
        [
            .. lefts.Select(d => new RadarCar(0, Math.Clamp(d, -4, 4), Danger(d))),
            .. rights.Select(d => new RadarCar(2, Math.Clamp(d, -4, 4), Danger(d))),
            .. rest.Select(d => Math.Abs(d) >= 5.2 ? d : d < 0 ? -5.2 : 5.2).Select(d => new RadarCar(1, d, Math.Abs(d) < 7 ? Radar.Yellow : Radar.Grey)),
        ]);
    }

    private FlagState? FindFlag(ITelemetry t, double now)
    {
        long f = (long)(t.Get("SessionFlags") ?? 0);
        _greenSince = (f & 0x80000004) != 0 ? _greenSince ?? now : null;
        // iRacing meldet Weiß die ganze letzte Runde. Wunsch von Daniel: nur 15 Sekunden zeigen, danach sind andere Flaggen wieder an der Reihe.
        _whiteSince = (f & 0x2) != 0 ? _whiteSince ?? now : null;
        if (now - _whiteSince >= 15) f &= ~0x2;
        foreach ((long bit, string name) in FlagOrder)
            if ((f & bit) != 0) return new(name, name is "CAUTION" or "BLUE" or "CHECKERED" or "DEBRIS" || (name == "YELLOW" && (f & 0x100) != 0));
        return now - _greenSince < 5 ? new("GREEN", true) : null;      // grün nur ein paar Sekunden zeigen
    }

    private Incident? FindIncident(ITelemetry t, Standings? standings, int me, double? mine, double now)
    {
        bool looking = mine is not null && t.Get("Speed") * 3.6 >= 40 && t.Get("OnPitRoad") is not > 0;
        (double Distance, int Car, double At, string Status, double Duration)? best = null;
        foreach (StandingsRow r in standings?.Classes.SelectMany(c => c.Rows) ?? [])
        {
            int i = r.Index;
            if (i == me || At(t, i) is not { } p) continue;
            if (!_cars.TryGetValue(i, out Car? c)) _cars[i] = c = new() { At = p, Time = now };
            if (now - c.Time is >= 0.1 and var dt)
            {
                double kmh = Math.Abs(Wrap(p - c.At + 0.5) - 0.5) * _length / dt * 3.6;
                (c.Kmh, c.At, c.Time) = (c.Kmh is { } old ? old * 0.6 + kmh * 0.4 : kmh, p, now);
            }
            double surface = t.Get("CarIdxTrackSurface", i) ?? -1;
            bool off = surface == 0, slow = surface == 3 && c.Kmh < 50;
            if ((!off && !slow) || t.Get("CarIdxOnPitRoad", i) is > 0)
            {
                c.Since = null;
                continue;
            }
            c.Since ??= now;
            double duration = now - c.Since.Value;
            if (!looking || (slow && duration < 0.5)) continue;
            double ahead = Wrap(p - mine!.Value) * _length;
            if (ahead is > 0 and <= IncidentRange && (best is null || ahead < best.Value.Distance))
                best = (ahead, i, p, off ? "OFF TRACK" : c.Kmh < 5 ? "STOPPED" : "SLOW", duration);
        }
        if (best is not { } b)
        {
            if (now - _incidentAt >= 1.5) _incident = null;     // kurz stehen lassen, damit nichts flackert
            return _incident;
        }

        ClassTable table = standings!.Classes.First(c => c.Rows.Any(r => r.Index == b.Car));
        StandingsRow row = table.Rows.First(r => r.Index == b.Car);
        string[] name = row.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string shown = name.Length > 1 ? $"{name[0][0]}. {string.Join(' ', name[1..])}" : name.FirstOrDefault() ?? "?";
        int material = (int)(t.Get("CarIdxTrackSurfaceMaterial", b.Car) ?? 0);
        _incidentAt = now;
        return _incident = new()
        {
            Place = row.Position > 0 ? row.Position : null, Number = row.Number, Name = Cut(shown, 16), Class = Cut(table.Name, 8),
            Distance = b.Distance, Status = b.Status, Duration = b.Duration, Mine = mine!.Value, His = b.At, TrackLength = _length,
            Material = b.Status == "OFF TRACK" && material > 0 ? Materials.FirstOrDefault(m => material <= m.To).Name ?? "" : "",
        };
    }

    private static string Cut(string text, int length) => text.Length > length ? text[..length] : text;
}
