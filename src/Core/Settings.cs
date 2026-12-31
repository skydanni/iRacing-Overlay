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
        new("alarm", "Renn-Wecker", 540, 90, 90),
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

/// <summary>Position und Größe gelten für alle Profile gemeinsam, aber für jedes Auto einzeln.</summary>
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
    /// <summary>Zeilen für Gummi und Nässe unten im Relative</summary>
    public bool RelativeRubber { get; set; } = true;
    public bool RelativeWetness { get; set; } = true;
    /// <summary>Renn-Wecker, null = nicht gestellt</summary>
    public AlarmTime? Alarm { get; set; }
    /// <summary>once, hour oder day</summary>
    public string AlarmRepeat { get; set; } = RaceAlarm.Once;
}

/// <summary>Keypad, gilt für alle Profile. Standard aus, damit niemand versehentlich Tasten verliert.</summary>
public sealed class KeypadSettings
{
    public bool On { get; set; }
    /// <summary>1, 2 oder 5 Liter je Tastendruck</summary>
    public int FuelStep { get; set; } = 1;
    /// <summary>Taste je Funktion (<see cref="KeyCode"/>), 0 = keine</summary>
    public Dictionary<string, int> Keys { get; set; } = [];

    public void UseNumpad() => Keys = KeypadAction.All.ToDictionary(a => a.Id, a => a.DefaultKey);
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
    /// <summary>Die gerade gültige Anordnung, also die von <see cref="ActiveCar"/></summary>
    public Dictionary<string, OverlayLayout> Layout { get; set; } = [];
    /// <summary>Zuletzt gefahrenes Auto (CarID), leer = noch keins</summary>
    public string ActiveCar { get; set; } = "";
    /// <summary>Anordnung je Auto. Die des aktiven Autos ist dasselbe Objekt wie <see cref="Layout"/>.</summary>
    public Dictionary<string, Dictionary<string, OverlayLayout>> Cars { get; set; } = [];
    public OverlayOptions Options { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [];
    public KeypadSettings Keypad { get; set; } = new();
    /// <summary>manual, windows oder iracing</summary>
    public string StartMode { get; set; } = "manual";
    /// <summary>Profil automatisch nach Session wechseln</summary>
    public bool AutoProfile { get; set; }
    /// <summary>Profil je Session (practice, qualify, race), leer = nicht wechseln</summary>
    public Dictionary<string, string> SessionProfiles { get; set; } = [];
    public bool Log { get; set; }

    public static readonly IReadOnlyList<(string Session, string Profile)> Sessions = [("practice", "Training"), ("qualify", "Quali"), ("race", "Rennen")];

    public Profile Active => Profiles.First(p => p.Name == ActiveProfile);

    /// <summary>Anordnung dieses Autos holen. Ein neues Auto beginnt mit der bisherigen. False = war schon aktiv</summary>
    public bool UseCar(string car)
    {
        if (car.Length == 0 || car == ActiveCar) return false;
        if (!Cars.TryGetValue(car, out var layout))
            Cars[car] = layout = Layout.ToDictionary(l => l.Key, l => new OverlayLayout { X = l.Value.X, Y = l.Value.Y, Scale = l.Value.Scale });
        (ActiveCar, Layout) = (car, layout);
        return true;
    }

    /// <summary>Freier Name: "Rennen", "Rennen 2", "Rennen 3" ...</summary>
    public string FreeName(string wanted, Profile? self = null)
    {
        wanted = wanted.Trim();
        if (wanted.Length > 30) wanted = wanted[..30].Trim();
        if (wanted.Length == 0) wanted = "Profil";
        string name = wanted;
        for (int i = 2; Profiles.Any(p => p != self && p.Name == name); i++) name = $"{wanted} {i}";
        return name;
    }

    /// <summary>Neues Profil als Kopie eines vorhandenen, steht direkt dahinter</summary>
    public Profile AddProfile(Profile from, string name)
    {
        var p = new Profile { Name = FreeName(name), Overlays = from.Overlays.ToDictionary(o => o.Key, o => new OverlaySettings { On = o.Value.On, Opacity = o.Value.Opacity }) };
        Profiles.Insert(Profiles.IndexOf(from) + 1, p);
        return p;
    }

    public void RenameProfile(Profile p, string name)
    {
        string old = p.Name;
        p.Name = FreeName(name, p);
        if (ActiveProfile == old) ActiveProfile = p.Name;
        foreach (string s in SessionProfiles.Where(s => s.Value == old).Select(s => s.Key).ToArray()) SessionProfiles[s] = p.Name;
    }

    /// <summary>Das letzte Profil bleibt immer erhalten.</summary>
    public bool DeleteProfile(Profile p)
    {
        if (Profiles.Count < 2 || !Profiles.Remove(p)) return false;
        if (ActiveProfile == p.Name) ActiveProfile = Profiles[0].Name;
        foreach (string s in SessionProfiles.Where(s => s.Value == p.Name).Select(s => s.Key).ToArray()) SessionProfiles[s] = "";
        return true;
    }

    /// <summary>Unabhängige Kopie, zum Zurücknehmen einer Übernahme</summary>
    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this))!.Normalize();

    public void CopyFrom(AppSettings o) => (ActiveProfile, Layout, ActiveCar, Cars, Options, Profiles, Keypad, StartMode, AutoProfile, SessionProfiles, Log)
        = (o.ActiveProfile, o.Layout, o.ActiveCar, o.Cars, o.Options, o.Profiles, o.Keypad, o.StartMode, o.AutoProfile, o.SessionProfiles, o.Log);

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

        ActiveCar ??= "";
        Cars = (Cars ?? []).Where(c => c.Key.Length > 0 && c.Value is not null).ToDictionary();
        if (ActiveCar.Length > 0) Cars[ActiveCar] = Layout;
        FillLayout(Layout);
        foreach (var layout in Cars.Values) FillLayout(layout);

        foreach (OverlayInfo info in OverlayInfo.All)
        {
            foreach (Profile p in Profiles)
            {
                p.Overlays ??= [];
                if (!p.Overlays.TryGetValue(info.Id, out OverlaySettings? o) || o is null)
                    p.Overlays[info.Id] = o = new() { Opacity = info.Opacity };
                o.Opacity = Math.Clamp(o.Opacity, OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity);
            }
        }
        Keypad ??= new();
        Keypad.Keys ??= [];
        if (Keypad.Keys.Count == 0) Keypad.UseNumpad();
        var used = new HashSet<int>();
        foreach (KeypadAction a in KeypadAction.All)
        {
            int key = Keypad.Keys.GetValueOrDefault(a.Id);
            Keypad.Keys[a.Id] = key is > 0 and < 0x200 && !KeyCode.UsedByIRacing(key) && !KeyCode.IsModifier(key) && used.Add(key) ? key : 0;
        }
        if (Keypad.FuelStep is not (1 or 2 or 5)) Keypad.FuelStep = 1;
        if (StartMode is not ("manual" or "windows" or "iracing")) StartMode = "manual";
        SessionProfiles ??= [];
        foreach ((string session, string profile) in Sessions)
        {
            if (!SessionProfiles.TryGetValue(session, out string? name) || name is null) name = profile;
            SessionProfiles[session] = Profiles.Any(p => p.Name == name) ? name : "";
        }
        if (Options.DeltaRef is not ("own" or "optimal" or "session")) Options.DeltaRef = "own";
        if (Options.MapRotation is not (0 or 90 or 180 or 270)) Options.MapRotation = 0;
        Options.AbsStrength = Math.Clamp(Options.AbsStrength, 0, 100);
        if (Options.Alarm is { Hour: < 0 or > 23 } or { Minute: < 0 or > 59 }) Options.Alarm = null;
        if (Options.AlarmRepeat is not (RaceAlarm.Once or RaceAlarm.Hourly or RaceAlarm.Daily)) Options.AlarmRepeat = RaceAlarm.Once;
        if (Options.PitLoss != 0) Options.PitLoss = Math.Clamp(Options.PitLoss, OverlayOptions.MinPitLoss, OverlayOptions.MaxPitLoss);
        return this;
    }

    private static void FillLayout(Dictionary<string, OverlayLayout> layout)
    {
        foreach (OverlayInfo info in OverlayInfo.All)
        {
            if (!layout.TryGetValue(info.Id, out OverlayLayout? l) || l is null)
                layout[info.Id] = l = new() { X = info.X, Y = info.Y };
            l.Scale = Math.Clamp(l.Scale, OverlayLayout.MinScale, OverlayLayout.MaxScale);
        }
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
