using System.Diagnostics;
using IRacingOverlay.Core;

namespace IRacingOverlay.Sdk;

/// <summary>Echte Werte aus iRacing. Liest in einem eigenen Thread, damit Runden und Verbrauch auch dann
/// lückenlos gemessen werden, wenn die Oberfläche beschäftigt ist oder nichts anzeigt.</summary>
public sealed class IRacingSource : ICarSource
{
    private const int PollMs = 5, SearchMs = 1000;
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(5);

    private readonly CarCalculator _calculator;
    private readonly Action<CarFrame>? _record;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private volatile CarFrame? _current;
    private volatile string _deltaRef = "own";

    /// <summary>Ordner der Bestrunden, gemeinsam mit dem Python-Overlay</summary>
    public static string ReferenceFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "iRacing Overlay", "bestrunden");

    /// <param name="referenceFolder">null = Bestrunden weder lesen noch schreiben</param>
    /// <param name="record">bekommt jeden Messpunkt, wird im Lese-Thread aufgerufen</param>
    public IRacingSource(string? referenceFolder, Action<CarFrame>? record = null)
    {
        _record = record;
        _calculator = new CarCalculator(referenceFolder);
        _thread = new Thread(Loop) { IsBackground = true, Name = "iRacing" };
        _thread.Start();
    }

    public string DeltaRef { set => _deltaRef = value; }

    public CarFrame? Read() => _current;

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join(1000);
    }

    private void Loop()
    {
        using var memory = new IRacingMemory();
        var clock = Stopwatch.StartNew();
        TimeSpan last = TimeSpan.Zero;
        while (!_stop.IsCancellationRequested)
        {
            int wait = PollMs;
            switch (memory.Refresh())
            {
                case IRacingMemory.State.NewData:
                    last = clock.Elapsed;
                    _calculator.DeltaRef = _deltaRef;
                    CarFrame frame = _calculator.Update(memory, last.TotalSeconds);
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
                    if (_current is not null) _calculator.Reset();
                    _current = null;
                    wait = SearchMs;
                    break;
            }
            _stop.Token.WaitHandle.WaitOne(wait);
        }
    }
}
