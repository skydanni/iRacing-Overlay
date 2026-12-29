using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRacingOverlay.Core;
using IRacingOverlay.Sdk;

namespace IRacingOverlay.App;

/// <summary>Prüfhilfen: Bilder ohne sichtbares Fenster und Leistungsmessung.</summary>
internal static class DevTools
{
    /// <summary>Alle fertigen Anzeigen ohne Transparenz als PNG (150 % wie die Bilder in "referenz").</summary>
    public static void SavePanelPictures(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (OverlayInfo info in OverlayInfo.All.Where(i => OverlayManager.IsBuilt(i.Id)))
        {
            OverlayPanel panel = OverlayManager.CreatePanel(info.Id);
            panel.Scale = 1.5;
            if (panel is InputPanel input)
                for (double t = 5; t < 10.2; t += 1 / 60.0) input.Update(DemoSource.At(t), t);
            else panel.Update(DemoSource.At(10.2) with { Tables = DemoSource.TablesAt(10.2), Around = DemoSource.AroundAt(10.2) });
            SavePng(panel, panel.Width, panel.Height, 1, Path.Combine(folder, info.Id + ".png"));
        }
    }

    /// <summary>Werte aus dem laufenden Simulator mitschreiben, einmal pro Sekunde. Bestrunden bleiben unberührt.</summary>
    public static void LogLive(int seconds, string file)
    {
        using var source = new IRacingSource(null);
        using var writer = new StreamWriter(file);
        for (int i = 0; i < seconds; i++)
        {
            Thread.Sleep(1000);
            writer.WriteLine(source.Read()?.ToString() ?? "keine Verbindung");
        }
    }

    private static Tables? s_recorded;

    /// <summary>Messpunkt als eine Zeile, Namen wie im Python-Skript.</summary>
    public static void Record(TextWriter writer, CarFrame f)
    {
        if (f.SessionTime is null) return;
        try
        {
            writer.WriteLine(JsonSerializer.Serialize(new
            {
                st = f.SessionTime, on_track = f.OnTrack, @ref = f.DeltaRef,
                gear = f.Gear, kmh = f.Kmh, rpm = f.Rpm, shift_rpm = f.ShiftRpm, tc = f.Tc, abs_ = f.Abs, abs_on = f.AbsActive, tc_on = f.TcActive,
                thr = f.Throttle, brk = f.Brake, steer = f.Steering, pit = f.Pit, limiter = f.Limiter, outlap = f.OutLap,
                delta = f.RawDelta, best = f.Best, lap_cur = f.LapTime, fuel = f.Fuel.Liters, f_cur = f.Fuel.Current, f_avg = f.Fuel.Average,
                f_last = f.Fuel.Last, lap_prog = f.Fuel.Progress, race_laps = f.Fuel.RaceLaps, race_est = f.Fuel.Estimated,
                nah = f.Around?.Radar is not { } r ? null : new
                {
                    r.Spotter, r.Front, r.Rear, r.Stamp, Cars = r.Cars.Select(c => new object[] { c.Index, c.Lane, Math.Round(c.Raw, 3), Math.Round(c.Ahead, 3) }),
                },
                box = f.PitMenu is not { } m ? null : new object?[] { m.Flags, m.Fuel, m.Compound, m.Room, m.AutoFuel },
                um = ReferenceEquals(f.Tables, s_recorded) || f.SessionTime % 2 >= 0.1 ? null : TableRecord.Of(f.Around),
                tab = ReferenceEquals(f.Tables, s_recorded) || f.SessionTime % 2 >= 0.1 ? null : TableRecord.Of(f.Tables),
            }));
            s_recorded = f.Tables;
        }
        catch (IOException) { }     // Platte voll: Mitschrift fehlt, das Overlay läuft weiter
    }

    /// <summary>Config-Fenster als PNG, ohne es zu öffnen.</summary>
    public static void SaveConfigPicture(string file, bool expanded, string page)
    {
        AppSettings settings = new AppSettings().Normalize();
        settings.Active.Overlays["input"].On = false;
        var model = new ConfigModel(settings, _ => { }, () => { }, () => { }) { Status = "Demo-Modus", Connected = true };
        model.Page = page;
        if (page != "Overlays")      // alles zeigen, was die Seite kann
        {
            model.AutoProfile = model.Keypad.On = model.General.LogOn = true;
            expanded = false;
        }
        if (expanded)
        {
            foreach (OverlayRow r in model.Rows.Where(r => r.HasOptions)) r.Expanded = true;
            (model.AlarmRow.AlarmHour, model.AlarmRow.AlarmMinute) = ("20", "45");
            model.Rows.First(r => r.IsTrack).PitFixed = true;
        }
        var window = new ConfigWindow(model);
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.DataContext = model;
        SavePng(root, 1080, expanded ? 1400 : 800, 2, file);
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

    /// <summary>Kopien von "Input" zeigen (ändert sich in jedem Bild), messen, Ergebnis anhängen und beenden.</summary>
    public static void Measure(Application app, int count, int seconds, string file)
    {
        var source = new DemoSource();
        var panels = new List<InputPanel>();
        for (int i = 0; i < count; i++)
        {
            var panel = new InputPanel { Alpha = 0.5 };
            panels.Add(panel);
            var w = new OverlayWindow("Messung", panel);
            w.Show();
            w.MoveTo(20 + i % 4 * 400, 60 + i / 4 * 100);
        }

        var process = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        TimeSpan cpuStart = process.TotalProcessorTime;
        double last = 0, worst = 0;
        int frames = 0;
        FrameClock.Start(() =>
        {
            double now = clock.Elapsed.TotalSeconds;
            CarFrame frame = source.Read();
            foreach (InputPanel p in panels) p.Update(frame);
            frames++;
            if (now > 2) worst = Math.Max(worst, now - last);       // Startphase nicht werten
            last = now;
            if (now < seconds) return;

            FrameClock.Stop();
            process.Refresh();
            double cpu = (process.TotalProcessorTime - cpuStart).TotalSeconds / now / Environment.ProcessorCount * 100;
            bool sim = Process.GetProcessesByName("iRacingSim64DX11").Length > 0;
            File.AppendAllText(file, string.Format(CultureInfo.InvariantCulture,
                "takt={0} overlays={1} sekunden={2:F1} takte_pro_s={3:F1} gezeichnet_pro_s={4:F1} laengste_pause_ms={5:F0} cpu_prozent_gesamt={6:F2} ram_mb={7:F0} simulator_lief={8}{9}",
                FrameClock.UseThread ? "thread" : "wpf", count, now, frames / now, panels[0].DrawCount / now, worst * 1000, cpu,
                process.WorkingSet64 / 1048576.0, sim ? "ja" : "nein", Environment.NewLine));
            app.Shutdown();
        });
    }
}