using System.Diagnostics;
using System.Windows.Threading;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Besitzt alle Overlay-Fenster: Sichtbarkeit, Einstellungen, Bearbeiten-Modus und Zeichentakt.</summary>
public sealed class OverlayManager
{
    private readonly ICarSource _source;
    private readonly DemoSource _example = new();
    private readonly Dictionary<string, OverlayWindow> _windows = [];
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly AppSettings _settings;
    private bool _editing, _drawing;
    private (string Action, long At)? _pressed;

    /// <summary>Position wurde mit der Maus geändert oder zurückgeholt.</summary>
    public event Action? PositionChanged;

    /// <summary>Eine einmalige Erinnerung des Renn-Weckers ist vorbei und wurde gelöscht.</summary>
    public event Action? AlarmSpent;

    /// <summary>Viermal pro Sekunde: Besteht eine Verbindung?</summary>
    public event Action<bool>? Checked;

    public OverlayManager(ICarSource source, AppSettings settings)
    {
        _source = source;
        _settings = settings;
        foreach ((string id, Func<OverlayPanel> create) in Panels) Add(id, create());
        _check.Tick += (_, _) => UpdateVisibility();
    }

    /// <summary>Anzeigen, die es schon gibt.</summary>
    private static readonly Dictionary<string, Func<OverlayPanel>> Panels = new()
    {
        ["delta"] = () => new DeltaPanel(),
        ["gear"] = () => new GearPanel(),
        ["fuel"] = () => new FuelPanel(),
        ["input"] = () => new InputPanel(),
        ["laps"] = () => new LapTimesPanel(),
        ["stand"] = () => new StandingsPanel(),
        ["rel"] = () => new RelativePanel(),
        ["weather"] = () => new WeatherPanel(),
        ["info"] = () => new InfoPanel(),
        ["setup"] = () => new SetupPanel(),
        ["track"] = () => new TrackPanel(),
        ["radar"] = () => new RadarPanel(),
        ["flag"] = () => new FlagPanel(),
        ["inc"] = () => new IncidentPanel(),
        ["keyt"] = () => new KeypadPanel(),
        ["alarm"] = () => new AlarmPanel(),
    };

    public static bool IsBuilt(string id) => Panels.ContainsKey(id);

    public static OverlayPanel CreatePanel(string id) => Panels[id]();

    public void Start()
    {
        ApplyLayout();
        _check.Start();
    }

    /// <summary>Andere Anordnung übernehmen und nichts außerhalb der Monitore lassen.</summary>
    public void ApplyLayout()
    {
        ApplyProfile();
        foreach (OverlayWindow w in _windows.Values) w.Rescue();
    }

    public void Stop()
    {
        _check.Stop();
        SetDrawing(false);
        foreach (OverlayWindow w in _windows.Values) w.Close();
    }

    /// <summary>Aktives Profil samt gemeinsamer Positionen übernehmen.</summary>
    public void ApplyProfile()
    {
        foreach ((string id, OverlayWindow w) in _windows)
        {
            Apply(id);
            w.MoveTo(_settings.Layout[id].X, _settings.Layout[id].Y);
        }
        UpdateVisibility();
    }

    /// <summary>Größe, Deckkraft und An/Aus einer Anzeige übernehmen.</summary>
    public void Apply(string id)
    {
        OverlayOptions o = _settings.Options;
        _source.DeltaRef = _example.DeltaRef = o.DeltaRef;
        _source.PitLoss = _example.PitLoss = o.PitLoss;
        if (id == "track" && _windows["inc"].Panel is IncidentPanel cut) cut.Flip = o.MapFlip;      // Ausschnitt so herum wie die Karte
        if (!_windows.TryGetValue(id, out OverlayWindow? w)) return;
        w.Panel.Scale = _settings.Layout[id].Scale / 100.0;
        if (w.Panel is GearPanel gear) gear.AbsStrength = _settings.Options.AbsStrength / 100.0;
        if (w.Panel is RelativePanel rel) (rel.Rubber, rel.Wetness) = (o.RelativeRubber, o.RelativeWetness);
        if (w.Panel is TrackPanel map) (map.Rotation, map.Flip) = (o.MapRotation, o.MapFlip);
        w.Panel.Alpha = _settings.Active.Overlays[id].Opacity / 100.0;
        UpdateVisibility();
    }

    /// <summary>Keypad-Taste: Boxenbefehl schicken und zeigen, was danach eingestellt ist.</summary>
    public void PressKey(string action)
    {
        if (_source.Read()?.PitMenu is not { } menu) return;
        IReadOnlyList<PitCommand> commands = menu.Commands(action, _settings.Keypad.FuelStep);
        _source.Send(commands);
        _pressed = (action, Stopwatch.GetTimestamp());
        Log.Note($"Keypad {action}: {string.Join(' ', commands.Select(c => $"{c.Mode}/{c.Value}"))}, vorher: {menu.Text(action)}");
        UpdateVisibility();
    }

