using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Startparameter:
/// --demo                Demo-Daten statt iRacing
/// --einstellungen DATEI andere Einstellungsdatei (zum Testen)
/// Prüfhilfen, die sich sofort wieder beenden:
/// --bild DATEI          Bild von "Gang &amp; Tempo"
/// --bild-config DATEI   Bild des Config-Fensters, mit --optionen aufgeklappt
/// --messen S DATEI      S Sekunden Leistung messen, mit --anzahl N Kopien</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });

        if (After(args, "--bild") is { } picture) { DevTools.SaveGearPicture(picture); return; }
        if (After(args, "--bild-config") is { } config) { DevTools.SaveConfigPicture(config, args.Contains("--optionen")); return; }
        if (Number(After(args, "--messen")) is { } seconds && After(args, "--messen", 2) is { } file)
        {
            DevTools.Measure(app, Math.Clamp(Number(After(args, "--anzahl")) ?? 1, 1, 30), seconds, file);
            app.Run();
            return;
        }
        Run(app, args.Contains("--demo"), new SettingsStore(After(args, "--einstellungen") ?? SettingsStore.DefaultPath));
    }

    private static void Run(Application app, bool demo, SettingsStore store)
    {
        AppSettings settings = store.Load();
        // Die Verbindung zu iRacing kommt in Schritt 3, bis dahin gibt es nur die Demo-Quelle.
        var overlays = new OverlayManager(demo ? new DemoSource() : null, settings.Active);

        // Beim Ziehen eines Reglers nicht bei jedem Zwischenwert auf die Platte schreiben.
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        save.Tick += (_, _) => { save.Stop(); store.Save(settings); };
        void SaveSoon() { save.Stop(); save.Start(); }

        var model = new ConfigModel(settings,
            id => { overlays.Apply(id); SaveSoon(); },
            () => { overlays.ApplyProfile(settings.Active); SaveSoon(); })
        {
            Connected = demo,
            Status = demo ? "Demo-Modus" : "Warte auf iRacing",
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
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        }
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
