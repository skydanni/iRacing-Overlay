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

    /// <summary>Position wurde mit der Maus geändert oder zurückgeholt.</summary>
    public event Action? PositionChanged;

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
    };

    public static bool IsBuilt(string id) => Panels.ContainsKey(id);

    public static OverlayPanel CreatePanel(string id) => Panels[id]();

    public void Start()
    {
        ApplyProfile();
        foreach (OverlayWindow w in _windows.Values) w.Rescue();
        _check.Start();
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
        _source.DeltaRef = _example.DeltaRef = _settings.Options.DeltaRef;
        if (!_windows.TryGetValue(id, out OverlayWindow? w)) return;
        w.Panel.Scale = _settings.Layout[id].Scale / 100.0;
        if (w.Panel is GearPanel gear) gear.AbsStrength = _settings.Options.AbsStrength / 100.0;
        w.Panel.Alpha = _settings.Active.Overlays[id].Opacity / 100.0;
        UpdateVisibility();
    }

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
        Checked?.Invoke(now is not null);
        bool onTrack = now is { OnTrack: true };
        bool any = false;
        foreach ((string id, OverlayWindow w) in _windows)
        {
            // Das Setup gehört in Box und Garage, dort sitzt der Fahrer oft nicht im Auto.
            bool wanted = id == "setup" ? now?.Tables?.Info.InBox == true : onTrack;
            bool show = _settings.Active.Overlays[id].On && (_editing || wanted);
            any |= show;
            if (show == w.IsVisible) continue;
            if (show) w.Show(); else w.Hide();
        }
        SetDrawing(any);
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
        CarFrame? live = _source.Read(), frame = _editing && live is not { OnTrack: true } ? _example.Read() : live;
        if (frame is null) return;
        foreach (OverlayWindow w in _windows.Values)
            if (w.IsVisible) w.Panel.Update(frame);
    }
}
