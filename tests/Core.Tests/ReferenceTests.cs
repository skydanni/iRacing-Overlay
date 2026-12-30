using System.Text.Json;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;
using Xunit;

namespace IRacingOverlay.Tests;

/// <summary>Vergleich mit Werten aus dem Python-Original (tests/referenzwerte.py).</summary>
public partial class ReferenceTests
{
    private static List<JsonElement> Load(string name) =>
        [.. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "referenz", name)).Select(l => JsonDocument.Parse(l).RootElement)];

    private static double? Num(JsonElement e, string key) =>
        e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static bool Flag(JsonElement e, string key) => e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static void Same(double? expected, double? actual, string what)
    {
        if (expected is { } a && actual is { } b) Assert.True(Math.Abs(a - b) < 1e-7, $"{what}: {a} statt {b}");
        else Assert.True(expected is null && actual is null, $"{what}: Python {expected}, C# {actual}");
    }

    private static void SameFuel(JsonElement d, FuelInfo f, string what)
    {
        Same(Num(d, "fuel"), f.Liters, what + " Tank");
        Same(Num(d, "f_cur"), f.Current, what + " aktuell");
        Same(Num(d, "f_avg"), f.Average, what + " Schnitt");
        Same(Num(d, "f_last"), f.Last, what + " letzte");
        Same(Num(d, "lap_prog"), f.Progress, what + " Fortschritt");
        Same(Num(d, "race_laps"), f.RaceLaps, what + " Runden");
        Assert.Equal(Flag(d, "race_est"), f.Estimated);
    }

    [Fact]
    public void DemoDaten()
    {
        foreach (JsonElement row in Load("demo.jsonl"))
        {
            JsonElement d = row.GetProperty("d");
            CarFrame f = DemoSource.At(row.GetProperty("t").GetDouble());
            string at = "t=" + row.GetProperty("t");
            Same(Num(d, "gear"), f.Gear, at);
            Same(Num(d, "kmh"), f.Kmh, at);
            Same(Num(d, "rpm"), f.Rpm, at);
            Same(Num(d, "shift_rpm"), f.ShiftRpm, at);
            Same(Num(d, "tc"), f.Tc, at);
            Same(Num(d, "abs_"), f.Abs, at);
            Same(Num(d, "thr"), f.Throttle, at);
            Same(Num(d, "brk"), f.Brake, at);
            Same(Num(d, "steer"), f.Steering, at);
            Same(Num(d, "best"), f.Best, at);
            Same(Num(d, "lap_cur"), f.LapTime, at);
            Same(Flag(d, "delta_ok") ? Num(d, "delta") : null, f.Delta, at);
            Same(Num(d, "trend"), f.Trend, at);
            Assert.Equal((Flag(d, "tc_on"), Flag(d, "abs_on"), Flag(d, "outlap")), (f.TcActive, f.AbsActive, f.OutLap));
            SameFuel(d, f.Fuel, at);
        }
    }

    [Fact]
    public void RundenDeltaUndVerbrauch()
    {
        var laps = new LapTracker();
        var fuel = new FuelTracker();
        int deltas = 0, crossings = 0;
        foreach (JsonElement r in Load("fahrt.jsonl"))
        {
            double? p = Num(r, "p"), st = Num(r, "st"), liters = Num(r, "fuel");
            string at = "st=" + st;
            bool? crossed = laps.Update(p, st, Flag(r, "pit"));
            fuel.Update(crossed, liters, st);
            (double? delta, double trend) = laps.Delta(st!.Value, Num(r, "official"));

            JsonElement c = r.GetProperty("crossed");
            Assert.Equal(c.ValueKind == JsonValueKind.Null ? null : c.GetBoolean(), crossed);
            Assert.Equal(Flag(r, "outlap"), laps.OutLap);
            Same(Num(r, "best"), laps.Best, at + " Bestzeit");
            Same(Num(r, "start"), laps.LapStart, at + " Rundenbeginn");
            Same(Num(r, "delta"), delta, at + " Delta");
            Same(Num(r, "trend"), trend, at + " Trend");
            SameFuel(r.GetProperty("info"), fuel.Info(liters, p, Num(r, "done"), r.GetProperty("laps").GetString(), Num(r, "remain"), laps.Best), at);
            if (delta is not null) deltas++;
            if (crossed == true) crossings++;
        }
        Assert.True(deltas > 1000 && crossings > 4, $"Testfahrt zu kurz: {deltas} Deltas, {crossings} volle Runden");
    }

    private static string[] Texts(JsonElement row, string key) =>
        [.. row.GetProperty(key).EnumerateArray().Select(t => t[0].GetString() + "|" + t[1].GetString())];

    [Fact]
    public void TexteUndFarbenDerAnzeigen()
    {
        foreach (JsonElement r in Load("anzeigen.jsonl"))
        {
            string state = r.GetProperty("state").GetString()!;
            JsonElement fd = r.GetProperty("fuel");
            var frame = new CarFrame
            {
                Pit = state is "pit" or "limiter", Limiter = state == "limiter", OutLap = state == "outlap",
                Delta = state == "ok" ? Num(r, "delta") : null, Trend = Num(r, "trend")!.Value, Best = Num(r, "best"), LapTime = Num(r, "cur"),
                Fuel = new()
                {
                    Liters = Num(fd, "fuel"), Current = Num(fd, "f_cur"), Average = Num(fd, "f_avg"), Last = Num(fd, "f_last"),
                    Progress = Num(fd, "lap_prog")!.Value, RaceLaps = (int?)Num(fd, "race_laps"), Estimated = Flag(fd, "race_est"),
                },
            };

            DeltaView d = DeltaView.From(frame);
            var texts = new List<string> { d.Main + "|" + d.MainColor };
            if (d.Arrow != 0) texts.Add(d.Arrow < 0 ? "▼|#b6f5c8" : "▲|#ffc9c9");
            texts.Add(d.Sub + "|" + d.SubColor);
            Assert.Equal(Texts(r, "d_text"), texts);
            Assert.Equal((r.GetProperty("d_fill")[0].GetString(), r.GetProperty("d_fill")[1].GetString()), (d.Fill.ToString(), d.Border));

            FuelView f = FuelView.From(frame.Fuel);
            string[] ft = Texts(r, "f_text");
            Assert.Equal(f.Tank + "|#ffffff", ft[1]);
            Assert.Equal(f.Laps + "|#ffffff", ft[3]);
            int i = 6;
            foreach (FuelRow row in new[] { f.Current, f.Average, f.Last })
            {
                Assert.Equal(row.PerLap + "|#ffffff", ft[i + 1]);
                Assert.Equal(row.LapsLeft + "|#ffffff", ft[i + 2]);
                i += 3;
            }
            Assert.Equal(f.Box + "|" + f.BoxColor, ft[^1]);

            LapTimesView l = LapTimesView.From(frame);
            string[] lt = Texts(r, "l_text");
            Assert.Equal([lt[3], lt[6], lt[9]], new[] { l.Current + "|#ffffff", l.Best + "|#c9d1d9", l.Predicted + "|" + l.PredictedColor });
        }
    }

    private sealed class Fake(JsonElement arrays, JsonElement values, SessionNode session) : ITelemetry
    {
        public SessionNode Session => session;

        private static double? Value(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null,
        };

        public double? Get(string name) => values.TryGetProperty(name, out JsonElement v) ? Value(v) : null;
        public double? Get(string name, int i) =>
            arrays.TryGetProperty(name, out JsonElement a) && i >= 0 && i < a.GetArrayLength() ? Value(a[i]) : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"/stand/classes/\d+/rows/\d+/11$")]
    private static partial System.Text.RegularExpressions.Regex TyreLaps();

    private static void SameJson(JsonElement a, JsonElement b, string at)
    {
        // Reifenrunden bewusst anders als das Original (TyreWatchTests), nur ob es eine Zahl gibt
        if (TyreLaps().IsMatch(at))
        {
            Assert.True(a.ValueKind == b.ValueKind, $"{at}: {b} statt {a}");
            return;
        }
        if (a.ValueKind == JsonValueKind.Object && b.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty p in a.EnumerateObject()) SameJson(p.Value, b.GetProperty(p.Name), at + "/" + p.Name);
        else if (a.ValueKind == JsonValueKind.Array && b.ValueKind == JsonValueKind.Array)
        {
            Assert.True(a.GetArrayLength() == b.GetArrayLength(), $"{at}: {b.GetArrayLength()} statt {a.GetArrayLength()} Einträge");
            for (int i = 0; i < a.GetArrayLength(); i++) SameJson(a[i], b[i], at + "/" + i);
        }
        else if (a.ValueKind == JsonValueKind.Number && b.ValueKind == JsonValueKind.Number)
            Assert.True(Math.Abs(a.GetDouble() - b.GetDouble()) < 1e-7, $"{at}: {b} statt {a}");
        else Assert.True(a.ValueKind == b.ValueKind && a.ToString() == b.ToString(), $"{at}: {b} statt {a}");
    }

    [Fact]
    public void Tabellen()
    {
        int cars = 0, near = 0;
        foreach (JsonElement r in Load("tabellen.jsonl"))
        {
            SessionNode session = SessionNode.Parse(r.GetProperty("yaml").GetString()!);
            var tables = new TableCalculator();
            int step = 0;
            foreach (JsonElement s in r.GetProperty("steps").EnumerateArray())
            {
                Tables t = tables.Update(new Fake(s.GetProperty("arrays"), s.GetProperty("values"), session), Num(r, "best"));
                SameJson(s.GetProperty("tab"), JsonSerializer.SerializeToElement(TableRecord.Of(t)), $"{session["WeekendInfo"]["SubSessionID"].Text}.{step++}");
                cars += t.Standings!.Classes.Sum(c => c.Rows.Count);
                near += t.Relative.Rows.Count;
            }
        }
        Assert.True(cars > 2000 && near > 800, $"zu wenig verglichen: {cars} Autos, {near} im Relative");
    }

    [Fact]
    public void KarteRadarFlaggeUndVorfall()
    {
        int radars = 0, incidents = 0, maps = 0;
        foreach (JsonElement r in Load("umfeld.jsonl"))
        {
            SessionNode session = SessionNode.Parse(r.GetProperty("yaml").GetString()!);
            var car = new CarCalculator(null);
            var tables = new TableCalculator();
            var around = new SurroundingsCalculator { PitLoss = r.GetProperty("loss").GetInt32() };
            foreach (JsonElement s in r.GetProperty("steps").EnumerateArray())
            {
                var t = new Fake(s.GetProperty("arrays"), s.GetProperty("values"), session);
                double now = t.Get("SessionTime")!.Value;
                car.Update(t, now);
                Surroundings a = around.Update(t, car, tables.Update(t, car.OwnBest), now);
                SameJson(s.GetProperty("um"), JsonSerializer.SerializeToElement(TableRecord.Of(a)), $"st={now}");
                if (a.Radar is not null) radars++;
                if (a.Incident is not null) incidents++;
                if (a.Track.Shape is not null) maps++;
            }
            JsonElement[] points = r.GetProperty("pts").ValueKind == JsonValueKind.Null ? [] : [.. r.GetProperty("pts").EnumerateArray()];
            Assert.Equal(points.Length, car.Mapper.Shape?.Count ?? 0);
            for (int i = 0; i < points.Length; i++)
                Assert.True(Math.Abs(points[i][0].GetDouble() - car.Mapper.Shape![i].X) < 0.011 && Math.Abs(points[i][1].GetDouble() - car.Mapper.Shape[i].Y) < 0.011, $"Kartenpunkt {i}");
        }
        Assert.True(radars > 200 && incidents > 200 && maps > 1000, $"zu wenig verglichen: {radars} Radar, {incidents} Vorfall, {maps} Karte");
    }

    /// <summary>Radar mit zwei Autos: Nummer 1 überholt links, Nummer 2 fährt rechts mit. Rückgabe je Messpunkt: wahrer Abstand und Anzeige.</summary>
    private static IEnumerable<(double Now, double[] True, Radar? Radar)> Overtake()
    {
        var radar = new RadarCalculator();
        var noise = new Random(3);
        for (int k = 0; k < 600; k++)
        {
            double now = 100 + k / 60.0, first = -20 + 4 * (k / 60.0), second = 1.5 * Math.Sin(now);
            double At(double meters) => (0.9999 + k / 60.0 * 60 / 5000 + meters / 5000) % 1;
            double[] seen = [0, first + (noise.NextDouble() - 0.5) * 0.2, second + (noise.NextDouble() - 0.5) * 0.2];
            var arrays = new { CarIdxLapDistPct = seen.Select(At), CarIdxTrackSurface = new[] { 3, 3, 3 }, CarIdxOnPitRoad = new[] { 0, 0, 0 } };
            var values = new { PlayerCarIdx = 0, OnPitRoad = 0, CarLeftRight = Math.Abs(first) < 4.8 ? 4 : 3 };
            yield return (now, [0, first, second], radar.Update(new Fake(JsonSerializer.SerializeToElement(arrays), JsonSerializer.SerializeToElement(values), SessionNode.Parse("a: 1")), 5000, now));
        }
    }

    [Fact]
    public void RadarZeigtEchteAbstaendeOhneSpruenge()
    {
        var last = new Dictionary<int, double>();
        int compared = 0;
        foreach ((double now, double[] real, Radar? r) in Overtake())
        {
            foreach (RadarCar c in r?.Cars ?? [])
            {
                Assert.True(c.Index > 0, "Auto nicht zugeordnet");
                if (now < 100.5) continue;
                compared++;
                Assert.True(Math.Abs(c.Ahead - real[c.Index]) < 0.25, $"{now:F2}: Auto {c.Index} bei {c.Ahead:F2} statt {real[c.Index]:F2}");
                if (last.TryGetValue(c.Index, out double before)) Assert.True(Math.Abs(c.Ahead - before) < 0.15, $"{now:F2}: Sprung bei Auto {c.Index}");
                last[c.Index] = c.Ahead;
                if (c.Index == 2) Assert.Equal(2, c.Lane);                              // bleibt rechts, auch wenn das andere näher ist
                else if (Math.Abs(Math.Abs(real[1]) - 4.7) > 1.3) Assert.Equal(Math.Abs(real[1]) < 4.7 ? 0 : 1, c.Lane);
            }
        }
        Assert.True(compared > 900, $"zu wenig verglichen: {compared}");
    }

    [Fact]
    public void RadarStimmtSofortAuchBeiSchnellenAutos()
    {
        var radar = new RadarCalculator();
        for (int k = 0; k < 40; k++)
        {
            double real = -12 + 47 * k / 60.0;         // 170 km/h schneller, wie nach einer Boxenausfahrt gemessen
            var arrays = new { CarIdxLapDistPct = new[] { 0.5, 0.5 + real / 5000 }, CarIdxTrackSurface = new[] { 3, 3 }, CarIdxOnPitRoad = new[] { 0, 0 } };
            var values = new { PlayerCarIdx = 0, OnPitRoad = k < 10 ? 1 : 0, CarLeftRight = Math.Abs(real) < 4.8 ? 2 : 1 };
            Radar? r = radar.Update(new Fake(JsonSerializer.SerializeToElement(arrays), JsonSerializer.SerializeToElement(values), SessionNode.Parse("a: 1")), 5000, 10 + k / 60.0);
            if (k < 10) Assert.Null(r);
            else foreach (RadarCar c in r?.Cars ?? []) if (c.Lane != 1) Assert.True(Math.Abs(c.Ahead - real) < 0.05, $"{k}: {c.Ahead} statt {real}");
        }
    }

    [Fact]
    public void BoxenbefehleUndRueckmeldung()
    {
        int n = 0;
        foreach (JsonElement r in Load("boxenmenue.jsonl"))
        {
            var t = new Fake(JsonSerializer.SerializeToElement(new { }), r.GetProperty("values"), SessionNode.Parse(r.GetProperty("yaml").GetString()!));
            PitMenu menu = PitMenu.From(t);
            string act = r.GetProperty("act").GetString()!;
            SameJson(r.GetProperty("sent"), JsonSerializer.SerializeToElement(menu.Commands(act, r.GetProperty("step").GetDouble()).Select(c => new[] { c.Mode, c.Value })), $"{act} {r}");
            Assert.Equal(r.GetProperty("text").GetString(), menu.Text(act));
            n++;
        }
        Assert.Equal(1500, n);
    }

    [Fact]
    public void TastenWieImOriginal()
    {
        AppSettings s = new AppSettings().Normalize();
        Assert.False(s.Keypad.On);
        foreach (JsonElement r in Load("tasten.jsonl"))
        {
            int code = KeyCode.From(r.GetProperty("vk").GetInt32(), r.GetProperty("ext").GetInt32() == 1);
            Assert.Equal(r.GetProperty("act").GetString(), s.Keypad.Keys.FirstOrDefault(k => k.Value == code).Key);
        }
        foreach (int free in new[] { KeyCode.NumDivide, KeyCode.NumTimes, KeyCode.Num0 + 7, KeyCode.Num0 + 8 }) Assert.DoesNotContain(free, s.Keypad.Keys.Values);
    }

    [Fact]
    public void ProfileAnlegenUmbenennenLoeschen()
    {
        AppSettings s = new AppSettings().Normalize();
        s.ActiveProfile = "Rennen";
        s.Active.Overlays["fuel"].Opacity = 80;
        Profile copy = s.AddProfile(s.Active, "Rennen");
        Assert.Equal("Rennen 2", copy.Name);
        copy.Overlays["fuel"].Opacity = 20;
        Assert.Equal(80, s.Active.Overlays["fuel"].Opacity);
        s.RenameProfile(s.Active, "  Nacht ");
        Assert.Equal(("Nacht", "Nacht"), (s.ActiveProfile, s.SessionProfiles["race"]));
        s.RenameProfile(copy, "Quali");
        Assert.Equal("Quali 2", copy.Name);
        Assert.True(s.DeleteProfile(s.Active));
        Assert.Equal(("Training", ""), (s.ActiveProfile, s.SessionProfiles["race"]));
        while (s.Profiles.Count > 1) Assert.True(s.DeleteProfile(s.Profiles[^1]));
        Assert.False(s.DeleteProfile(s.Active));
        Assert.Equal("Training", s.Clone().ActiveProfile);
        Assert.Equal("", s.Clone().SessionProfiles["race"]);
    }

    [Fact]
    public void EinstellungenDesPythonOverlaysUebernehmen()
    {
        AppSettings s = new AppSettings().Normalize();
        Assert.Equal(0, PythonImport.Apply("kein json", s));
        Assert.Equal(0, PythonImport.Apply("{\"scale\": 2.0}", s));
        Assert.Equal(100, s.Layout["fuel"].Scale);
        Assert.Equal(2, PythonImport.Apply("{\"delta_x\": 842, \"delta_y\": 675, \"fuel_x\": -5, \"fuel_y\": 920, \"track_x\": 1, \"scale\": 1.25, \"alpha\": 0.65, \"ref\": \"session\", \"pitloss\": 30, \"map_rot\": 90, \"map_flip\": true, \"fuel_step\": 5, \"pitkeys\": true}", s));
        Assert.Equal((842, 675, 125), (s.Layout["delta"].X, s.Layout["delta"].Y, s.Layout["delta"].Scale));
        Assert.Equal((-5, 1200), (s.Layout["fuel"].X, s.Layout["track"].X));
        Assert.All(s.Profiles, p => Assert.Equal((65, 35, 35), (p.Overlays["fuel"].Opacity, p.Overlays["delta"].Opacity, p.Overlays["radar"].Opacity)));
        Assert.Equal(("session", 30, 90, true, 5, true), (s.Options.DeltaRef, s.Options.PitLoss, s.Options.MapRotation, s.Options.MapFlip, s.Keypad.FuelStep, s.Keypad.On));
        PythonImport.Apply("{\"delta_x\": 1, \"delta_y\": 2, \"scale\": 9, \"ref\": \"x\", \"fuel_step\": 3}", s);
        Assert.Equal((200, "own", 1, true), (s.Layout["delta"].Scale, s.Options.DeltaRef, s.Keypad.FuelStep, s.Keypad.On));
    }

    [Fact]
    public void RadarErscheintAb12Metern()
    {
        double? first = null, last = null;
        foreach ((double now, double[] real, Radar? r) in Approach())
        {
            if (r is null) continue;
            first ??= real[1];
            last = real[1];
            Assert.Contains(r.Cars, c => c.Index == 1);
        }
        Assert.InRange(first!.Value, -12.1, -11.9);
        Assert.InRange(last!.Value, 13.9, 14.1);
    }

    /// <summary>Ein Auto kommt mit 3 m/s von hinten und fährt links vorbei.</summary>
    private static IEnumerable<(double Now, double[] True, Radar? Radar)> Approach()
    {
        var radar = new RadarCalculator();
        for (int k = 0; k < 800; k++)
        {
            double real = -20 + 3 * k / 60.0;
            var arrays = new { CarIdxLapDistPct = new[] { 0.5, 0.5 + real / 5000 }, CarIdxTrackSurface = new[] { 3, 3 }, CarIdxOnPitRoad = new[] { 0, 0 } };
            var values = new { PlayerCarIdx = 0, OnPitRoad = 0, CarLeftRight = Math.Abs(real) < 4.8 ? 2 : 1 };
            yield return (k / 60.0, [0, real], radar.Update(new Fake(JsonSerializer.SerializeToElement(arrays), JsonSerializer.SerializeToElement(values), SessionNode.Parse("a: 1")), 5000, 10 + k / 60.0));
        }
    }

    [Fact]
    public void WeisseFlaggeNur15Sekunden()
    {
        var around = new SurroundingsCalculator();
        var car = new CarCalculator(null);
        SessionNode session = SessionNode.Parse("WeekendInfo:\n TrackName: x\n");
        string? Flag(int bits, double now) => around.Update(new Fake(JsonSerializer.SerializeToElement(new { }),
            JsonSerializer.SerializeToElement(new { SessionFlags = bits }), session), car, null, now).Flag?.Name;
        Assert.Equal("WHITE", Flag(0x2, 100));
        Assert.Equal("WHITE", Flag(0x2, 114.9));
        Assert.Null(Flag(0x2, 115));
        Assert.Equal("BLUE", Flag(0x22, 120));
        Assert.Equal("YELLOW", Flag(0xA, 130));
        Assert.Null(Flag(0x2, 140));
        Assert.Equal("CHECKERED", Flag(0x3, 150));
        Assert.Null(Flag(0, 160));
        Assert.Equal("WHITE", Flag(0x2, 170));
    }

    [Fact]
    public void KarteBleibtErhaltenBisDieNeueFertigIst()
    {
        string folder = Directory.CreateTempSubdirectory("karten").FullName;
        try
        {
            // Zahlen ohne Nachkommastellen und Dateiname wie beim Python-Overlay
            File.WriteAllText(Path.Combine(folder, "596_Full_Course.json"), "{\"pts\": [" + string.Join(", ", Enumerable.Range(0, 600).Select(i => $"[{i}, -{i}.5]")) + "]}");
            SessionNode weekend = SessionNode.Parse("WeekendInfo:\n TrackID: 596\n TrackConfigName: Full Course\n")["WeekendInfo"];
            var map = new TrackMapper(folder);
            map.SetTrack(weekend);
            Assert.Equal(new MapPoint(7, -7.5), map.Shape![7]);
            map.Again();
            Assert.Null(map.Shape);
            var next = new TrackMapper(folder);
            next.SetTrack(weekend);
            Assert.Equal(600, next.Shape!.Count);

            File.WriteAllText(Path.Combine(folder, "1_x.json"), "{\"pts\": [[1");
            map.SetTrack(SessionNode.Parse("TrackID: 1\nTrackName: x\n"));
            Assert.Null(map.Shape);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void AbstandZumAutoDirektDaneben()
    {
        SessionNode session = SessionNode.Parse("DriverInfo:\n DriverCarEstLapTime: 120\n Drivers:\n - CarIdx: 0\n   LicString: WC 3.47\n - CarIdx: 1\n - CarIdx: 2\n");
        // Auto 1 steht knapp hinter dem Fahrer, seine geschätzte Zeit ist aber minimal größer. Auto 2 ist schon über die Ziellinie.
        JsonElement cars = JsonDocument.Parse("""{"CarIdxLapDistPct":[0.95,0.9499,0.05],"CarIdxEstTime":[114,114.1,6],"CarIdxTrackSurface":[1,1,3],"CarIdxLapCompleted":[3,3,4]}""").RootElement;
        Tables t = new TableCalculator().Update(new Fake(cars, JsonDocument.Parse("""{"PlayerCarIdx":0,"SessionNum":0}""").RootElement, session), null);
        Assert.Equal(["+12.0", "—", "+0.1"], t.Relative.Rows.Select(r => r.GapText));
        Assert.Equal("WC 3.47", t.Relative.Rows[1].License.Text);
    }

    [Fact]
    public void InfozeilenUndNamen()
    {
        foreach (JsonElement r in Load("infozeilen.jsonl"))
        {
            JsonElement w = r.GetProperty("weather"), i = r.GetProperty("info");
            WeatherView wv = WeatherView.From(new((int)Num(w, "wet")!, Num(w, "precip"), Num(w, "chance")));
            string[] wt = Texts(r, "w_text");       // [0] ist der Schrägstrich der Vorlage, hier ein Balken gleicher Farbe
            Assert.Equal(["/|" + wv.StateColor, wv.State + "|#ffffff", wv.Forecast + "|" + wv.ForecastColor], wt);

            var info = new SessionInfo("RACE", Num(i, "remain"), Num(i, "sof"), (int?)Num(i, "inc"), (int?)Num(i, "inc_limit"), i.GetProperty("setup").GetString()!, Flag(i, "modified"), true);
            InfoView iv = InfoView.From(info, new DateTime(2026, 1, 1, 12, 34, 0));
            string[] it = Texts(r, "i_text");       // [5] ist der rote Punkt der Vorlage
            Assert.Equal([it[1], it[3], it[4], it[7], it[9]],
                new[] { iv.Clock + "|#ffffff", iv.Remain + "|#ffffff", iv.Session + "|#ffffff", iv.Sof + "|#ffffff", iv.Incidents + "|" + iv.IncidentColor });
            SetupView sv = SetupView.From(info);
            Assert.Equal(["SETUP|#8b949e", $"· {sv.State}|{sv.Color}", sv.Name + "|#ffffff"], Texts(r, "s_text"));

            string name = r.GetProperty("name").GetString()!;
            Assert.Equal((r.GetProperty("short")[0].GetString(), r.GetProperty("short")[1].GetString()), (Labels.ShortName(name), Labels.ShortName(name, 18)));
            Assert.Equal((r.GetProperty("make")[0].GetString(), r.GetProperty("make")[1].GetString()), CarMake.Of(r.GetProperty("car").GetString()!));
            Assert.Equal(r.GetProperty("on").GetString(), Palette.TextOn(r.GetProperty("color").GetString()!));

            foreach (bool multi in new[] { true, false })
            {
                int?[] expected = [.. r.GetProperty("pick")[multi ? 0 : 1].EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? (int?)null : e.GetInt32())];
                int count = s_index % 27, me = s_index % 31;
                var table = new ClassTable("", "", null, 0, null, false, [.. Enumerable.Range(0, count).Select(k => new StandingsRow { Index = k, Me = k == me })]);
                Assert.Equal(expected, table.Visible(multi).Select(x => x?.Index));
            }
            s_index++;
        }
    }

    private static int s_index;

    [Fact]
    public void DemoTabellen()
    {
        Tables t = DemoSource.TablesAt(10);
        foreach (ClassTable c in t.Standings!.Classes)
            Assert.Equal(Rating.Changes([.. c.Rows.Select(r => (r.License.Rating, r.Position))]), c.Rows.Select(r => r.RatingChange!.Value));
        Assert.Equal((103.51, 7), (Math.Round(t.Standings.Fastest!.Value, 3), t.Relative.Rows.Count));
    }
}
