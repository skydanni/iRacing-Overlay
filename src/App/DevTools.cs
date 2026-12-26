using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Prüfhilfen: Bilder ohne sichtbares Fenster und Leistungsmessung.</summary>
internal static class DevTools
{
    /// <summary>Anzeige ohne Transparenz als PNG (150 % wie die Bilder in "referenz").</summary>
    public static void SaveGearPicture(string file)
    {
        var panel = new GearPanel(1.5);
        panel.Update(DemoSource.At(10.2));
        SavePng(panel, panel.Width, panel.Height, 1, file);
    }

    /// <summary>Config-Fenster als PNG, ohne es zu öffnen.</summary>
    public static void SaveConfigPicture(string file, bool expanded)
    {
        AppSettings settings = new AppSettings().Normalize();
        settings.Active.Overlays["input"].On = false;
        var model = new ConfigModel(settings, _ => { }, () => { }) { Status = "Demo-Modus", Connected = true };
        if (expanded)
        {
            foreach (OverlayRow r in model.Rows.Where(r => r.HasOptions)) r.Expanded = true;
            model.Rows.First(r => r.IsTrack).PitFixed = true;
        }
        var window = new ConfigWindow(model);
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.DataContext = model;
        SavePng(root, 1080, expanded ? 1060 : 800, 2, file);
    }

    private static void SavePng(FrameworkElement element, double width, double height, double zoom, string file)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        // Datenbindungen und Vorlagen fertig aufbauen lassen
        element.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)(width * zoom), (int)(height * zoom), 96 * zoom, 96 * zoom, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using FileStream stream = File.Create(file);
        png.Save(stream);
    }

    /// <summary>Kopien des Overlays zeigen, messen, Ergebnis anhängen und beenden.</summary>
    public static void Measure(Application app, int count, int seconds, string file)
    {
        const double maxFps = 60;
        var source = new DemoSource();
        var panels = new List<GearPanel>();
        for (int i = 0; i < count; i++)
        {
            var panel = new GearPanel(1) { Opacity = 0.35 };
            panels.Add(panel);
            var w = new OverlayWindow("Messung", panel);
            w.Show();
            w.MoveTo(40 + i % 5 * 340, 60 + i / 5 * 100);
        }

        var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        TimeSpan cpuStart = process.TotalProcessorTime;
        double next = 0, last = 0, worst = 0;
        int frames = 0, draws = 0;
        CompositionTarget.Rendering += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds;
            // Toleranz: Bildschirmtakte schwanken leicht und dürfen bei 60 Hz nicht ausgelassen werden.
            if (now < next - 0.25 / maxFps) return;
            next = Math.Max(next + 1 / maxFps, now);
            GearView view = GearView.From(source.Read());
            foreach (GearPanel p in panels)
                if (p.Show(view)) draws++;
            frames++;
            if (now > 2) worst = Math.Max(worst, now - last);       // Startphase nicht werten
            last = now;
            if (now < seconds) return;

            process.Refresh();
            double cpu = (process.TotalProcessorTime - cpuStart).TotalSeconds / now / Environment.ProcessorCount * 100;
            bool sim = Process.GetProcessesByName("iRacingSim64DX11").Length > 0;
            File.AppendAllText(file, string.Format(CultureInfo.InvariantCulture,
                "overlays={0} sekunden={1:F1} bilder_pro_s={2:F1} neu_gezeichnet_pro_s={3:F1} laengste_pause_ms={4:F0} cpu_prozent_gesamt={5:F2} ram_mb={6:F0} simulator_lief={7}{8}",
                count, now, frames / now, draws / now / count, worst * 1000, cpu, process.WorkingSet64 / 1048576.0, sim ? "ja" : "nein", Environment.NewLine));
            app.Shutdown();
        };
    }
}
