using System.Reflection;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Eine Zeile der Seite "Profile"</summary>
public sealed class ProfileRow(Profile profile, ConfigModel model) : Observable
{
    private bool _confirm;

    public Profile Profile => profile;
    public string Name { get => profile.Name; set { if (value != profile.Name) model.Rename(profile, value); } }
    public bool Active { get => model.ActiveProfile == profile.Name; set { if (value) model.ActiveProfile = profile.Name; } }
    public bool CanDelete => model.Profiles.Count > 1;

    /// <summary>Löschen braucht einen zweiten Klick.</summary>
    public bool Confirm { get => _confirm; set { _confirm = value; Notify(); Notify(nameof(DeleteText)); } }
    public string DeleteText => _confirm ? "Wirklich löschen?" : "Löschen";
}

/// <summary>Zuordnung einer Session zu einem Profil</summary>
public sealed class SessionRow(string session, string name, AppSettings settings, ConfigModel model) : Observable
{
    private const string None = "nicht wechseln";

    public string Name => name;
    public IEnumerable<string> Choices => [None, .. model.ProfileNames];

    public string Choice
    {
        get => settings.SessionProfiles[session] is { Length: > 0 } p ? p : None;
        set
        {
            if (value is null) return;
            settings.SessionProfiles[session] = value == None ? "" : value;
            Notify();
            model.Changed();
        }
    }
}

/// <summary>Eine Zeile der Seite "Keypad"</summary>
public sealed class KeyRow(KeypadAction action, AppSettings settings) : Observable
{
    private bool _waiting;

    public string Id => action.Id;
    public string Name => action.Name;
    public int Key { get => settings.Keypad.Keys[action.Id]; set { settings.Keypad.Keys[action.Id] = value; Notify(nameof(KeyText)); Notify(nameof(HasKey)); } }
    public bool HasKey => Key != 0;
    public bool Waiting { get => _waiting; set { _waiting = value; Notify(); Notify(nameof(KeyText)); } }
    public string KeyText => _waiting ? "Taste drücken …" : KeyNames.Of(Key);
}

/// <summary>Seite "Keypad": Belegung ändern und Tasten-Diagnose</summary>
public sealed class KeypadPage : Observable
{
    private readonly AppSettings _settings;
    private readonly Action _changed;
    private string _message = "", _last = "Noch keine Taste gedrückt";

    public KeypadPage(AppSettings settings, Action changed)
    {
        (_settings, _changed) = (settings, changed);
        Rows = [.. KeypadAction.All.Select(a => new KeyRow(a, settings))];
    }

    public IReadOnlyList<KeyRow> Rows { get; }
    public KeyRow? Waiting => Rows.FirstOrDefault(r => r.Waiting);

    /// <summary>true = die nächste Taste soll belegt werden</summary>
    public event Action<bool>? CaptureChanged;

    public bool On { get => _settings.Keypad.On; set { _settings.Keypad.On = value; Notify(); _changed(); } }
    public int FuelStep { get => _settings.Keypad.FuelStep; set { _settings.Keypad.FuelStep = value; Notify(); _changed(); } }
    public string Message { get => _message; private set { _message = value; Notify(); } }
    public string LastKey { get => _last; private set { _last = value; Notify(); } }

    /// <summary>Auf die Taste für eine Zeile warten, ein zweiter Klick bricht ab</summary>
    public void Wait(KeyRow row)
    {
        bool again = row.Waiting;
        Cancel();
        if (again) return;
        row.Waiting = true;
        Message = "Drücke die Taste für „" + row.Name + "“. Esc bricht ab.";
        CaptureChanged?.Invoke(true);
    }

    public void Cancel()
    {
        if (Waiting is not { } row) return;
        row.Waiting = false;
        Message = "";
        CaptureChanged?.Invoke(false);
    }

    public void Assign(int key)
    {
        if (Waiting is not { } row) return;
        row.Waiting = false;
        Message = "";
        if (key == KeyCode.Escape) return;
        if (KeyCode.UsedByIRacing(key)) Message = $"{KeyNames.Of(key)} ist in iRacing schon belegt (Active Reset oder Chat) und bleibt deshalb frei.";
        else if (Rows.FirstOrDefault(r => r != row && r.Key == key) is { } other) Message = $"{KeyNames.Of(key)} ist schon belegt: {other.Name}. Bitte eine andere Taste wählen.";
        else Set(row, key);
    }

    public void Clear(KeyRow row)
    {
        Cancel();
        Set(row, 0);
    }

    public void UseNumpad()
    {
        Cancel();
        _settings.Keypad.UseNumpad();
        Refresh();
        _changed();
    }

    public void Saw(int key) =>
        LastKey = KeyNames.Of(key) + (Rows.FirstOrDefault(r => r.Key == key) is { } r ? " → " + r.Name : KeyCode.UsedByIRacing(key) ? " → bleibt für iRacing frei" : " → nicht belegt");

    public void Refresh()
    {
        foreach (KeyRow r in Rows) r.Key = _settings.Keypad.Keys[r.Id];
        Notify(nameof(On));
        Notify(nameof(FuelStep));
    }

    private void Set(KeyRow row, int key)
    {
        row.Key = key;
        _changed();
    }
}

/// <summary>Seite "Allgemein"</summary>
public sealed class GeneralPage(AppSettings settings, Action changed) : Observable
{
    private string _message = "";
    private bool _canUndo;

    public bool LogOn { get => settings.Log; set { settings.Log = value; Notify(); changed(); } }
    public string Message { get => _message; set { _message = value; Notify(); } }
    public bool CanUndo { get => _canUndo; set { _canUndo = value; Notify(); } }
    public static string Version => Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
    public void Refresh() => Notify(nameof(LogOn));
}
