using System.Runtime.InteropServices;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Die wenigen Windows-Funktionen, die WPF nicht selbst anbietet.</summary>
internal static class Native
{
    public const long ExTransparent = 0x20, ExToolWindow = 0x80, ExNoActivate = 0x08000000;
    private const int GwlExStyle = -20;
    private const uint SwpNoSize = 0x1, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;
    private const int DwmCornerPreference = 33, DwmRound = 2;

    public static void ChangeExStyle(nint hwnd, long add, long remove) =>
        SetWindowLongPtr(hwnd, GwlExStyle, (nint)((GetWindowLongPtr(hwnd, GwlExStyle) | add) & ~remove));

    public static void Move(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, 0, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

    public static PixelRect Bounds(nint hwnd)
    {
        GetWindowRect(hwnd, out Rect r);
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>Mausposition zum Zeitpunkt des gerade bearbeiteten Mausereignisses. Die aktuelle Position
    /// wäre bei schnellen Bewegungen schon weiter.</summary>
    public static (int X, int Y) MessageCursor()
    {
        uint p = GetMessagePos();
        return ((short)(p & 0xFFFF), (short)(p >> 16));
    }

    /// <summary>Ist iRacing gerade das aktive Fenster?</summary>
    public static bool SimulatorInFront()
    {
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        try { return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.StartsWith("iRacingSim", StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
    }

    public static void RoundCorners(nint hwnd)
    {
        int value = DwmRound;
        _ = DwmSetWindowAttribute(hwnd, DwmCornerPreference, ref value, sizeof(int));
    }

    /// <summary>Alle Monitore, der Hauptmonitor (Ursprung 0,0) zuerst.</summary>
    public static List<PixelRect> Monitors()
    {
        var list = new List<PixelRect>();
        EnumDisplayMonitors(0, 0, (nint _, nint _, ref Rect r, nint _) =>
        {
            list.Add(new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            return true;
        }, 0);
        return [.. list.OrderByDescending(m => m is { X: 0, Y: 0 })];
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool MonitorProc(nint monitor, nint dc, ref Rect rect, nint data);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetMessagePos();
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
