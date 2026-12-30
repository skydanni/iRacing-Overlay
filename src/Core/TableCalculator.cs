namespace IRacingOverlay.Core;

/// <summary>Berechnet Rangliste, Relative, Wetter und Infoleiste (Vorlage: standings, relative, weather, info).</summary>
public sealed class TableCalculator
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["race"] = "RACE", ["practice"] = "TRAINING", ["open practice"] = "TRAINING", ["lone practice"] = "TRAINING",
        ["offline testing"] = "TESTFAHRT", ["lone qualify"] = "QUALIFYING", ["open qualify"] = "QUALIFYING", ["qualify"] = "QUALIFYING",
        ["warmup"] = "WARMUP", ["time trial"] = "TIME TRIAL",
    };

    private readonly CarHistory _history = new();
    private readonly RaceOrder _order = new();
    private (double?, double?, string?) _session;

    public void Reset()
    {
        _history.Reset();
        _order.Reset();
    }

    /// <param name="ownBest">Bestzeit des Fahrers, Ersatz für die geschätzte Rundenzeit</param>
    public Tables Update(ITelemetry t, double? ownBest)
    {
        SessionNode info = t.Session, session = info["SessionInfo"]["Sessions"][(int)(t.Get("SessionNum") ?? -1)];
        var key = (t.Get("SessionNum"), t.Get("SessionUniqueID"), info["WeekendInfo"]["SubSessionID"].Text);
        if (key != _session)
        {
            Reset();
            _session = key;
        }
        string type = (session["SessionType"].Text ?? "").Trim();
        string label = Labels.GetValueOrDefault(type.ToLowerInvariant()) ?? (type.Length > 0 ? type.ToUpperInvariant() : "SESSION");
        bool race = type.Equals("race", StringComparison.OrdinalIgnoreCase);
        List<Driver> drivers = ReadDrivers(t, info);
        // Eigener Boxenservice: fehlen die Werte bei einem Auto, gilt die Regel für Gegner
        TyreService? service = t.Get("PitSvFlags") is { } flags && t.Get("PitstopActive") is { } active
            ? new(active > 0, (int)flags, t.Get("IsOnTrack") is > 0, race) : null;
        foreach (Driver d in drivers) _history.Update(d, t.Get("SessionTime"), d.Me ? service : null);
        if (race && drivers.Count > 0) _order.Update(t, drivers.ToLookup(d => d.ClassId, d => d.Index));

        Standings? standings = drivers.Count > 0 ? BuildStandings(t, info, session, label, race, drivers) : null;
        return new(standings, BuildRelative(t, info, race, drivers, standings, ownBest), ReadWeather(t, info) with { Rubber = ReadRubber(info["SessionInfo"]["Sessions"], (int)(t.Get("SessionNum") ?? -1)) }, ReadInfo(t, info, label, drivers));
    }

    /// <summary>Ein Teilnehmer mit seinen Live-Werten</summary>
    private sealed record Driver(int Index, SessionNode Data, bool Me)
    {
        public string ClassId => Data["CarClassID"].Text ?? "";
        public string ClassColor => Palette.From(Data["CarClassColor"].Text);
        public string Number => Data["CarNumber"].Text ?? "";
        public string Name => Data["UserName"].Text ?? "";
        public int Rating => (int)(Data["IRating"].Number ?? 0);
        public License License => new((Data["LicString"].Text ?? "") is { Length: > 7 } s ? s[..7] : Data["LicString"].Text ?? "",      // "WC 3.47", die Vorlage schnitt nach 6 ab
            Palette.From(Data["LicColor"].Text, License.Unknown), Rating);

        public int? Lap { get; init; }
        /// <summary>Streckenposition 0 bis 1, null = nicht auf der Strecke</summary>
        public double? Distance { get; init; }
        /// <summary>-1 weg, 0 neben der Strecke, 1 Boxenplatz, 2 Boxeneinfahrt, 3 Strecke</summary>
        public int Surface { get; init; }
        public bool OnPitRoad { get; init; }
        public bool WetTyres { get; init; }
    }

    private static List<Driver> ReadDrivers(ITelemetry t, SessionNode info)
    {
        int? me = (int?)t.Get("PlayerCarIdx");
        var list = new List<Driver>();
        foreach (SessionNode d in info["DriverInfo"]["Drivers"].Items)
        {
            if (d["CarIdx"].Number is not { } n || Set(d["CarIsPaceCar"]) || Set(d["IsSpectator"]) || d["UserID"].Number == -1) continue;
            int i = (int)n;
            list.Add(new(i, d, i == me)
            {
                Lap = (int?)t.Get("CarIdxLapCompleted", i),
                Distance = t.Get("CarIdxLapDistPct", i) is >= 0 and var p ? p : null,
                Surface = (int)(t.Get("CarIdxTrackSurface", i) ?? -1),
                OnPitRoad = t.Get("CarIdxOnPitRoad", i) is > 0,
                WetTyres = t.Get("CarIdxTireCompound", i) == 1,
            });
        }
        return list;
    }

    private static bool Set(SessionNode n) => n.Number is { } v && v != 0;

    private static double? Positive(double? v) => v is > 0 ? v : null;

    private Standings BuildStandings(ITelemetry t, SessionNode info, SessionNode session, string label, bool race, List<Driver> drivers)
    {
        // Ergebnisliste: Ersatz, falls die Live-Werte für andere Autos fehlen
        Dictionary<int, SessionNode> results = ByCar(session["ResultsPositions"]), grid = ByCar(info["QualifyResultsInfo"]["Results"]);
        double? remain = t.Get("SessionTimeRemain"), lapSeconds = Positive(info["DriverInfo"]["DriverCarEstLapTime"].Number);
        int? fixedLaps = session["SessionLaps"].Number is > 0 and var n ? (int)n : null;

        // Im laufenden Rennen zählt die gefahrene Strecke. iRacing und die Vorlage ändern die Plätze nur an der Ziellinie.
        bool moving = race && _order.Live;
        var classes = new List<ClassTable>();
        foreach (var group in drivers.GroupBy(d => d.ClassId))
        {
            List<int> order = [.. moving ? _order.Of(group.Key) : []];
            var cars = group.Select(d =>
            {
                SessionNode result = results.GetValueOrDefault(d.Index) ?? SessionNode.Empty;
                int? live = (int?)Positive(t.Get("CarIdxClassPosition", d.Index));
                int? told = live ?? (int?)Positive(result["ClassPosition"].Number + 1);
                if (moving) live = order.IndexOf(d.Index) + 1;
                int? start = (int?)grid.GetValueOrDefault(d.Index)?["ClassPosition"].Number + 1;
                return new
                {
                    Driver = d,
                    Position = moving ? live : told,
                    Told = told,
                    Progress = moving ? _order.Progress(d.Index) : (d.Lap ?? -1) + (d.Distance ?? 0),
                    Time = d.Distance is null ? null : t.Get("CarIdxEstTime", d.Index),
                    F2 = t.Get("CarIdxF2Time", d.Index),
                    Row = new StandingsRow
                    {
                        Index = d.Index, Car = d.Data["CarScreenName"].Text ?? "", Number = d.Number, Name = d.Name, License = d.License, Me = d.Me,
                        Gain = race ? start - live : null,
                        WetTyres = d.WetTyres,
                        TyreLaps = d.Lap is >= 0 and var lap ? Math.Max(0, lap - _history.TyresSince(d.Index)) : null,
                        Best = Positive(t.Get("CarIdxBestLapTime", d.Index)) ?? Positive(result["FastestTime"].Number),
                        Last = Positive(t.Get("CarIdxLastLapTime", d.Index)) ?? Positive(result["LastTime"].Number),
                        Status = _history.Towed(d.Index) ? "TOW" : d.OnPitRoad ? "PIT" : "",
                        Stand = _history.StandTime(d.Index),
                    },
                };
            }).ToList();
            // Autos ohne Platz hinter alle mit Platz, nach gefahrener Strecke
            cars = [.. cars.Where(c => c.Position is not null).OrderBy(c => c.Position), .. cars.Where(c => c.Position is null).OrderByDescending(c => c.Progress)];
            int ranked = cars.Count(c => c.Position is not null);
            int[] positions = [.. cars.Select((c, i) => c.Position ?? Math.Max(ranked, 0) + 1 + i - ranked)];
            int[]? changes = race ? Rating.Changes([.. cars.Select((c, i) => (c.Driver.Rating, positions[i]))]) : null;

            var lead = cars[0];
            double?[] gaps = [.. cars.Select((c, i) => i == 0 ? 0 : race ? (c.F2 is > 0 ? c.F2 - (lead.F2 ?? 0) : null) : c.Row.Best - lead.Row.Best)];
            if (moving)
                for (int i = 1; i < cars.Count; i++)
                {
                    // Auch die Abstände stammen von iRacing. Passen sie nach einem Überholen nicht zur Reihenfolge, zählt wie im Relative
                    // der Abstand zum Auto davor.
                    var (c, before) = (cars[i], cars[i - 1]);
                    if (!(c.Told < before.Told) && !(gaps[i] < gaps[i - 1])) continue;
                    double? behind = before.Time - c.Time;
                    if (behind < 0 && c.Driver.Distance > before.Driver.Distance) behind += lapSeconds;
                    gaps[i] = behind is >= 0 && c.Progress > before.Progress - 1 ? gaps[i - 1] + behind : null;
                }
            StandingsRow[] rows = [.. cars.Select((c, i) => c.Row with
            {
                Position = positions[i],
                RatingChange = changes?[i],
                Gap = gaps[i],
                LapsDown = race && i > 0 ? Math.Max(0, (int)(lead.Progress - c.Progress)) : 0,
            })];

            int? laps = fixedLaps;
            bool estimated = false;
            if (laps is null && remain is > 0 and < 1e5 && (lead.Row.Last ?? lead.Row.Best) is { } lapTime)
                (laps, estimated) = ((int)Math.Ceiling(lead.Progress + remain.Value / lapTime), true);
            SessionNode first = cars.MinBy(c => drivers.IndexOf(c.Driver))!.Driver.Data;
            classes.Add(new(first["CarClassShortName"].Text is { Length: > 0 } name ? name : "Klasse", Palette.From(first["CarClassColor"].Text),
                Rating.StrengthOfField(cars.Select(c => c.Driver.Rating)), cars.Max(c => c.Driver.Lap ?? 0) + 1, laps, estimated, rows));
        }
        return new(label, remain, race, [.. classes.OrderBy(c => c.Rows.Min(r => r.Best) ?? double.MaxValue)]);
    }

    private static Dictionary<int, SessionNode> ByCar(SessionNode list)
    {
        var map = new Dictionary<int, SessionNode>();
        foreach (SessionNode n in list.Items)
            if (n["CarIdx"].Number is { } i) map[(int)i] = n;
        return map;
    }

    private Relative BuildRelative(ITelemetry t, SessionNode info, bool race, List<Driver> drivers, Standings? standings, double? ownBest)
    {
        bool multi = standings?.Multiclass ?? false;
        if (drivers.Find(d => d.Me) is not { Distance: { } mine } me) return new(race, multi, []);

        double lapTime = Positive(info["DriverInfo"]["DriverCarEstLapTime"].Number) ?? Positive(ownBest) ?? 100;
        double myTime = t.Get("CarIdxEstTime", me.Index) ?? 0, myProgress = (me.Lap ?? 0) + mine;
        var near = new List<(double Ahead, double Gap, Driver Driver)>();
        foreach (Driver d in drivers)
        {
            if (d.Distance is not { } p || d.Surface == -1) continue;
            double ahead = p - mine + 0.5;
            ahead = ahead - Math.Floor(ahead) - 0.5;        // + = vor dem Fahrer auf der Strecke
            double gap = (t.Get("CarIdxEstTime", d.Index) ?? 0) - myTime;
            // Liegt die Ziellinie dazwischen, eine Runde ausgleichen. Die Vorlage entschied das am Vorzeichen des Abstands
            // und zeigte bei Autos direkt daneben (z. B. in der Box) manchmal eine ganze Runde.
            if (p - mine < -0.5) gap += lapTime;
            else if (p - mine > 0.5) gap -= lapTime;
            near.Add((ahead, gap, d));
        }
        near = [.. near.OrderByDescending(n => n.Ahead)];
        int at = near.FindIndex(n => n.Driver.Me);
        if (at < 0) return new(race, multi, []);

        // Platz wie in den Standings, damit beide immer dasselbe zeigen
        var positions = standings!.Classes.SelectMany(c => c.Rows).ToDictionary(r => r.Index, r => r.Position);
        return new(race, multi, [.. near.Skip(Math.Max(0, at - 3)).Take(at + 4 - Math.Max(0, at - 3)).Select(n =>
        {
            Driver d = n.Driver;
            long flags = (long)(t.Get("CarIdxSessionFlags", d.Index) ?? 0);
            return new RelativeRow
            {
                Position = positions.GetValueOrDefault(d.Index) is > 0 and var pos ? pos : null,
                Number = d.Number, Name = d.Name, License = d.License, WetTyres = d.WetTyres, Me = d.Me, ClassColor = d.ClassColor,
                Badge = d.OnPitRoad ? "PIT" : _history.PitExitLap(d.Index) is { } exit && exit == d.Lap ? "OUT" : "",
                Flag = (flags & 0x20000) != 0 ? "DSQ" : (flags & 0x10000) != 0 ? "BLACK" : (flags & 0x100000) != 0 ? "REPAIR"
                    : (flags & 0x80000) != 0 ? "WARN" : (flags & 0x20) != 0 ? "BLUE" : null,
                Gap = d.Me ? null : n.Gap,
                Laps = (int)Math.Round((d.Lap ?? 0) + d.Distance!.Value - myProgress - n.Ahead),
            };
        })]);
    }

    /// <summary>Bei "carry over" geht es mit dem Gummi der Session davor weiter. Dann gilt die letzte Angabe, die eine Stufe nennt.</summary>
    private static int? ReadRubber(SessionNode sessions, int current)
    {
        for (int i = current; i >= 0; i--)
        {
            string text = (sessions[i]["SessionTrackRubberState"].Text ?? "").Trim().ToLowerInvariant();
            if (Array.IndexOf(GripView.Reported, text) is >= 0 and var level) return level + 1;
            if (text != "carry over") return null;
        }
        return null;
    }

    private static Weather ReadWeather(ITelemetry t, SessionNode info) => new(
        (int)(t.Get("TrackWetness") ?? 0), t.Get("Precipitation"),
        double.TryParse(info["WeekendInfo"]["TrackPrecipitation"].Text?.Replace("%", "").Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double chance) ? chance / 100 : null,
        t.Get("AirTemp"), t.Get("TrackTempCrew") ?? t.Get("TrackTemp"), t.Get("RelativeHumidity"));

    private static SessionInfo ReadInfo(ITelemetry t, SessionNode info, string label, List<Driver> drivers)
    {
        string? mine = drivers.Find(d => d.Me)?.ClassId;
        return new(label, t.Get("SessionTimeRemain"),
            Rating.StrengthOfField(drivers.Where(d => mine is null || d.ClassId == mine).Select(d => d.Rating)),
            (int?)(t.Get("PlayerCarMyIncidentCount") ?? t.Get("PlayerCarDriverIncidentCount")),
            (int?)info["WeekendInfo"]["WeekendOptions"]["IncidentLimit"].Number,
            info["DriverInfo"]["DriverSetupName"].Text is { Length: > 0 } setup ? setup : "–", Set(info["DriverInfo"]["DriverSetupIsModified"]),
            t.Get("PlayerCarInPitStall") is > 0 || t.Get("IsInGarage") is > 0);
    }

    /// <summary>Merkt sich pro Auto den letzten Boxenausgang, die Standzeit und ob es abgeschleppt wird (Vorlage: StandingsTracker).</summary>
    private sealed class CarHistory
    {
        private sealed class Car
        {
            public readonly TyreWatch Tyres = new();
            public int? ExitLap;
            public bool WasOnPitRoad, WasOnTrack, Tow;
            public double? StallStart, Stand;
        }

        private readonly Dictionary<int, Car> _cars = [];

        public void Reset() => _cars.Clear();
        public int? PitExitLap(int i) => _cars.GetValueOrDefault(i)?.ExitLap;
        public int TyresSince(int i) => _cars.GetValueOrDefault(i)?.Tyres.Since ?? 0;
        public bool Towed(int i) => _cars.GetValueOrDefault(i)?.Tow ?? false;
        public double? StandTime(int i) => _cars.GetValueOrDefault(i)?.Stand;

        public void Update(Driver d, double? sessionTime, TyreService? service)
        {
            if (!_cars.TryGetValue(d.Index, out Car? c)) _cars[d.Index] = c = new();
            if (c.WasOnPitRoad && !d.OnPitRoad) c.ExitLap = d.Lap ?? -1;
            c.Tyres.Update(new(d.Lap, d.OnPitRoad, d.Surface == 1, d.Surface != -1, d.WetTyres, service));
            c.WasOnPitRoad = d.OnPitRoad;
            if (d.Surface == 1)
            {
                c.StallStart ??= sessionTime;
                c.Stand = sessionTime - c.StallStart ?? c.Stand;
                c.Tow = false;
            }
            else c.StallStart = null;
            bool driving = d.Surface is 0 or 2 or 3;
            if (d.Surface == -1 && c.WasOnTrack && !d.OnPitRoad) c.Tow = true;  // vom Streckenrand verschwunden
            else if (driving || d.OnPitRoad) c.Tow = false;
            c.WasOnTrack = driving || (d.Surface == -1 && c.Tow);
        }
    }
}

/// <summary>Bekannte Community-Formeln rund ums iRating (Vorlage: sof, ir_changes). Nur Prognose.</summary>
public static class Rating
{
    private static readonly double Base = 1600 / Math.Log(2);

    public static double? StrengthOfField(IEnumerable<int> ratings)
    {
        int[] r = [.. ratings.Select(x => Math.Max(1, x))];
        return r.Length == 0 ? null : Base * Math.Log(r.Length / r.Sum(x => Math.Exp(-x / Base)));
    }

    /// <summary>Voraussichtliche Änderung für alle Starter einer Klasse</summary>
    public static int[] Changes(IReadOnlyList<(int Rating, int Position)> field)
    {
        double n = field.Count;
        if (n < 2) return new int[field.Count];
        double[] e = [.. field.Select(f => Math.Exp(-Math.Max(1, f.Rating) / Base))];      // 0 (KI-Fahrer) ergäbe 0/0
        return [.. field.Select((f, i) =>
        {
            double expected = e.Sum(b => (1 - e[i]) * b / ((1 - b) * e[i] + (1 - e[i]) * b)) - 0.5;
            return (int)Math.Round((n - f.Position - expected - (n / 2 - f.Position) / 100) * 200 / n);
        })];
    }
}