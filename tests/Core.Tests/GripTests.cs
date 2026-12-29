using System.Text.Json;
using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

public class GripTests
{
    private sealed class At(int session, SessionNode info) : ITelemetry
    {
        public SessionNode Session => info;
        public double? Get(string name) => name == "SessionNum" ? session : null;
        public double? Get(string name, int index) => null;
    }

    private static int? Rubber(int session, params string[] states) => new TableCalculator().Update(new At(session, SessionNode.Parse("SessionInfo:\n Sessions:\n"
        + string.Concat(states.Select((s, i) => $" - SessionNum: {i}\n   SessionType: Practice\n   SessionTrackRubberState: {s}\n")))), null).Weather.Rubber;

    [Fact]
    public void StufeDerSessionOderDerDavor()
    {
        for (int i = 0; i < 9; i++) Assert.Equal(i + 1, Rubber(0, GripView.Reported[i]));
        Assert.Equal(3, Rubber(2, "low usage", "carry over", "carry over"));
        Assert.Equal(6, Rubber(2, "low usage", "moderately high usage", "carry over"));
        Assert.Null(Rubber(0, "carry over"));
        Assert.Null(Rubber(1, "low usage", "etwas Neues"));
        Assert.Null(Rubber(-1, "low usage"));
        Assert.Null(Rubber(0));
    }

    [Fact]
    public void AnzeigeOhneErfundeneWerte()
    {
        GripView v = GripView.From(new(1, Track: 27.5) { Rubber = 5 });
        Assert.Equal((5, "MITTEL", "TROCKEN", "Strecke 28°"), (v.Level, v.Name, v.State, v.Track));
        Assert.Equal((0, "UNBEKANNT", "–", ""), (GripView.From(new()) is var n ? (n.Level, n.Name, n.State, n.Track) : default));
        Assert.Equal("#8b949e", GripView.From(new(5) { Rubber = 9 }).Color);
    }
}
