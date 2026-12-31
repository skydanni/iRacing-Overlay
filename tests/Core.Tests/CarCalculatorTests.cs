using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

public sealed class CarCalculatorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("overlay-test").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Yaml = """
        ---
        WeekendInfo:
         TrackName: spa 2024 up
         TrackID: 523
         SubSessionID: 0
         WeekendOptions:
          NumStarters: 0
        SessionInfo:
         Sessions:
         - SessionNum: 0
           SessionLaps: unlimited
           ResultsPositions:
           - Position: 1
             CarIdx: 0
         - SessionNum: 1
           SessionLaps: 12
           ResultsPositions:
        DriverInfo:
         DriverCarSLShiftRPM: 7900.000
         DriverSetupName: 'mein: setup.sto'
         Drivers:
         - CarIdx: 0
           UserName: Max: "Turbo" - Müller
           CarID: 132
         - CarIdx: 1
           UserName:
           CarID: 77
        ...
        """;

    private sealed class Fake : ITelemetry
    {
        public Dictionary<string, double> Values { get; } = [];
        public SessionNode Session { get; set; } = SessionNode.Parse(Yaml);
        public double? Get(string name) => Values.TryGetValue(name, out double v) ? v : null;
    }

    [Fact]
    public void SessionDatenLesen()
    {
        SessionNode n = SessionNode.Parse(Yaml.Replace("\n", "\r\n"));
        Assert.Equal("523", n["WeekendInfo"]["TrackID"].Text);
        Assert.Equal(2, n["SessionInfo"]["Sessions"].Items.Count);
        Assert.Equal("12", n["SessionInfo"]["Sessions"][1]["SessionLaps"].Text);
        Assert.Equal(1, n["SessionInfo"]["Sessions"][0]["ResultsPositions"][0]["Position"].Number);
        Assert.Equal("mein: setup.sto", n["DriverInfo"]["DriverSetupName"].Text);
        Assert.Equal("Max: \"Turbo\" - Müller", n["DriverInfo"]["Drivers"][0]["UserName"].Text);
        Assert.Equal("77", n["DriverInfo"]["Drivers"][1]["CarID"].Text);
        Assert.Null(n["gibt"]["es"][5]["nicht"].Text);
        Assert.Null(SessionNode.Parse("")["x"].Text);
        SessionNode.Parse("- \n-\n:\n  a\n- b: 1\n x");       // kaputte Daten dürfen nicht abstürzen
    }

    [Fact]
    public void OhneWerteKeinAbsturz()
    {
        CarFrame f = new CarCalculator(_dir).Update(new Fake { Session = SessionNode.Empty }, 1);
        Assert.False(f.OnTrack);
        Assert.Equal((null, null, null, null), (f.Gear, f.Kmh, f.Delta, f.Fuel.Liters));
        DeltaView.From(f);
        FuelView.From(f.Fuel);
        LapTimesView.From(f);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void EigenesAutoAuchMitLueckenInDerFahrerliste()
    {
        string? Car(string yaml) => new CarCalculator(null).Update(new Fake { Session = SessionNode.Parse(yaml) }, 1).Car;
        const string List = " Drivers:\n - CarIdx: 0\n   CarID: 5\n - CarIdx: 7\n   CarID: 77\n";
        Assert.Equal("77", Car("DriverInfo:\n DriverCarIdx: 7\n" + List));
        Assert.Null(Car("DriverInfo:\n DriverCarIdx: 3\n" + List));
        Assert.Null(Car("DriverInfo:\n" + List));
    }

    [Fact]
    public void WerteUebernehmen()
    {
        var t = new Fake();
        foreach ((string k, double v) in new Dictionary<string, double>
        {
            ["IsOnTrack"] = 1, ["Gear"] = -1, ["Speed"] = 50, ["SessionNum"] = 1, ["PlayerCarIdx"] = 0, ["EngineWarnings"] = 0x30,
            ["Throttle"] = 0.2, ["ThrottleRaw"] = 0.9, ["Brake"] = 1, ["BrakeABSactive"] = 1, ["LapCompleted"] = -1, ["LapDistPct"] = 0.5,
            ["PlayerCarInPitStall"] = 1, ["LapCurrentLapTime"] = 12,
        }) t.Values[k] = v;
        CarFrame f = new CarCalculator(null).Update(t, 1);
        Assert.Equal((true, -1, 180.0, 7900.0, true, true, true), (f.OnTrack, f.Gear, f.Kmh, f.ShiftRpm, f.Limiter, f.AbsActive, f.Pit));
        Assert.Equal((0.9, 1.0, 12.0), (f.Throttle, f.Brake, f.LapTime));
        Assert.Equal((12, false, 0.5), (f.Fuel.RaceLaps, f.Fuel.Estimated, f.Fuel.Progress));
        Assert.Null(f.Abs);
    }

    private static CarFrame Drive(CarCalculator c, Fake t, double from, double laps, double lapTime)
    {
        CarFrame f = new();
        for (double x = 0; x < laps; x += 0.002)
        {
            double st = from + x * lapTime;
            t.Values["LapDistPct"] = (0.5 + x) % 1;
            t.Values["SessionTime"] = st;
            f = c.Update(t, st);
        }
        return f;
    }

    [Fact]
    public void BestrundeUeberlebtNeustartUndWechseltMitDerSession()
    {
        var t = new Fake { Values = { ["PlayerCarIdx"] = 0, ["SessionUniqueID"] = 4 } };
        var first = new CarCalculator(_dir);
        Assert.Null(Drive(first, t, 0, 1, 60).Delta);               // erste volle Runde läuft noch
        CarFrame f = Drive(first, t, 60, 1.2, 60);
        Assert.Equal(60, f.Best!.Value, 3);
        Assert.Equal(0, f.Delta!.Value, 3);
        Assert.Equal("test_0_523_132_0_4.json", Path.GetFileName(Assert.Single(Directory.GetFiles(_dir))));

        f = Drive(new CarCalculator(_dir), t, 200, 1, 66);          // Neustart, langsamere Runde
        Assert.Equal(60, f.Best!.Value, 3);
        Assert.InRange(f.Delta!.Value, 2.8, 3.2);                   // halbe Runde, 10 % langsamer

        t.Values["SessionNum"] = 1;
        Assert.Null(first.Update(t, 999).Best);
    }

    [Fact]
    public void NeueTestfahrtBeginntOhneAlteBestzeit()
    {
        var t = new Fake { Values = { ["PlayerCarIdx"] = 0, ["SessionUniqueID"] = 1 } };
        Drive(new CarCalculator(_dir), t, 0, 2.2, 60);
        string file = Assert.Single(Directory.GetFiles(_dir));
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-10));    // von der Testfahrt davor

        var next = new CarCalculator(_dir);
        CarFrame f = Drive(next, t, 5, 1, 70);
        Assert.Equal((null, null), (f.Best, f.Delta));
        Assert.Equal(70, Drive(next, t, 75, 1.2, 70).Best!.Value, 3);       // erste fliegende Runde, obwohl langsamer
        Assert.Equal(65, Drive(next, t, 159, 2.2, 65).Best!.Value, 3);      // schnellere ersetzt sie
    }

    [Fact]
    public void OffizielleSessionBehaeltBestzeitUndDateinamen()
    {
        var t = new Fake { Session = SessionNode.Parse(Yaml.Replace("SubSessionID: 0", "SubSessionID: 91")),
            Values = { ["PlayerCarIdx"] = 0, ["SessionUniqueID"] = 1 } };
        Drive(new CarCalculator(_dir), t, 0, 2.2, 60);
        string file = Assert.Single(Directory.GetFiles(_dir));
        Assert.Equal("91_523_132_0_1.json", Path.GetFileName(file));
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-10));
        Assert.Equal(60, Drive(new CarCalculator(_dir), t, 5, 0.1, 60).Best!.Value, 3);
    }

    [Fact]
    public void TcSchaetzung()
    {
        var t = new Fake { Values = { ["Gear"] = 3, ["Speed"] = 40, ["ThrottleRaw"] = 1, ["Throttle"] = 1, ["dcTractionControl"] = 4 } };
        var tc = new TcDetector();
        Assert.False(tc.Update(t, 0));
        t.Values["Throttle"] = 0.6;
        Assert.False(tc.Update(t, 0.2));        // kurz nach dem Schalten
        Assert.False(tc.Update(t, 1.0));        // erst ein Messpunkt
        Assert.True(tc.Update(t, 1.04));
        t.Values["Throttle"] = 1;
        Assert.True(tc.Update(t, 1.2));         // leuchtet kurz nach
        Assert.False(tc.Update(t, 1.3));
        t.Values.Remove("dcTractionControl");
        Assert.False(tc.Update(t, 2));
    }
}
