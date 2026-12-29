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
        Assert.Equal(16, s.Active.Overlays.Count);
        foreach ((string id, OverlaySettings o) in s.Active.Overlays)
        {
            Assert.True(o.On);
            Assert.Equal(100, s.Layout[id].Scale);
            Assert.Equal(id is "delta" or "gear" or "radar" ? 35 : id == "alarm" ? 90 : 50, o.Opacity);
        }
    }

    [Fact]
    public void SpeichernUndLaden()
    {
        var store = new SettingsStore(FilePath);
        AppSettings s = store.Load();
        s.ActiveProfile = "Rennen";
        s.Active.Overlays["gear"] = new() { On = false, Opacity = 80 };
        s.Layout["gear"] = new() { X = -300, Y = 77, Scale = 125 };
        s.Options.MapRotation = 270;
        s.Options.RelativeWetness = false;
        s.Layout["grip"] = new();                          // Rest aus Version 1.3 stört nicht
        s.Options.PitLoss = 25;
        (s.Options.Alarm, s.Options.AlarmRepeat) = (new(20, 45, new(2026, 12, 27, 19, 0, 0, DateTimeKind.Local)), RaceAlarm.Hourly);
        Assert.True(store.Save(s));

        AppSettings r = store.Load();
        Assert.Equal((true, false), (r.Options.RelativeRubber, r.Options.RelativeWetness));
        Assert.Equal((s.Options.Alarm, "hour"), (r.Options.Alarm, r.Options.AlarmRepeat));
        OverlaySettings g = r.Active.Overlays["gear"];
        Assert.Equal(("Rennen", false, -300, 77, 125, 80, 270, 25),
            (r.ActiveProfile, g.On, r.Layout["gear"].X, r.Layout["gear"].Y, r.Layout["gear"].Scale, g.Opacity, r.Options.MapRotation, r.Options.PitLoss));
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
            {"Version":2,"ActiveProfile":"weg","Options":{"MapRotation":45,"DeltaRef":null,"PitLoss":999},
            "Layout":{"gear":{"Scale":9000},"delta":null},
            "Profiles":[null,{"Name":"A","Overlays":{"gear":{"Opacity":0},"delta":null}},{"Name":"B","Overlays":null}]}
            """);
        AppSettings s = new SettingsStore(FilePath).Load();
        Assert.Equal("A", s.ActiveProfile);
        Assert.Equal((200, 10), (s.Layout["gear"].Scale, s.Active.Overlays["gear"].Opacity));
        Assert.Equal(("own", 0, 90), (s.Options.DeltaRef, s.Options.MapRotation, s.Options.PitLoss));
        Assert.All(s.Profiles, p => Assert.Equal(16, p.Overlays.Count));
        Assert.Equal(16, s.Layout.Count);
    }

    /// <summary>So sah eine Datei aus Schritt 2 aus: Position je Profil, verschoben nur im Training.</summary>
    [Fact]
    public void AlteDateiBehaeltDieVerschobenePosition()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """
            {"Version":1,"ActiveProfile":"Quali","Profiles":[
            {"Name":"Training","MapRotation":90,"Overlays":{"gear":{"On":true,"X":808,"Y":614,"Scale":100,"Opacity":35}}},
            {"Name":"Quali","Overlays":{"gear":{"On":false,"X":860,"Y":230,"Scale":100,"Opacity":70}}}]}
            """);
        var store = new SettingsStore(FilePath);
        store.Save(store.Load());
        AppSettings s = store.Load();
        Assert.Equal((808, 614, 90), (s.Layout["gear"].X, s.Layout["gear"].Y, s.Options.MapRotation));
        Assert.Equal(("Quali", false, 70), (s.ActiveProfile, s.Active.Overlays["gear"].On, s.Active.Overlays["gear"].Opacity));
        Assert.True(s.Profiles[0].Overlays["gear"].On);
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
