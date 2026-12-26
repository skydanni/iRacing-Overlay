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

/// <summary>Was jedes Profil für sich festlegt: An/Aus und Deckkraft.</summary>
public sealed class OverlaySettings
{
    public const int MinOpacity = 10, MaxOpacity = 100;

    public bool On { get; set; } = true;
    /// <summary>Prozent</summary>
    public int Opacity { get; set; } = 50;
}

/// <summary>Position und Größe gelten für alle Profile gemeinsam.</summary>
public sealed class OverlayLayout
{
    public const int MinScale = 50, MaxScale = 200;

    /// <summary>Linke obere Ecke der Anzeige in Bildschirmpixeln.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Prozent</summary>
    public int Scale { get; set; } = 100;
}

/// <summary>Optionen einzelner Anzeigen, ebenfalls für alle Profile gemeinsam.</summary>
public sealed class OverlayOptions
{
    public const int MinPitLoss = 5, MaxPitLoss = 90;

    /// <summary>own, optimal oder session</summary>
    public string DeltaRef { get; set; } = "own";
    /// <summary>0, 90, 180 oder 270 Grad</summary>
    public int MapRotation { get; set; }
    public bool MapFlip { get; set; }
    /// <summary>Zeitverlust Boxenstopp in Sekunden, 0 = automatisch</summary>
    public int PitLoss { get; set; }
    /// <summary>Wie deutlich "Gang &amp; Tempo" einen ABS-Eingriff zeigt, Prozent. 0 = so dezent wie die Vorlage</summary>
    public int AbsStrength { get; set; } = 70;
}

public sealed class Profile
{
    public string Name { get; set; } = "";
    public Dictionary<string, OverlaySettings> Overlays { get; set; } = [];
}

public sealed class AppSettings
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public string ActiveProfile { get; set; } = "";
    public Dictionary<string, OverlayLayout> Layout { get; set; } = [];
    public OverlayOptions Options { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [];

    public Profile Active => Profiles.First(p => p.Name == ActiveProfile);

    /// <summary>Fehlendes ergänzen und Unmögliches begrenzen, damit eine beschädigte Datei nie stört.</summary>
    public AppSettings Normalize()
    {
        Version = CurrentVersion;
        Layout ??= [];
        Options ??= new();
        Profiles = (Profiles ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name))
            .DistinctBy(p => p.Name).ToList();
        if (Profiles.Count == 0)
            Profiles = [new() { Name = "Training" }, new() { Name = "Quali" }, new() { Name = "Rennen" }];
        if (Profiles.All(p => p.Name != ActiveProfile)) ActiveProfile = Profiles[0].Name;

        foreach (OverlayInfo info in OverlayInfo.All)
        {
            if (!Layout.TryGetValue(info.Id, out OverlayLayout? l) || l is null)
                Layout[info.Id] = l = new() { X = info.X, Y = info.Y };
            l.Scale = Math.Clamp(l.Scale, OverlayLayout.MinScale, OverlayLayout.MaxScale);
            foreach (Profile p in Profiles)
            {
                p.Overlays ??= [];
                if (!p.Overlays.TryGetValue(info.Id, out OverlaySettings? o) || o is null)
                    p.Overlays[info.Id] = o = new() { Opacity = info.Opacity };
                o.Opacity = Math.Clamp(o.Opacity, OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity);
            }
        }
        if (Options.DeltaRef is not ("own" or "optimal" or "session")) Options.DeltaRef = "own";
        if (Options.MapRotation is not (0 or 90 or 180 or 270)) Options.MapRotation = 0;
        Options.AbsStrength = Math.Clamp(Options.AbsStrength, 0, 100);
        if (Options.PitLoss != 0) Options.PitLoss = Math.Clamp(Options.PitLoss, OverlayOptions.MinPitLoss, OverlayOptions.MaxPitLoss);
        return this;
    }

    /// <summary>Dateien der Version 1 hatten Position, Größe und Optionen je Profil. Übernommen wird das aktive
    /// Profil; steht dort noch die Grundeinstellung, das erste Profil, in dem der Nutzer etwas geändert hat.</summary>
    internal static AppSettings Read(string json, JsonSerializerOptions options)
    {
        AppSettings s = JsonSerializer.Deserialize<AppSettings>(json, options) ?? new();
        if (s.Version >= CurrentVersion) return s.Normalize();

        List<OldProfile> old = JsonSerializer.Deserialize<OldSettings>(json, options)?.Profiles ?? [];
        old = [.. old.Where(p => p is not null).OrderByDescending(p => p.Name == s.ActiveProfile)];
        foreach (OverlayInfo info in OverlayInfo.All)
        {
            List<OverlayLayout> all = [.. old.Select(p => p.Overlays?.GetValueOrDefault(info.Id)).OfType<OverlayLayout>()];
            if ((all.Find(l => (l.X, l.Y, l.Scale) != (info.X, info.Y, 100)) ?? all.FirstOrDefault()) is { } best)
                s.Layout[info.Id] = best;
        }
        var fresh = new OverlayOptions();
        s.Options = old.Find(p => (p.DeltaRef, p.MapRotation, p.MapFlip, p.PitLoss)
            != (fresh.DeltaRef, fresh.MapRotation, fresh.MapFlip, fresh.PitLoss)) is { } o
            ? new() { DeltaRef = o.DeltaRef, MapRotation = o.MapRotation, MapFlip = o.MapFlip, PitLoss = o.PitLoss } : fresh;
        return s.Normalize();
    }

    private sealed class OldSettings { public List<OldProfile>? Profiles { get; set; } }

    private sealed class OldProfile
    {
        public string Name { get; set; } = "";
        public Dictionary<string, OverlayLayout>? Overlays { get; set; }
        public string DeltaRef { get; set; } = "own";
        public int MapRotation { get; set; }
        public bool MapFlip { get; set; }
        public int PitLoss { get; set; }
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
            if (File.Exists(path)) return AppSettings.Read(File.ReadAllText(path), Json);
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
