using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace IRacingOverlay.App;

/// <summary>Startarten: Autostart-Eintrag, Wartedienst und "nur einmal starten".</summary>
internal static class Startup
{
    public const string Simulator = "iRacingSim64DX11";
    public const string Minimized = "--minimiert", WithSimulator = "--mit-iracing", Wait = "--warten";
    private const string EntryName = "iRacing Overlay", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ProgramName = @"Local\iRacingOverlay", WaiterName = ProgramName + ".Warten";
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    public static bool SimulatorRuns()
    {
        Process[] found = Process.GetProcessesByName(Simulator);
        foreach (Process p in found) p.Dispose();
        return found.Length > 0;
    }

    /// <summary>Autostart passend zur Auswahl setzen oder entfernen. Bei jedem Programmstart, falls die .exe verschoben wurde.</summary>
    /// <param name="mode">manual, windows oder iracing</param>
    /// <param name="key">nur für Tests: anderer Registrierungsschlüssel</param>
    public static bool Apply(string mode, string key = RunKey)
    {
        string? parameter = mode switch { "windows" => Minimized, "iracing" => Wait, _ => null };
        try
        {
            using RegistryKey run = Registry.CurrentUser.CreateSubKey(key);
            if (parameter is null) run.DeleteValue(EntryName, throwOnMissingValue: false);
            else run.SetValue(EntryName, $"\"{Environment.ProcessPath}\" {parameter}");
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Write("Autostart: " + e.Message);
            return false;
        }
    }

    /// <summary>Wartedienst gleich starten oder beenden, damit die Auswahl ohne neue Anmeldung gilt</summary>
    public static void ApplyWaiter(string mode)
    {
        if (mode == "iracing") Run(Wait);
        else if (EventWaitHandle.TryOpenExisting(WaiterName + ".Ende", out EventWaitHandle? end)) using (end) end.Set();
    }

    private static void Run(string parameter)
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, parameter) { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { Log.Write("Start: " + e.Message); }
    }

    /// <summary>Wartedienst: kein Fenster, kein Symbol. Startet das Programm mit dem Simulator, das Ende bemerkt das Programm selbst.</summary>
    public static void WaitForSimulator()
    {
        using var once = new Mutex(true, WaiterName, out bool first);
        if (!first) return;
        using var end = new EventWaitHandle(false, EventResetMode.AutoReset, WaiterName + ".Ende");
        bool before = false;
        do
        {
            bool now = SimulatorRuns();
            if (now && !before && !ProgramRuns()) Run(WithSimulator);
            before = now;
        }
        while (!end.WaitOne(Pause));
    }

    private static bool ProgramRuns()
    {
        if (!Mutex.TryOpenExisting(ProgramName, out Mutex? m)) return false;
        m.Dispose();
        return true;
    }

    /// <summary>Belegt den Platz der einen erlaubten Instanz. null = das Programm läuft schon.</summary>
    /// <param name="show">dann das vorhandene Fenster nach vorn holen</param>
    public static IDisposable? OnlyOnce(bool show, Action showWindow)
    {
        var once = new Mutex(true, ProgramName, out bool first);
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ProgramName + ".Zeigen");
        if (!first)
        {
            const int anyProcess = -1;
            if (show)
            {
                AllowSetForegroundWindow(anyProcess);
                signal.Set();
            }
            once.Dispose();
            signal.Dispose();
            return null;
        }
        RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => showWindow(), null, Timeout.Infinite, executeOnlyOnce: false);
        return new Lock(() => { wait.Unregister(null); signal.Dispose(); once.Dispose(); });
    }

    private sealed class Lock(Action release) : IDisposable
    {
        public void Dispose() => release();
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
}

/// <summary>Diagnose-Log: Verbindung, Keypad und Fehler. Fehler werden immer festgehalten, der Rest nur, wenn eingeschaltet.</summary>
internal static class Log
{
    private const long MaxSize = 1_000_000;

    public static string File { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iRacing Overlay", "diagnose.txt");
    public static bool Enabled { get; set; }
    private static string? _last;

    public static void Note(string text)
    {
        if (Enabled) Write(text);
    }

    public static void Write(string text)
    {
        if (text == _last) return;      // ein Fehler in jedem Bild soll die Datei nicht füllen
        _last = text;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
            if (System.IO.File.Exists(File) && new FileInfo(File).Length > MaxSize) System.IO.File.Move(File, File + ".alt", overwrite: true);
            System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
