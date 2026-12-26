using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

/// <summary>Eine Zeile der Seite "Overlays". An/Aus und Deckkraft gehören zum aktiven Profil, der Rest gilt für alle.</summary>
public sealed class OverlayRow(OverlayInfo info, AppSettings settings, Action<string> changed) : Observable
{
    private const int DefaultPitLoss = 25;
    private readonly OverlaySettings _s = settings.Active.Overlays[info.Id];
    private readonly OverlayLayout _layout = settings.Layout[info.Id];
    private readonly OverlayOptions _options = settings.Options;
    private bool _expanded;

    public string Name => info.Name;
    public string Hint => OverlayManager.IsBuilt(info.Id) ? "" : "folgt";
    public bool IsDelta => info.Id == "delta";
    public bool IsTrack => info.Id == "track";
    public bool IsGear => info.Id == "gear";
    public bool HasOptions => IsDelta || IsTrack || IsGear;

    public bool On { get => _s.On; set { _s.On = value; Changed(); } }
    public int Scale { get => _layout.Scale; set { _layout.Scale = value; Changed(); } }
    public int Opacity { get => _s.Opacity; set { _s.Opacity = value; Changed(); } }
    public bool Expanded { get => _expanded; set { _expanded = value; Notify(); } }

    public string DeltaRef { get => _options.DeltaRef; set { _options.DeltaRef = value; Changed(); } }
    public int AbsStrength { get => _options.AbsStrength; set { _options.AbsStrength = value; Changed(); } }
    public int MapRotation { get => _options.MapRotation; set { _options.MapRotation = value; Changed(); } }
    public bool MapFlip { get => _options.MapFlip; set { _options.MapFlip = value; Changed(); } }

    public bool PitFixed
    {
        get => _options.PitLoss > 0;
        set
        {
            if (value == PitFixed) return;
            _options.PitLoss = value ? DefaultPitLoss : 0;
            Changed();
            Notify(nameof(PitSeconds));
        }
    }

    public int PitSeconds
    {
        get => PitFixed ? _options.PitLoss : DefaultPitLoss;
        set { if (PitFixed) { _options.PitLoss = value; Changed(); } }
    }

    private void Changed([CallerMemberName] string? name = null)
    {
        Notify(name);
        changed(info.Id);
    }
}

public sealed class ConfigModel : Observable
{
    private readonly AppSettings _settings;
    private readonly Action<string> _overlayChanged;
    private readonly Action _profileChanged;
    private string _page = "Overlays", _status = "";
    private bool _connected;

    public ConfigModel(AppSettings settings, Action<string> overlayChanged, Action profileChanged)
    {
        (_settings, _overlayChanged, _profileChanged) = (settings, overlayChanged, profileChanged);
        Rows = BuildRows();
    }

    public IReadOnlyList<OverlayRow> Rows { get; private set; }
    public IEnumerable<string> ProfileNames => _settings.Profiles.Select(p => p.Name);

    public string ActiveProfile
    {
        get => _settings.ActiveProfile;
        set
        {
            if (value is null || value == _settings.ActiveProfile) return;
            _settings.ActiveProfile = value;
            Rows = BuildRows();
            Notify();
            Notify(nameof(Rows));
            _profileChanged();
        }
    }

    public string Page
    {
        get => _page;
        set { _page = value; Notify(); Notify(nameof(OnOverlays)); }
    }

    public bool OnOverlays => _page == "Overlays";
    public string Status { get => _status; set { if (_status != value) { _status = value; Notify(); } } }
    public bool Connected { get => _connected; set { if (_connected != value) { _connected = value; Notify(); } } }

    private List<OverlayRow> BuildRows() =>
        [.. OverlayInfo.All.Select(i => new OverlayRow(i, _settings, _overlayChanged))];
}

/// <summary>Verbindet eine Gruppe von Auswahlknöpfen mit einem einzelnen Wert.</summary>
public sealed class ChoiceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(System.Convert.ToString(value, CultureInfo.InvariantCulture), (string)parameter, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? System.Convert.ChangeType(parameter, targetType, CultureInfo.InvariantCulture) : Binding.DoNothing;
}
