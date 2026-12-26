using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace IRacingOverlay.App;

/// <summary>Zeichentakt mit 60 Bildern pro Sekunde.</summary>
public static class FrameClock
{
    private const int Fps = 60;
    private const uint HighResolution = 0x2, AllAccess = 0x1F0003;

    /// <summary>true = eigener genauer Zeitgeber, false = Takt von WPF</summary>
    public static bool UseThread { get; set; } = true;

    private static Action? _draw;
    private static CancellationTokenSource? _stop;

    public static void Start(Action draw)
    {
        Stop();
        _draw = draw;
        if (!UseThread)
        {
            CompositionTarget.Rendering += OnRendering;
            return;
        }
        _stop = new CancellationTokenSource();
        CancellationToken token = _stop.Token;
        Dispatcher ui = Application.Current.Dispatcher;
        new Thread(() => Loop(ui, draw, token)) { IsBackground = true, Name = "Zeichentakt", Priority = ThreadPriority.AboveNormal }.Start();
    }

    public static void Stop()
    {
        CompositionTarget.Rendering -= OnRendering;
        _stop?.Cancel();
        (_stop, _draw) = (null, null);
    }

    private static void OnRendering(object? sender, EventArgs e) => _draw?.Invoke();

    private static void Loop(Dispatcher ui, Action draw, CancellationToken token)
    {
        // Der hochauflösende Zeitgeber von Windows; das normale Warten ist nur auf 15,6 ms genau.
        using var timer = new WaitableTimer();
        long period = Stopwatch.Frequency / Fps, next = Stopwatch.GetTimestamp();
        int pending = 0;
        while (!token.IsCancellationRequested && !ui.HasShutdownStarted)
        {
            next = Math.Max(next + period, Stopwatch.GetTimestamp() - period);      // Versäumtes nicht nachholen
            timer.Sleep(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), next));
            if (Interlocked.Exchange(ref pending, 1) == 1) continue;                // Oberfläche noch beschäftigt
            ui.BeginInvoke(DispatcherPriority.Render, () =>
            {
                Volatile.Write(ref pending, 0);
                if (!token.IsCancellationRequested) draw();
            });
        }
    }

    private sealed class WaitableTimer : IDisposable
    {
        private readonly SafeWaitHandle _handle = CreateWaitableTimerExW(0, null, HighResolution, AllAccess);

        public void Sleep(TimeSpan time)
        {
            if (time <= TimeSpan.Zero) return;
            long due = -time.Ticks;     // negativ = relativ, in 100 ns
            if (_handle.IsInvalid || !SetWaitableTimer(_handle, ref due, 0, 0, 0, false) || WaitForSingleObject(_handle, 1000) != 0)
                Thread.Sleep(time);
        }

        public void Dispose() => _handle.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint security, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, nint callback, nint state, bool resume);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
}
