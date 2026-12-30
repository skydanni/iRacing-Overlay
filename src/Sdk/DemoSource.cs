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
    /// <summary>Fester Zeitverlust eines Boxenstopps in Sekunden, 0 = automatisch</summary>
    int PitLoss { set; }
    /// <summary>Streckenkarte in der nächsten sauberen Runde neu aufzeichnen</summary>
    void RecordTrackAgain();
    /// <summary>Befehle an iRacings Boxenmenü. Wirkt nur, wenn der Fahrer im Auto sitzt.</summary>
    void Send(IReadOnlyList<PitCommand> commands);
}

/// <summary>Demo-Daten mit denselben Formeln wie Source.snapshot im Python-Skript.</summary>
public sealed class DemoSource : ICarSource
{
    private readonly long _start = Stopwatch.GetTimestamp();
    private string _deltaRef = "own";
    private int _pitLoss;
    private Tables? _tables;
    private double _tablesAt;

    public string DeltaRef { set => _deltaRef = value; }
    public int PitLoss { set => _pitLoss = value; }
    public void RecordTrackAgain() { }
    public void Send(IReadOnlyList<PitCommand> commands) { }

    public CarFrame Read()
    {
        double t = Stopwatch.GetElapsedTime(_start).TotalSeconds;
        if (_tables is null || t - _tablesAt >= 0.25) (_tables, _tablesAt) = (TablesAt(t), t);
        return At(t) with { DeltaRef = _deltaRef, Tables = _tables, Around = AroundAt(t, _pitLoss) };
    }

    /// <summary>Beispiel zum Verschieben: Auch Radar, Flagge und Vorfall haben immer etwas zu zeigen.</summary>
    public CarFrame Example()
    {
        CarFrame f = Read();
        Surroundings a = f.Around!;
        return f with { Around = a with { Flag = a.Flag ?? new("YELLOW", true), Incident = a.Incident ?? AroundAt(5).Incident } };
    }

    /// <summary>Erfundene Teststrecke (Vorlage: demo_track)</summary>
    private static readonly MapPoint[] Track = [.. Enumerable.Range(0, TrackMapper.Points).Select(k =>
    {
        double a = 2 * Math.PI * k / TrackMapper.Points, r = 1 + 0.35 * Math.Sin(2 * a) + 0.15 * Math.Cos(3 * a);
        return new MapPoint(r * Math.Cos(a) * 1.6, r * Math.Sin(a));
    })];

    /// <summary>Karte, Radar, Flagge und Vorfall (Vorlage: Demo-Zweige von trackmap, radar, flags, incident)</summary>
    public static Surroundings AroundAt(double t, int pitLoss = 0)
    {
        static double Wrap(double v) => v - Math.Floor(v);
        TrackCar[] cars = [.. Enumerable.Range(0, 14).Select(i => new TrackCar(Wrap(0.11 * i + t / 90 * (1 - 0.01 * i)), i + 1, i == 5, new[] { "#e5534b", "#539bf5", "#d4a72c" }[i % 3]))];
        double me = cars[5].At, loss = pitLoss > 0 ? pitLoss : 24;
        var track = new TrackView
        {
            Shape = Track, Cars = cars, Box = (Wrap(me - (loss + 2) / 90), Wrap(me - (loss - 2) / 90)), Loss = loss, Split = pitLoss > 0 ? null : (20, 4),
        };

        double ahead = 9 * Math.Sin(t * 0.5);
        bool red = Math.Abs(ahead) < 3, side = Math.Abs(ahead) < 6;
        string near = red ? Radar.Red : Radar.Yellow;
        var radar = new Radar(null, side ? near : null, [new(1, side ? 2 : 1, ahead, near), new(2, 1, -11 + 2 * Math.Sin(t), Radar.Grey)]);

        string? flag = new[] { "GREEN", "YELLOW", "BLUE", "CHECKERED", "REPAIR", null }[(int)(t / 3) % 6];
        double since = t % 24, my = Wrap(t / 90), distance = Math.Max(15, 520 - since * 28);
        return new(track, radar, flag is null ? null : new(flag, flag is "YELLOW" or "BLUE" or "CHECKERED"), since > 18 ? null : new()
        {
            Place = 9, Number = "33", Name = "M. Weber", Class = "GT3", ClassColor = "#d4a72c", MyPlace = 6, Distance = distance, Status = "OFF TRACK", Material = "GRAVEL", Duration = since,
            Mine = my, His = Wrap(my + distance / 4000), TrackLength = 4000,
        });
    }

    CarFrame? ICarSource.Read() => Read();

    public void Dispose() { }

