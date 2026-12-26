using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Start in Schritt 1: nur der Demo-Modus mit "Gang &amp; Tempo".
/// --demo            Demo-Daten
/// --anzahl N        N Kopien des Overlays (Leistungsmessung)
/// --bild DATEI      ein Bild der Anzeige speichern und beenden
/// --messen S DATEI S Sekunden messen, Ergebnis in DATEI schreiben, beenden</summary>
public static class Program
{
    private const double MaxFps = 60;

    [STAThread]
    public static void Main(string[] args)
    {
        if (!args.Contains("--demo"))
        {
            MessageBox.Show("Die Verbindung zu iRacing folgt in Schritt 3.\nBitte vorerst mit --demo starten.",
                "iRacing Overlay");
            return;
        }

        int picture = Array.IndexOf(args, "--bild");
        if (picture >= 0 && picture + 1 < args.Length)
        {
            SavePicture(args[picture + 1]);
            return;
        }

        int count = Math.Clamp(IntAfter(args, "--anzahl") ?? 1, 1, 30);
        int measure = Array.IndexOf(args, "--messen");
        double? seconds = IntAfter(args, "--messen");
        string? file = seconds is not null && measure + 2 < args.Length ? args[measure + 2] : null;

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var status = new TextBlock { Margin = new Thickness(0, 0, 0, 12), Text = "Messung läuft …" };
        app.MainWindow = ControlWindow(status);

        var panels = new List<GearPanel>();
        for (int i = 0; i < count; i++)
        {
            var panel = new GearPanel(1.0);
            panels.Add(panel);
            double left = count == 1 ? 860 : 40 + i % 5 * 340, top = count == 1 ? 230 : 60 + i / 5 * 100;
            new OverlayWindow("Gang & Tempo", panel, left, top, 0.35).Show();
        }

        Run(app, new DemoSource(), panels, status, seconds, file);
        // Ohne Aktivierung, damit auch das Hilfsfenster niemandem den Fokus nimmt.
        app.MainWindow.ShowActivated = false;
        app.MainWindow.Show();
        app.Run();
    }

    private static void Run(Application app, ICarSource source, List<GearPanel> panels, TextBlock status,
        double? seconds, string? file)
    {
        var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        double next = 0, windowStart = 0, last = 0, worst = 0, totalWorst = 0;
        int frames = 0, draws = 0, totalFrames = 0, ticks = 0;
        TimeSpan cpuStart = process.TotalProcessorTime, cpuFirst = cpuStart;

        CompositionTarget.Rendering += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds;
            ticks++;
            // Toleranz: Bildschirmtakte schwanken leicht und dürfen bei 60 Hz nicht ausgelassen werden.
            if (now < next - 0.25 / MaxFps) return;
            next = Math.Max(next + 1 / MaxFps, now);

            if (source.Read() is { } frame)
            {
                GearView view = GearView.From(frame);
                foreach (GearPanel p in panels)
                    if (p.Show(view)) draws++;
            }
            frames++;
            totalFrames++;
            worst = Math.Max(worst, now - last);
            if (now > 2) totalWorst = Math.Max(totalWorst, now - last);     // Startphase nicht werten
            last = now;

            if (now - windowStart >= 1)
            {
                process.Refresh();
                TimeSpan cpu = process.TotalProcessorTime;
                double span = now - windowStart;
                status.Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} Overlay(s) · {1:F0} Bilder/s · längste Pause {2:F0} ms · Prozessor {3:F1} %",
                    panels.Count, frames / span, worst * 1000, CpuPercent(cpu - cpuStart, span));
                (cpuStart, windowStart, frames, worst) = (cpu, now, 0, 0);
            }

            if (seconds is { } s && now >= s)
            {
                seconds = null;
                process.Refresh();
                string line = string.Format(CultureInfo.InvariantCulture,
                    "overlays={0} sekunden={1:F1} bilder_pro_s={2:F1} neu_gezeichnet_pro_s={3:F1} laengste_pause_ms={4:F0} cpu_prozent_gesamt={5:F2} ram_mb={6:F0} wpf_takte_pro_s={7:F1}",
                    panels.Count, now, totalFrames / now, draws / now / panels.Count, totalWorst * 1000,
                    CpuPercent(process.TotalProcessorTime - cpuFirst, now), process.WorkingSet64 / 1048576.0, ticks / now);
                if (file is not null) File.AppendAllText(file, line + Environment.NewLine);
                app.Shutdown();
            }
        };
    }

    /// <summary>Anteil am ganzen Prozessor (alle Kerne = 100 %), wie im Task-Manager.</summary>
    private static double CpuPercent(TimeSpan used, double seconds) =>
        used.TotalSeconds / seconds / Environment.ProcessorCount * 100;

    /// <summary>Vorläufiges Hilfsfenster zum Beenden. Wird in Schritt 2 durch das Config-Fenster ersetzt.</summary>
    private static Window ControlWindow(TextBlock status)
    {
        var quit = new Button { Content = "Demo beenden", Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Left };
        var window = new Window
        {
            Title = "iRacing Overlay – Demo",
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.CanMinimize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new StackPanel { Margin = new Thickness(20), MinWidth = 420, Children = { status, quit } },
        };
        quit.Click += (_, _) => window.Close();
        return window;
    }

    /// <summary>Anzeige ohne Transparenz als PNG speichern (150 % wie die Bilder in "referenz").</summary>
    private static void SavePicture(string file)
    {
        var panel = new GearPanel(1.5);
        panel.Show(GearView.From(DemoSource.At(10.2)));
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        var bitmap = new RenderTargetBitmap((int)panel.Width, (int)panel.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using FileStream stream = File.Create(file);
        png.Save(stream);
    }

    private static int? IntAfter(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out int v) ? v : null;
    }
}
