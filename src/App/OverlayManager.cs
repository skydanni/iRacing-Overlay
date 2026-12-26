using System.Windows.Media;
using System.Windows.Threading;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Besitzt alle Overlay-Fenster: Sichtbarkeit, Einstellungen, Bearbeiten-Modus und Zeichentakt.</summary>
public sealed class OverlayManager
{
    private const double MaxFps = 60;

    private readonly ICarSource? _source;
    private readonly DemoSource _example = new();
    private readonly Dictionary<string, OverlayWindow> _windows = [];
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Profile _profile;
    private bool _editing, _drawing;
    private TimeSpan _next;

    /// <summary>Position wurde mit der Maus geändert oder zurückgeholt.</summary>
    public event Action? PositionChanged;

    /// <param name="source">null, solange es keine Datenquelle gibt</param>
    public OverlayManager(ICarSource? source, Profile profile)
    {
        _source = source;
        _profile = profile;
        Add("gear", new GearPanel(1));
        _check.Tick += (_, _) => UpdateVisibility();
    }

    /// <summary>Anzeigen, die es schon gibt.</summary>
    public static bool IsBuilt(string id) => id == "gear";

    public bool Connected => _source?.Read() is not null;

    public void Start()
    {
        ApplyProfile(_profile);
        foreach (OverlayWindow w in _windows.Values) w.Rescue();
        _check.Start();
    }

    public void Stop()
    {
        _check.Stop();
        SetDrawing(false);
        foreach (OverlayWindow w in _windows.Values) w.Close();
    }

    public void ApplyProfile(Profile profile)
    {
        _profile = profile;
        foreach ((string id, OverlayWindow w) in _windows)
        {
            Apply(id);
            w.MoveTo(profile.Overlays[id].X, profile.Overlays[id].Y);
        }
        UpdateVisibility();
    }

    /// <summary>Größe, Deckkraft und An/Aus einer Anzeige übernehmen.</summary>
    public void Apply(string id)
    {
        if (!_windows.TryGetValue(id, out OverlayWindow? w)) return;
        OverlaySettings s = _profile.Overlays[id];
        w.Panel.Scale = s.Scale / 100.0;
        w.Panel.Opacity = s.Opacity / 100.0;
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
            (_profile.Overlays[id].X, _profile.Overlays[id].Y) = (x, y);
            PositionChanged?.Invoke();
        };
        _windows[id] = w;
    }

    private void UpdateVisibility()
    {
        bool onTrack = _source?.Read() is { OnTrack: true };
        bool any = false;
        foreach ((string id, OverlayWindow w) in _windows)
        {
            bool show = _profile.Overlays[id].On && (_editing || onTrack);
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
        if (on) CompositionTarget.Rendering += Draw; else CompositionTarget.Rendering -= Draw;
    }

    private void Draw(object? sender, EventArgs e)
    {
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        if (now < _next - TimeSpan.FromSeconds(0.25 / MaxFps)) return;
        _next = now + TimeSpan.FromSeconds(1 / MaxFps);
        // Beim Bearbeiten Beispieldaten, wenn gerade keine echten da sind.
        CarFrame? frame = _source?.Read() is { OnTrack: true } live ? live : _editing ? _example.Read() : null;
        if (frame is null) return;
        foreach (OverlayWindow w in _windows.Values)
            if (w.IsVisible) w.Panel.Update(frame);
    }
}
