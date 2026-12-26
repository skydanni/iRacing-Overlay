using System.Diagnostics;
using System.Runtime.InteropServices;
using IRacingOverlay.Core;

namespace IRacingOverlay.Sdk;

/// <summary>Echte Werte aus iRacing. Liest in einem eigenen Thread, damit Runden und Verbrauch auch dann
/// lückenlos gemessen werden, wenn die Oberfläche beschäftigt ist oder nichts anzeigt.</summary>
public sealed class IRacingSource : ICarSource
{
    private const int PollMs = 5, SearchMs = 1000;
    private const double TableSeconds = 0.25;
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(5);

    private readonly CarCalculator _calculator;
    private readonly TableCalculator _tables = new();
    private readonly SurroundingsCalculator _around = new();
    private readonly Action<CarFrame>? _record;
    private readonly string _mapName;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private volatile CarFrame? _current;
    private volatile string _deltaRef = "own";
    private volatile int _pitLoss;
    private volatile bool _mapAgain;

    /// <summary>Ordner der Bestrunden, gemeinsam mit dem Python-Overlay</summary>
    public static string ReferenceFolder => Shared("bestrunden");
    /// <summary>Ordner der Streckenkarten, gemeinsam mit dem Python-Overlay</summary>
    public static string MapFolder => Shared("maps");

    private static string Shared(string name) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "iRacing Overlay", name);

    /// <param name="referenceFolder">null = Bestrunden weder lesen noch schreiben</param>
    /// <param name="mapName">nur für Tests: anderer Speicherbereich</param>
    /// <param name="mapFolder">null = Streckenkarten weder lesen noch schreiben</param>
    /// <param name="record">bekommt jeden Messpunkt, wird im Lese-Thread aufgerufen</param>
    public IRacingSource(string? referenceFolder, Action<CarFrame>? record = null, string mapName = IRacingMemory.MapName, string? mapFolder = null)
    {
        _mapName = mapName;
        _record = record;
        _calculator = new CarCalculator(referenceFolder, mapFolder);
        _thread = new Thread(Loop) { IsBackground = true, Name = "iRacing" };
        _thread.Start();
    }

    public string DeltaRef { set => _deltaRef = value; }
    public int PitLoss { set => _pitLoss = value; }
    public void RecordTrackAgain() => _mapAgain = true;

    public CarFrame? Read() => _current;

    private static readonly uint Broadcast = RegisterWindowMessageW("IRSDK_BROADCASTMSG");

    public void Send(IReadOnlyList<PitCommand> commands)
    {
        const int allWindows = 0xFFFF, pitCommand = 9;
        foreach (PitCommand c in commands) SendNotifyMessageW(allWindows, Broadcast, pitCommand | c.Mode << 16, c.Value & 0xFFFF);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern bool SendNotifyMessageW(nint window, uint message, nint wParam, nint lParam);

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join(1000);
    }

    private void Loop()
    {
        using var memory = new IRacingMemory(_mapName);
        var clock = Stopwatch.StartNew();
        TimeSpan last = TimeSpan.Zero;
        Tables? tables = null;
        double tablesAt = double.NegativeInfinity;
        while (!_stop.IsCancellationRequested)
        {
            int wait = PollMs;
            switch (memory.Refresh())
            {
                case IRacingMemory.State.NewData:
                    last = clock.Elapsed;
                    _calculator.DeltaRef = _deltaRef;
                    _around.PitLoss = _pitLoss;
                    if (_mapAgain)
                    {
                        _mapAgain = false;
                        _calculator.Mapper.Again();
                    }
                    CarFrame frame = _calculator.Update(memory, last.TotalSeconds);
                    // Beim Mitschreiben alle 2 Sekunden einige Messpunkte in Folge, damit das Python-Original denselben trifft
                    if (last.TotalSeconds - tablesAt >= TableSeconds || (_record is not null && frame.SessionTime % 2 < 0.1))
                    {
                        tables = _tables.Update(memory, _calculator.OwnBest);
                        tablesAt = last.TotalSeconds;
                    }
                    frame = frame with { PitMenu = PitMenu.From(memory), Tables = tables, Around = _around.Update(memory, _calculator, tables, last.TotalSeconds) };
                    if (frame.Around is { Radar: { } radar } around)        // Zeitpunkt der Messung, damit das Radar bis zum Zeichnen weiterrechnen kann
                        frame = frame with { Around = around with { Radar = radar with { Stamp = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency } } };
                    _current = frame;
                    _record?.Invoke(frame);
                    break;
                case IRacingMemory.State.NoNewData when clock.Elapsed - last > Stale:
                    // Simulator lädt oder ist abgestürzt: nichts Veraltetes zeigen, Speicher freigeben
                    _current = null;
                    memory.Close();
                    wait = SearchMs;
                    break;
                case IRacingMemory.State.NotRunning:
                    if (_current is not null)
                    {
                        _calculator.Reset();
                        _tables.Reset();
                        _around.Reset();
                    }
                    tables = null;
                    tablesAt = double.NegativeInfinity;
                    _current = null;
                    wait = SearchMs;
                    break;
            }
            _stop.Token.WaitHandle.WaitOne(wait);
        }
    }
}
