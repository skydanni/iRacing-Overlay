using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("overlay-test").FullName;
    private string FilePath => Path.Combine(_dir, "unter", "einstellungen.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void GrundeinstellungWieInDerSpezifikation()
    {
        AppSettings s = new SettingsStore(FilePath).Load();
        Assert.Equal(["Training", "Quali", "Rennen"], s.Profiles.Select(p => p.Name));
        Assert.Equal(15, s.Active.Overlays.Count);
        foreach ((string id, OverlaySettings o) in s.Active.Overlays)
        {
            Assert.True(o.On);
            Assert.Equal(100, o.Scale);
            Assert.Equal(id is "delta" or "gear" or "radar" ? 35 : 50, o.Opacity);
        }
    }

    [Fact]
    public void SpeichernUndLaden()
    {
        var store = new SettingsStore(FilePath);
        AppSettings s = store.Load();
        s.ActiveProfile = "Rennen";
        s.Active.Overlays["gear"] = new() { On = false, X = -300, Y = 77, Scale = 125, Opacity = 80 };
        s.Active.MapRotation = 270;
        s.Active.PitLoss = 25;
        Assert.True(store.Save(s));

        AppSettings r = store.Load();
        OverlaySettings g = r.Active.Overlays["gear"];
        Assert.Equal(("Rennen", false, -300, 77, 125, 80, 270, 25),
            (r.ActiveProfile, g.On, g.X, g.Y, g.Scale, g.Opacity, r.Active.MapRotation, r.Active.PitLoss));
        Assert.True(r.Profiles[0].Overlays["gear"].On);     // andere Profile bleiben unberührt
    }

    [Fact]
    public void BeschaedigteDateiWirdAufgehoben()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ kaputt");
        Assert.Equal(3, new SettingsStore(FilePath).Load().Profiles.Count);
        Assert.Equal("{ kaputt", File.ReadAllText(FilePath + ".defekt"));
    }

    [Fact]
    public void UnsinnigeWerteWerdenBegrenzt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """
            {"ActiveProfile":"weg","Profiles":[null,{"Name":"A","MapRotation":45,"DeltaRef":null,"PitLoss":999,
            "Overlays":{"gear":{"Scale":9000,"Opacity":0},"delta":null}},{"Name":"B","Overlays":null}]}
            """);
        AppSettings s = new SettingsStore(FilePath).Load();
        Assert.Equal("A", s.ActiveProfile);
        Assert.Equal((200, 10), (s.Active.Overlays["gear"].Scale, s.Active.Overlays["gear"].Opacity));
        Assert.Equal(("own", 0, 90), (s.Active.DeltaRef, s.Active.MapRotation, s.Active.PitLoss));
        Assert.All(s.Profiles, p => Assert.Equal(15, p.Overlays.Count));
    }
}

public class ScreenPlacementTests
{
    private static readonly PixelRect[] Two = [new(0, 0, 1920, 1080), new(-2560, 0, 2560, 1440)];

    [Theory]
    [InlineData(100, 100, 100, 100)]        // Hauptmonitor
    [InlineData(-2000, 1200, -2000, 1200)]  // Zweitmonitor links
    [InlineData(1890, 500, 1890, 500)]      // ragt hinaus, ist aber greifbar
    [InlineData(3000, 200, 1590, 200)]      // Monitor fehlt
    [InlineData(500, -400, 500, 0)]
    public void Zurueckholen(int x, int y, int ex, int ey) =>
        Assert.Equal((ex, ey), ScreenPlacement.Rescue(new(x, y, 330, 92), Two));
}
