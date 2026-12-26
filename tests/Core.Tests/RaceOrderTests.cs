using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

/// <summary>Plätze im laufenden Rennen, geprüft an nachgestellten Rennen mit bekannter wahrer Reihenfolge.</summary>
public class RaceOrderTests
{
    private sealed class Race(int cars, SessionNode session) : ITelemetry
    {
        public readonly Dictionary<string, double> Values = new() { ["PlayerCarIdx"] = 0, ["SessionNum"] = 0, ["SessionTimeRemain"] = 900 };
        public readonly Dictionary<string, double[]> Lists = [];
        public SessionNode Session => session;
        public double? Get(string name) => Values.TryGetValue(name, out double v) ? v : null;
        public double? Get(string name, int i) => Lists.TryGetValue(name, out double[]? a) && i >= 0 && i < a.Length ? a[i] : null;
        public double[] List(string name, double start = 0) => Lists.TryGetValue(name, out double[]? a) ? a : Lists[name] = [.. Enumerable.Repeat(start, cars)];
    }

    private static Race New(int cars, int classes = 1, string type = "Race") => new(cars, SessionNode.Parse(
        $"SessionInfo:\n Sessions:\n - SessionNum: 0\n   SessionType: {type}\nDriverInfo:\n DriverCarEstLapTime: 90\n Drivers:\n"
        + string.Concat(Enumerable.Range(0, cars).Select(i => $" - CarIdx: {i}\n   UserID: {i + 1}\n   CarClassID: {i % classes}\n   IRating: 2000\n"))));

    private static int[] Order(Tables t, int table = 0) => [.. t.Standings!.Classes[table].Rows.Select(r => r.Index)];

    /// <summary>Rennen mit Start aus der Aufstellung bis ins Ziel. iRacing zählt die Runde je nach Auto etwas früher oder später als die Strecke.</summary>
    [Theory]
    [InlineData(1, -1), InlineData(2, -1), InlineData(3, 0), InlineData(4, 0), InlineData(5, -1)]
    public void ReihenfolgeStimmtInJedemMoment(int seed, int lapOnGrid)
    {
        const int Cars = 24, Laps = 8;
        var rnd = new Random(seed);
        Race r = New(Cars, 2);
        var tables = new TableCalculator();
        double[] way = [.. Enumerable.Range(0, Cars).Select(i => -0.002 - i * 0.0015)], pace = [.. way.Select(_ => 1 / (88 + rnd.NextDouble() * 6))];
        double[] lag = [.. way.Select(_ => rnd.NextDouble() - 0.5)], end = new double[Cars];
        int[] official = [.. Enumerable.Range(0, Cars).Select(i => i / 2 + 1)];
        double[] crossed = new double[Cars];
        double? flag = null;
        int compared = 0, changes = 0, live = 0;
        int[] last = [];
        for (int k = 0; k < 4000; k++)
        {
            double st = k * 0.25;
            bool racing = st > 10;
            for (int i = 0; i < Cars && racing; i++)
            {
                double old = way[i];
                way[i] += pace[i] * (1 + 0.15 * Math.Sin(st / 17 + i * 1.7)) * 0.25;
                if (Math.Floor(way[i]) <= Math.Floor(old)) continue;
                crossed[i] = st;
                if (flag is null && way[i] >= Laps) flag = st;
                if (end[i] == 0 && flag is not null) end[i] = way[i];
                for (int c = 0; c < 2; c++)       // Plätze von iRacing: nur an der Linie neu
                {
                    int place = 1;
                    foreach (int j in Enumerable.Range(0, Cars).Where(j => j % 2 == c).OrderByDescending(j => Math.Max(-1, Math.Floor(end[j] > 0 ? end[j] : way[j]))).ThenBy(j => crossed[j]).ThenBy(j => j))
                        official[j] = place++;
                }
            }
            r.Values["SessionTime"] = st;
            r.Values["SessionState"] = !racing ? 3 : flag is null ? 4 : 5;
            for (int i = 0; i < Cars; i++)
            {
                double told = way[i] - lag[i] * pace[i];
                r.List("CarIdxLapDistPct")[i] = way[i] - Math.Floor(way[i]);
                r.List("CarIdxLapCompleted")[i] = way[i] < 0 && told < 0 ? lapOnGrid : Math.Max(lapOnGrid, Math.Floor(told));
                r.List("CarIdxLap")[i] = Math.Floor(way[i]) + 1;
                r.List("CarIdxTrackSurface")[i] = 3;
                r.List("CarIdxClassPosition")[i] = official[i];
                r.List("CarIdxPosition")[i] = official[i];
            }
            Tables t = tables.Update(r, null);
            if (!racing || end.All(e => e > 0)) continue;
            int cls = Order(t)[0] % 2;
            int[] shown = Order(t);
            double True(int i) => end[i] > 0 ? Math.Floor(end[i]) : way[i];
            for (int i = 1; i < shown.Length; i++)
            {
                Assert.True(True(shown[i]) - True(shown[i - 1]) < 0.0011, $"{st}: Auto {shown[i]} ({True(shown[i])}) steht hinter {shown[i - 1]} ({True(shown[i - 1])})");
                compared++;
            }
            if (last.Length > 0 && !last.SequenceEqual(shown)) changes++;
            if (Enumerable.Range(0, shown.Length).Any(i => official[shown[i]] != i + 1)) live++;
            Assert.Equal(Enumerable.Range(1, shown.Length), t.Standings!.Classes[0].Rows.Select(x => x.Position));
            Assert.All(t.Standings.Classes[0].Rows, x => Assert.False(x.Gap < 0));
            last = shown;
        }
        Assert.True(compared > 20000 && changes is > 20 and < 1000 && live > 200, $"{compared} Vergleiche, {changes} Wechsel, {live} vor iRacing");
    }

