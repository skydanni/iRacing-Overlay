using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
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
    private readonly Action _profileChanged, _settingChanged;
    private string _page = "Overlays", _status = "";
    private bool _connected;

    public ConfigModel(AppSettings settings, Action<string> overlayChanged, Action profileChanged, Action settingChanged)
    {
        (_settings, _overlayChanged, _profileChanged, _settingChanged) = (settings, overlayChanged, profileChanged, settingChanged);
        Rows = BuildRows();
        Profiles = BuildProfiles();
        Keypad = new(settings, Changed);
        General = new(settings, Changed);
        string[] names = ["Training und Testfahrt", "Qualifying", "Rennen"];
        SessionRows = [.. AppSettings.Sessions.Select((s, i) => new SessionRow(s.Session, names[i], settings, this))];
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
            foreach (ProfileRow p in Profiles) p.Notify(nameof(ProfileRow.Active));
            _profileChanged();
        }
    }

    public IReadOnlyList<ProfileRow> Profiles { get; private set; }
    public IReadOnlyList<SessionRow> SessionRows { get; }
    public KeypadPage Keypad { get; }
    public GeneralPage General { get; }

    public bool AutoProfile { get => _settings.AutoProfile; set { _settings.AutoProfile = value; Notify(); Changed(); } }
    public string StartMode { get => _settings.StartMode; set { if (value == _settings.StartMode) return; _settings.StartMode = value; Notify(); Changed(); StartModeChanged?.Invoke(); } }

    public event Action? StartModeChanged;

    public void Changed() => _settingChanged();

    public void Rename(Profile p, string name)
    {
        _settings.RenameProfile(p, name);
        RefreshProfiles();
    }

    public void AddProfile(Profile from, string name)
    {
        _settings.AddProfile(from, name);
        RefreshProfiles();
    }

    public void Delete(ProfileRow row)
    {
        if (!row.Confirm)
        {
            foreach (ProfileRow r in Profiles) r.Confirm = r == row;
            return;
        }
        _settings.DeleteProfile(row.Profile);
        RefreshProfiles();
        _profileChanged();
    }

    /// <summary>Alles neu anzeigen, wenn sich die Einstellungen im Ganzen geändert haben</summary>
    public void Refresh()
    {
        RefreshProfiles();
        Keypad.Refresh();
        General.Refresh();
        Notify(nameof(AutoProfile));
        Notify(nameof(StartMode));
        _profileChanged();
    }

    private void RefreshProfiles()
    {
        Rows = BuildRows();
        Profiles = BuildProfiles();
        Notify(nameof(Rows));
        Notify(nameof(Profiles));
        Notify(nameof(ProfileNames));
        Notify(nameof(ActiveProfile));
        foreach (SessionRow s in SessionRows)
        {
            s.Notify(nameof(SessionRow.Choices));
            s.Notify(nameof(SessionRow.Choice));
        }
        Changed();
    }

    private List<ProfileRow> BuildProfiles() => [.. _settings.Profiles.Select(p => new ProfileRow(p, this))];

    public string Page
    {
        get => _page;
        set
        {
            _page = value;
            Keypad.Cancel();
            Notify();
            foreach (string name in new[] { nameof(OnOverlays), nameof(OnProfiles), nameof(OnKeypad), nameof(OnStart), nameof(OnGeneral) }) Notify(name);
        }
    }

    public bool OnOverlays => _page == "Overlays";
    public bool OnProfiles => _page == "Profile";
    public bool OnKeypad => _page == "Keypad";
    public bool OnStart => _page == "Start";
    public bool OnGeneral => _page == "Allgemein";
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
