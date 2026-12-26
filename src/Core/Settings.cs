using System.Text.Json;

namespace IRacingOverlay.Core;

/// <summary>Eine Anzeige mit Grundeinstellung. Kennungen und Positionen wie in der Python-Vorlage.</summary>
public sealed record OverlayInfo(string Id, string Name, int X, int Y, int Opacity = 50)
{
    public static readonly IReadOnlyList<OverlayInfo> All =
    [
        new("delta", "Delta", 860, 120, 35),
        new("gear", "Gang & Tempo", 860, 230, 35),
        new("fuel", "Sprit", 860, 340),
        new("stand", "Standings", 20, 420),
        new("track", "Streckenkarte", 1200, 120),
        new("weather", "Wetter", 860, 80),
        new("rel", "Relative", 1200, 520),
        new("info", "Infoleiste", 20, 40),
        new("setup", "Setup", 20, 80),
        new("input", "Input", 620, 600),
        new("laps", "Lap Times", 1190, 340),
        new("radar", "Radar", 610, 220, 35),
        new("flag", "Flagge", 560, 40),
        new("inc", "Vorfall", 240, 160),
        new("keyt", "Keypad-Leiste", 860, 20),
    ];
}

public sealed class OverlaySettings
{
    public const int MinScale = 50, MaxScale = 200, MinOpacity = 10, MaxOpacity = 100;

    public bool On { get; set; } = true;
    /// <summary>Linke obere Ecke der Anzeige in Bildschirmpixeln.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Prozent</summary>
    public int Scale { get; set; } = 100;
    /// <summary>Prozent</summary>
    public int Opacity { get; set; } = 50;
}

public sealed class Profile
{
    public const int MinPitLoss = 5, MaxPitLoss = 90;

    public string Name { get; set; } = "";
    public Dictionary<string, OverlaySettings> Overlays { get; set; } = [];
    /// <summary>own, optimal oder session</summary>
    public string DeltaRef { get; set; } = "own";
    /// <summary>0, 90, 180 oder 270 Grad</summary>
    public int MapRotation { get; set; }
    public bool MapFlip { get; set; }
    /// <summary>Zeitverlust Boxenstopp in Sekunden, 0 = automatisch</summary>
    public int PitLoss { get; set; }
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public string ActiveProfile { get; set; } = "";
    public List<Profile> Profiles { get; set; } = [];

    public Profile Active => Profiles.First(p => p.Name == ActiveProfile);

    /// <summary>Fehlendes ergänzen und Unmögliches begrenzen, damit eine beschädigte Datei nie stört.</summary>
    public AppSettings Normalize()
    {
        Profiles = (Profiles ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name))
            .DistinctBy(p => p.Name).ToList();
        if (Profiles.Count == 0)
            Profiles = [new() { Name = "Training" }, new() { Name = "Quali" }, new() { Name = "Rennen" }];
        if (Profiles.All(p => p.Name != ActiveProfile)) ActiveProfile = Profiles[0].Name;

        foreach (Profile p in Profiles)
        {
            p.Overlays ??= [];
            foreach (OverlayInfo info in OverlayInfo.All)
            {
                if (!p.Overlays.TryGetValue(info.Id, out OverlaySettings? o) || o is null)
                    p.Overlays[info.Id] = o = new() { X = info.X, Y = info.Y, Opacity = info.Opacity };
                o.Scale = Math.Clamp(o.Scale, OverlaySettings.MinScale, OverlaySettings.MaxScale);
                o.Opacity = Math.Clamp(o.Opacity, OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity);
            }
            if (p.DeltaRef is not ("own" or "optimal" or "session")) p.DeltaRef = "own";
            if (p.MapRotation is not (0 or 90 or 180 or 270)) p.MapRotation = 0;
            if (p.PitLoss != 0) p.PitLoss = Math.Clamp(p.PitLoss, Profile.MinPitLoss, Profile.MaxPitLoss);
        }
        return this;
    }
}

/// <summary>Liest und schreibt die Einstellungen als JSON-Datei.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iRacing Overlay", "einstellungen.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) is { } s)
                return s.Normalize();
        }
        catch (JsonException)
        {
            // Beschädigte Datei aufheben statt überschreiben, dann mit Grundeinstellung weiter.
            try { File.Copy(path, path + ".defekt", overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new AppSettings().Normalize();
    }

    /// <summary>Erst vollständig daneben schreiben, dann tauschen: Ein Absturz hinterlässt nie eine halbe Datei.</summary>
    public bool Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            string temp = path + ".neu";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
