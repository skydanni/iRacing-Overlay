using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Startparameter:
/// --demo                Demo-Daten statt iRacing
/// --einstellungen DATEI andere Einstellungsdatei (zum Testen)
/// --mitschreiben DATEI  jeden Messpunkt aus iRacing mitschreiben (für tests/testfahrt.py)
/// --bestrunden ORDNER   anderer Ordner für Bestrunden (zum Testen)
/// --karten ORDNER       anderer Ordner für Streckenkarten (zum Testen)
/// Für die Startarten, trägt das Programm selbst ein:
/// --minimiert           ohne Fenster im Vordergrund starten
/// --mit-iracing         ebenso, und mit dem Simulator wieder beenden
/// --warten              Wartedienst: startet das Programm, sobald der Simulator läuft
/// Prüfhilfen, die sich sofort wieder beenden:
/// --bild ORDNER         Bilder aller fertigen Anzeigen
/// --bild-config DATEI   Bild des Config-Fensters, mit --optionen aufgeklappt, mit --seite NAME eine andere Seite
/// --messen S DATEI      S Sekunden Leistung messen, mit --anzahl N Kopien
/// --rohwerte S DATEI    S Sekunden echte iRacing-Werte mitschreiben, ohne Fenster</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains(Startup.Wait)) { Startup.WaitForSimulator(); return; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });

        FrameClock.UseThread = !args.Contains("--takt-wpf");
        if (After(args, "--bild") is { } picture) { DevTools.SavePanelPictures(picture); return; }
        if (After(args, "--bild-config") is { } config) { DevTools.SaveConfigPicture(config, args.Contains("--optionen"), After(args, "--seite") ?? "Overlays"); return; }
        if (Number(After(args, "--messen")) is { } seconds && After(args, "--messen", 2) is { } file)
        {
            DevTools.Measure(app, Math.Clamp(Number(After(args, "--anzahl")) ?? 1, 1, 30), seconds, file);
            app.Run();
            return;
        }
        if (Number(After(args, "--rohwerte")) is { } duration && After(args, "--rohwerte", 2) is { } log)
        {
            DevTools.LogLive(duration, log);
            return;
        }
        // Demo und Testläufe dürfen neben dem normalen Programm laufen und ändern nichts am Autostart.
        bool normal = !args.Contains("--demo") && After(args, "--einstellungen") is null && After(args, "--mitschreiben") is null;
        bool withSimulator = args.Contains(Startup.WithSimulator), minimized = withSimulator || args.Contains(Startup.Minimized);
        using IDisposable? once = normal ? Startup.OnlyOnce(!minimized, () => app.Dispatcher.BeginInvoke(() => BringToFront(app.MainWindow))) : null;
        if (normal && once is null) return;
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write("Fehler: " + e.Exception);
            e.Handled = true;       // ein Fehler in einer Anzeige soll nicht alle anderen mitnehmen
        };
        if (After(args, "--mitschreiben") is { } beside) (Log.File, Log.Enabled) = (beside + ".log", true);
        using StreamWriter? recording = After(args, "--mitschreiben") is { } record ? new StreamWriter(record) : null;
        // "using" schließt in umgekehrter Reihenfolge: erst die Quelle mit ihrem Thread, dann die Datei.
        using ICarSource source = args.Contains("--demo")
            ? new DemoSource()
            : new IRacingSource(After(args, "--bestrunden") ?? IRacingSource.ReferenceFolder,
                recording is null ? null : f => DevTools.Record(recording, f), mapFolder: After(args, "--karten") ?? IRacingSource.MapFolder);
        Run(app, source, new SettingsStore(After(args, "--einstellungen") ?? SettingsStore.DefaultPath), normal, minimized, withSimulator);
    }

    private static void BringToFront(Window? window)
    {
        if (window is null) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>Session wie in den Einstellungen: practice, qualify oder race</summary>
    private static string? SessionKind(CarFrame? f) => f?.Tables?.Info.Session switch
    {
        "RACE" => "race",
        "QUALIFYING" => "qualify",
        "TRAINING" or "TESTFAHRT" or "WARMUP" => "practice",
        _ => null,
    };

    private static void Run(Application app, ICarSource source, SettingsStore store, bool normal, bool minimized, bool withSimulator)
    {
        bool demo = source is DemoSource;
        AppSettings settings = store.Load();
        bool recording = Log.Enabled;
        Log.Enabled |= settings.Log;
        var overlays = new OverlayManager(source, settings);
        using var keys = new KeyHook();
        ConfigWindow? window = null;
        ConfigModel? model = null;

        // Beim Ziehen eines Reglers nicht bei jedem Zwischenwert auf die Platte schreiben.
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        save.Tick += (_, _) => { save.Stop(); store.Save(settings); };
        void SaveSoon() { save.Stop(); save.Start(); }

        void ApplyKeys()
        {
            bool use = settings.Keypad.On && model!.Connected && !demo;
            keys.Keys = settings.Keypad.Keys.Where(k => k.Value != 0).ToDictionary(k => k.Value, k => k.Key);
            keys.Active = use;
            keys.Running = use || (model!.OnKeypad && window is { IsVisible: true } && window.WindowState != WindowState.Minimized);
        }

        string? session = null;
        void FollowSession()
        {
            if (SessionKind(source.Read()) is not { } now || now == session || overlays.Editing) return;
            session = now;
            Log.Note("Session: " + now);
            if (settings.AutoProfile && settings.SessionProfiles[now] is { Length: > 0 } profile) model!.ActiveProfile = profile;
        }

        // Auch in der Garage. Während des Verschiebens nicht, sonst springen die Anzeigen unter der Maus weg.
        void FollowCar()
        {
            if (overlays.Editing || source.Read()?.Car is not { } car || !settings.UseCar(car)) return;
            Log.Note("Auto: " + car);
            overlays.ApplyLayout();
            model!.LayoutChanged();
            SaveSoon();
        }

        model = new ConfigModel(settings,
            id => { overlays.Apply(id); SaveSoon(); },
            () => { overlays.ApplyProfile(); SaveSoon(); },
            () => { Log.Enabled = recording || settings.Log; if (!settings.AutoProfile) session = null; SaveSoon(); })
        {
            Status = demo ? "Demo-Modus" : "Warte auf iRacing",
        };
        overlays.Checked += connected =>
        {
            if (connected != model.Connected) Log.Note(connected ? "iRacing verbunden" : "iRacing getrennt");
            model.Connected = connected;
            if (!demo) model.Status = connected ? "iRacing verbunden" : "Warte auf iRacing";
            if (!connected) session = null;
            FollowCar();
            FollowSession();
            ApplyKeys();
            model.AlarmRow.CheckAlarm();
        };
        overlays.AlarmSpent += () => { model.AlarmRow.AlarmCleared(); SaveSoon(); };
        keys.Pressed += overlays.PressKey;
        keys.Captured += model.Keypad.Assign;
        keys.Seen += key => { if (model.OnKeypad) model.Keypad.Saw(key); };
        model.Keypad.CaptureChanged += on => { ApplyKeys(); keys.Capture = on; };
        model.StartModeChanged += () =>
        {
            if (!normal) return;
            Startup.Apply(settings.StartMode);
            Startup.ApplyWaiter(settings.StartMode);
        };
        overlays.PositionChanged += SaveSoon;

        window = new ConfigWindow(model);
        app.MainWindow = window;
        EditBar? bar = null;
        void StopEditing()
        {
            if (bar is null) return;
            overlays.Editing = false;
            bar.Close();
            bar = null;
            // Config-Fenster zurückholen, aber nie über das Spiel, wenn der Nutzer gerade darin ist.
            if (Native.SimulatorInFront()) return;
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
        window.TrackAgainRequested += overlays.RecordTrackAgain;
        AppSettings? before = null;
        window.ImportRequested += file =>
        {
            AppSettings copy = settings.Clone();
            int count = 0;
            try { count = PythonImport.Apply(File.ReadAllText(file), settings); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("Import: " + e.Message); }
            if (count == 0)
            {
                model.General.Message = "Das ist keine Einstellungsdatei des alten Overlays. Es wurde nichts geändert.";
                return;
            }
            before = copy;
            model.Refresh();
            model.General.CanUndo = true;
            model.General.Message = $"Übernommen: {count} Positionen, Größe, Deckkraft und Optionen.";
        };
        window.UndoImportRequested += () =>
        {
            if (before is null) return;
            settings.CopyFrom(before);
            before = null;
            model.Refresh();
            model.General.CanUndo = false;
            model.General.Message = "Rückgängig gemacht.";
        };
        window.EditRequested += () =>
        {
            if (bar is not null) { StopEditing(); return; }
            overlays.Editing = true;
            bar = new EditBar();
            bar.Done += StopEditing;
            bar.Show();
            window.WindowState = WindowState.Minimized;     // Platz zum Ziehen
        };
        // Wer das Fenster über die Taskleiste zurückholt, ist mit dem Verschieben fertig.
        window.StateChanged += (_, _) => { if (window.WindowState != WindowState.Minimized) StopEditing(); };
        window.Closed += (_, _) =>
        {
            save.Stop();
            store.Save(settings);
            bar?.Close();
            overlays.Stop();
            app.Shutdown();
        };

        if (normal)
        {
            Startup.Apply(settings.StartMode);
            if (settings.StartMode == "iracing") Startup.ApplyWaiter(settings.StartMode);
        }
        if (withSimulator)
        {
            var end = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            end.Tick += (_, _) => { if (!Startup.SimulatorRuns()) window.Close(); };
            end.Start();
        }
        overlays.Start();
        if (minimized) (window.ShowActivated, window.WindowState) = (false, WindowState.Minimized);
        window.Show();
        app.Run();
    }

    private static string? After(string[] args, string name, int offset = 1)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + offset < args.Length ? args[i + offset] : null;
    }

    private static int? Number(string? text) =>
        int.TryParse(text, CultureInfo.InvariantCulture, out int v) ? v : null;
}