    /// <summary>Sekunden seit dem letzten Tastendruck</summary>
    private double SincePress => _pressed is { } p ? Stopwatch.GetElapsedTime(p.At).TotalSeconds : double.PositiveInfinity;

    private const double ShowKeypad = 2.5, KeypadDelay = 0.15;       // iRacing braucht einen Moment, bis der neue Wert gemeldet wird

    private void UpdateKeypad(KeypadPanel panel, CarFrame? live)
    {
        if (SincePress >= ShowKeypad) panel.Show(null);
        else panel.Show(SincePress < KeypadDelay ? "…" : live?.PitMenu?.Text(_pressed!.Value.Action) ?? "–");
    }

    public void RecordTrackAgain() => _source.RecordTrackAgain();

    public bool Editing
    {
        get => _editing;
        set
        {
            _editing = value;
            foreach (OverlayWindow w in _windows.Values) w.Editing = value;
            UpdateVisibility();
        }
    }

    private void Add(string id, OverlayPanel panel)
    {
        var w = new OverlayWindow(OverlayInfo.All.First(o => o.Id == id).Name, panel);
        w.Moved += (x, y) =>
        {
            (_settings.Layout[id].X, _settings.Layout[id].Y) = (x, y);
            PositionChanged?.Invoke();
        };
        _windows[id] = w;
    }

    private void UpdateVisibility()
    {
        CarFrame? now = _source.Read();
        CheckAlarm(DateTime.Now);
        Checked?.Invoke(now is not null);
        bool any = false;
        foreach ((string id, OverlayWindow w) in _windows)
        {
            bool on = _settings.Active.Overlays[id].On;
            if (w.Panel is KeypadPanel k && !w.IsVisible) UpdateKeypad(k, now);
            Show(w, on && (_editing || Wanted(id, now)));
            // Wer nur bei Bedarf erscheint, muss sofort kommen. Deshalb läuft der Takt weiter, solange der Fahrer im Auto sitzt.
            any |= w.IsVisible || (on && OnDemand(id) && now is { OnTrack: true });
        }
        SetDrawing(any);
    }

    private DateTime? _alarm;

    /// <summary>Der Renn-Wecker richtet sich nur nach der Uhr und erscheint auch in der Garage und ohne iRacing.</summary>
    private void CheckAlarm(DateTime time)
    {
        OverlayOptions o = _settings.Options;
        _alarm = o.Alarm is { } a ? RaceAlarm.Current([a], o.AlarmRepeat, time) : null;
        ((AlarmPanel)_windows["alarm"].Panel).Show(_alarm);
        if (o.Alarm is null || !RaceAlarm.IsSpent(o.Alarm, o.AlarmRepeat, time)) return;
        o.Alarm = null;
        AlarmSpent?.Invoke();
    }

    private static bool OnDemand(string id) => id is "radar" or "flag" or "inc";

    /// <summary>Hat die Anzeige gerade etwas zu zeigen?</summary>
    private bool Wanted(string id, CarFrame? f) => id switch
    {
        // Das Setup gehört in Box und Garage, dort sitzt der Fahrer oft nicht im Auto.
        "setup" => f?.Tables?.Info.InBox == true,
        "alarm" => _alarm is not null,
        "keyt" => SincePress < ShowKeypad,
        "radar" => f is { OnTrack: true, Around.Radar: not null },
        "flag" => f is { OnTrack: true, Around.Flag: not null },
        "inc" => f is { OnTrack: true, Around.Incident: not null },
        _ => f is { OnTrack: true },
    };

    private static void Show(OverlayWindow w, bool show)
    {
        if (show == w.IsVisible) return;
        if (show) w.Show(); else w.Hide();
    }

    /// <summary>Der Zeichentakt läuft nur, wenn etwas zu sehen ist. Sonst würde das Programm im Leerlauf rechnen.</summary>
    private void SetDrawing(bool on)
    {
        if (_drawing == on) return;
        _drawing = on;
        if (on) FrameClock.Start(Draw); else FrameClock.Stop();
    }

    private void Draw()
    {
        // Beim Bearbeiten Beispieldaten, wenn gerade keine echten da sind.
        CarFrame? live = _source.Read(), example = _editing ? _example.Example() : null;
        foreach ((string id, OverlayWindow w) in _windows)
        {
            if (w.Panel is KeypadPanel k)
            {
                if (w.IsVisible) UpdateKeypad(k, live);
                continue;
            }
            if (w.Panel is AlarmPanel) continue;
            bool wanted = Wanted(id, live);
            CarFrame? frame = _editing && (live is not { OnTrack: true } || (OnDemand(id) && !wanted)) ? example : live;
            if (OnDemand(id) && !_editing)
            {
                bool show = wanted && _settings.Active.Overlays[id].On;
                if (show && !w.IsVisible) w.Panel.Update(live!);        // nicht kurz das letzte Bild von vorhin zeigen
                Show(w, show);
            }
            if (w.IsVisible && frame is not null) w.Panel.Update(frame);
        }
    }
}
