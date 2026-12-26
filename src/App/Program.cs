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
/// Prüfhilfen, die sich sofort wieder beenden:
/// --bild ORDNER         Bilder aller fertigen Anzeigen
/// --bild-config DATEI   Bild des Config-Fensters, mit --optionen aufgeklappt
/// --messen S DATEI      S Sekunden Leistung messen, mit --anzahl N Kopien
/// --rohwerte S DATEI    S Sekunden echte iRacing-Werte mitschreiben, ohne Fenster</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });

        FrameClock.UseThread = !args.Contains("--takt-wpf");
        if (After(args, "--bild") is { } picture) { DevTools.SavePanelPictures(picture); return; }
        if (After(args, "--bild-config") is { } config) { DevTools.SaveConfigPicture(config, args.Contains("--optionen")); return; }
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
        using StreamWriter? recording = After(args, "--mitschreiben") is { } record ? new StreamWriter(record) : null;
        // "using" schließt in umgekehrter Reihenfolge: erst die Quelle mit ihrem Thread, dann die Datei.
        using ICarSource source = args.Contains("--demo")
            ? new DemoSource()
            : new IRacingSource(After(args, "--bestrunden") ?? IRacingSource.ReferenceFolder,
                recording is null ? null : f => DevTools.Record(recording, f), mapFolder: After(args, "--karten") ?? IRacingSource.MapFolder);
        Run(app, source, new SettingsStore(After(args, "--einstellungen") ?? SettingsStore.DefaultPath));
    }

    private static void Run(Application app, ICarSource source, SettingsStore store)
    {
        bool demo = source is DemoSource;
        AppSettings settings = store.Load();
        var overlays = new OverlayManager(source, settings);

        // Beim Ziehen eines Reglers nicht bei jedem Zwischenwert auf die Platte schreiben.
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        save.Tick += (_, _) => { save.Stop(); store.Save(settings); };
        void SaveSoon() { save.Stop(); save.Start(); }

        var model = new ConfigModel(settings,
            id => { overlays.Apply(id); SaveSoon(); },
            () => { overlays.ApplyProfile(); SaveSoon(); })
        {
            Status = demo ? "Demo-Modus" : "Warte auf iRacing",
        };
        overlays.Checked += connected =>
        {
            model.Connected = connected;
            if (!demo) model.Status = connected ? "iRacing verbunden" : "Warte auf iRacing";
        };
        overlays.PositionChanged += SaveSoon;

        var window = new ConfigWindow(model);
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

        overlays.Start();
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