    private static readonly (string Class, string Color, (int Gain, string Car, string Number, string Name, int Rating, int Change, string License)[] Rows)[] Field =
    [
        ("GTP", "#e5534b",
        [
            (0, "Porsche 963", "85", "Lena Hoffmann", 3271, 76, "A 4.21"), (-1, "Porsche 963", "76", "Marco Bellini", 4763, -9, "A 4.21"),
            (-2, "Porsche 963", "55", "Jonas Kraft", 2944, -14, "A 4.21"), (0, "BMW M Hybrid V8", "74", "Pierre Lambert", 2572, -52, "A 4.21"),
        ]),
        ("LMP2", "#539bf5",
        [
            (2, "Dallara P217", "75", "Sam Whitfield", 3491, 78, "C 2.53"), (-1, "Dallara P217", "39", "Erik Lindqvist", 4528, 2, "C 2.53"),
            (1, "Dallara P217", "73", "Tomás Herrera", 3222, -13, "B 3.10"), (-1, "Dallara P217", "14", "Kai Wendt", 3344, -66, "A 4.21"),
        ]),
        ("GT3", "#d4a72c",
        [
            (0, "Ferrari 296 GT3", "89", "Luca Moreau", 1178, 117, "C 2.53"), (1, "Porsche 911 GT3 R", "40", "Felix Brandt", 2396, 39, "B 3.10"),
            (-1, "Lamborghini Temerario GT3", "75", "Niklas Auer", 3096, -14, "A 2.97"), (0, "Ferrari 296 GT3", "38", "DU", 2485, -30, "A 4.21"),
            (-1, "Porsche 911 GT3 R", "21", "Ben Carter", 2535, -65, "C 2.53"), (-2, "Porsche 911 GT3 R", "45", "Oskar Nyberg", 1117, -46, "A 2.97"),
        ]),
    ];

    /// <summary>Lizenzfarben wie in iRacing. In der Vorlage passten Buchstabe und Farbe in den Demo-Daten nicht zusammen.</summary>
    private static License Lic(string text, int rating) => new(text, text[0] switch { 'A' => "#0153db", 'B' => "#00c702", _ => "#feec04" }, rating);

    /// <summary>Beispiel-Tabellen (Vorlage: demo_standings und die Demo-Zweige von relative, weather, info)</summary>
    public static Tables TablesAt(double t)
    {
        int index = 0;
        var classes = Field.Select((c, ci) => new ClassTable(c.Class, c.Color, Rating.StrengthOfField(c.Rows.Select(r => r.Rating)), 3, 45, false,
        [
            .. c.Rows.Select((r, i) => new StandingsRow
            {
                Index = index++, Position = i + 1, Gain = r.Gain, Car = r.Car, Number = r.Number, Name = r.Name, License = Lic(r.License, r.Rating),
                RatingChange = r.Change, TyreLaps = (int)(t / 20) % 9 + i + 1, Gap = i == 0 ? 0 : i * 1.37 + 0.1 * Math.Sin(t + i + 1),
                Best = 103.2 + ci * 8 + (i + 1) * 0.31, Last = 104.0 + ci * 8 + (i + 1) * 0.4,
                Status = (ci, i) switch { (0, 2) => "PIT", (1, 3) => "TOW", _ => "" }, Stand = (ci, i) == (0, 2) ? 8.5 : null, Me = (ci, i) == (2, 3),
            }),
        ])).ToList();

        string[] names = ["Lena Hoffmann", "Marco Bellini", "Jonas Kraft", "DU", "Sam Whitfield", "Erik Lindqvist", "Tomás Herrera"];
        var near = names.Select((name, k) => new RelativeRow
        {
            Position = 9 + k, Number = (20 + k * 7).ToString(System.Globalization.CultureInfo.InvariantCulture), Name = name, Me = k == 3,
            Badge = k == 1 ? "OUT" : k == 5 ? "FLAG" : "", Flag = k == 5 ? "BLACK" : null,
            License = Lic(new[] { "A 4.12", "B 2.84", "C 3.41" }[k % 3], 1500 + k * 230), ClassColor = "#d4a72c",
            Gap = k == 3 ? null : (3 - k) * 1.7 + 0.2 * Math.Sin(t + k), Laps = k == 0 ? 1 : k == 6 ? -1 : 0,
        }).ToList();
        return new(new("RACE", 4492 - t, true, classes), new(true, false, near), new(1, 0, 0, 19, 27.5, 0.58) { Rubber = 5 },
            new("TRAINING", 6953 - t, 1400, 0, 17, "fixed", false, true));
    }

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