    private static Tables Step(TableCalculator c, Race r, double time, params double[] way)
    {
        r.Values["SessionTime"] = time;
        r.Lists["CarIdxLapDistPct"] = [.. way.Select(w => w - Math.Floor(w))];
        r.Lists["CarIdxLapCompleted"] = [.. way.Select(Math.Floor)];
        r.Lists["CarIdxEstTime"] = [.. way.Select(w => (w - Math.Floor(w)) * 90)];
        return c.Update(r, null);
    }

    private static Race Running(int cars, string type = "Race")
    {
        Race r = New(cars, 1, type);
        r.Values["SessionState"] = 4;
        for (int i = 0; i < cars; i++) (r.List("CarIdxClassPosition")[i], r.List("CarIdxPosition")[i], r.List("CarIdxTrackSurface")[i]) = (i + 1, i + 1, 3);
        return r;
    }

    [Fact]
    public void AbstandPasstNachDemUeberholen()
    {
        Race r = Running(3);
        r.Lists["CarIdxF2Time"] = [0, 1.8, 5];
        var c = new TableCalculator();
        Assert.Equal(["—", "1.8", "5.0"], Step(c, r, 1, 3.50, 3.48, 3.44).Standings!.Classes[0].Rows.Select(x => x.GapText));
        Tables t = Step(c, r, 2, 3.51, 3.52, 3.46);
        Assert.Equal([1, 0, 2], Order(t));
        Assert.Equal(["—", "0.9", "3.2"], t.Standings!.Classes[0].Rows.Select(x => x.GapText));
        Assert.Equal([1, 2, 3], t.Relative.Rows.Select(x => x.Position!.Value));
    }

    [Fact]
    public void NebeneinanderSpringtNichts()
    {
        Race r = Running(2);
        var c = new TableCalculator();
        Step(c, r, 1, 3.5, 3.499);
        for (int k = 0; k < 20; k++) Assert.Equal([0, 1], Order(Step(c, r, 2 + k, 3.51 + k * 0.01, 3.51 + k * 0.01 + (k % 2 == 0 ? 0.0004 : -0.0004))));
        Assert.Equal([1, 0], Order(Step(c, r, 30, 3.71, 3.712)));
    }

    [Fact]
    public void AbschleppenBringtKeinePlaetze()
    {
        Race r = Running(3);
        var c = new TableCalculator();
        Step(c, r, 1, 3.6, 3.5, 3.4);
        r.Lists["CarIdxLapDistPct"][2] = -1;
        c.Update(r, null);
        r.List("CarIdxOnPitRoad")[2] = 1;
        Assert.Equal([0, 1, 2], Order(Step(c, r, 5, 3.64, 3.54, 3.97)));       // steht jetzt vorn in der Boxengasse
        r.Lists["CarIdxLapDistPct"][0] = -1;                                     // Führender verschwindet und wird überholt
        Assert.Equal([0, 1, 2], Order(c.Update(r, null)));
        r.Lists["CarIdxLapDistPct"][1] = 0.63;
        c.Update(r, null);
        r.Lists["CarIdxLapDistPct"][1] = 0.70;
        Assert.Equal([1, 0, 2], Order(c.Update(r, null)));
    }

    [Fact]
    public void AusserhalbDesRennensGeltenDiePlaetzeVonIRacing()
    {
        Race practice = Running(2, "Practice");
        Assert.Equal([0, 1], Order(Step(new(), practice, 1, 3.1, 3.9)));
        Race race = Running(2);
        foreach (int state in new[] { 0, 1, 2, 3, 5, 6 })
        {
            race.Values["SessionState"] = state;
            Assert.Equal([0, 1], Order(Step(new(), race, 1, 3.1, 3.9)));
        }
        race.Values["SessionState"] = 4;
        var c = new TableCalculator();
        Assert.Equal([1, 0], Order(Step(c, race, 1, 3.1, 3.9)));
        race.Values["SessionState"] = 6;                                         // Endstand samt Strafen
        Assert.Equal([0, 1], Order(Step(c, race, 2, 3.1, 3.9)));
    }
}