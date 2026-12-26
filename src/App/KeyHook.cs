using System.Runtime.InteropServices;
using System.Windows.Threading;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Fängt die belegten Keypad-Tasten ab (Vorlage: PitKeys). Läuft in einem eigenen Thread, weil Windows jede Taste
/// erst weitergibt, wenn er geantwortet hat. Ist nur eingehängt, solange er gebraucht wird. Tasten werden nie gespeichert.</summary>
public sealed class KeyHook : IDisposable
{
    private const int LowLevelKeyboard = 13, KeyDown = 0x100, SysKeyDown = 0x104, Quit = 0x12, Extended = 0x01, Injected = 0x10;

    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly HashSet<int> _swallowed = [];      // nur im Hook-Thread
    private Thread? _thread;
    private uint _threadId;
    private volatile IReadOnlyDictionary<int, string> _keys = new Dictionary<int, string>();
    private volatile bool _active, _capture;

    /// <summary>Kennung der Funktion, deren Taste gedrückt wurde. Halten löst nur einmal aus.</summary>
    public event Action<string>? Pressed;
    /// <summary>Taste, auf die <see cref="Capture"/> gewartet hat</summary>
    public event Action<int>? Captured;
    /// <summary>Jede gedrückte Taste, für die Tasten-Diagnose</summary>
    public event Action<int>? Seen;

    /// <summary>Taste zu Funktion</summary>
    public IReadOnlyDictionary<int, string> Keys { set => _keys = value; }
    /// <summary>Belegte Tasten abfangen</summary>
    public bool Active { set => _active = value; }
    /// <summary>Die nächste Taste melden statt weitergeben</summary>
    public bool Capture { set => _capture = value; }

    public bool Running
    {
        get => _thread is not null;
        set
        {
            if (value == Running) return;
            if (value)
            {
                using var ready = new ManualResetEventSlim();
                _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Keypad", Priority = ThreadPriority.AboveNormal };
                _thread.Start();
                ready.Wait();
            }
            else
            {
                PostThreadMessageW(_threadId, Quit, 0, 0);
                _thread!.Join(1000);
                _thread = null;
            }
        }
    }

    public void Dispose() => Running = false;

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        _swallowed.Clear();
        PeekMessageW(out _, 0, 0, 0, 0);        // legt die Nachrichtenschlange an, damit Quit immer ankommt
        HookProc proc = Handle;
        nint hook = SetWindowsHookExW(LowLevelKeyboard, proc, GetModuleHandleW(null), 0);
        if (hook == 0) Log.Write("Keypad: Tasten lassen sich nicht abfangen, Fehler " + Marshal.GetLastWin32Error());
        ready.Set();
        while (GetMessageW(out _, 0, 0, 0) > 0) { }
        if (hook != 0) UnhookWindowsHookEx(hook);
        GC.KeepAlive(proc);
    }

    private nint Handle(int code, nint message, ref KeyInfo key)
    {
        if (code == 0 && (key.Flags & Injected) == 0 && Swallow(message is KeyDown or SysKeyDown, KeyCode.From(key.VirtualKey, (key.Flags & Extended) != 0))) return 1;
        return CallNextHookEx(0, code, message, ref key);
    }

    private bool Swallow(bool down, int key)
    {
        if (!down) return _swallowed.Remove(key);
        if (_capture && !KeyCode.IsModifier(key))
        {
            _capture = false;
            _swallowed.Add(key);
            _ui.BeginInvoke(() => Captured?.Invoke(key));
            return true;
        }
        if (_swallowed.Contains(key)) return true;      // wird gehalten
        if (Seen is not null) _ui.BeginInvoke(() => Seen?.Invoke(key));
        if (!_active || !_keys.TryGetValue(key, out string? action)) return false;
        _swallowed.Add(key);
        _ui.BeginInvoke(DispatcherPriority.Send, () => Pressed?.Invoke(action));
        return true;
    }

    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public int VirtualKey, ScanCode, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; }
    private delegate nint HookProc(int code, nint message, ref KeyInfo key);

    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int type, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, ref KeyInfo key);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Message m, nint window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message m, nint window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}

/// <summary>Lesbare Namen der Tasten</summary>
public static class KeyNames
{
    public static string Of(int code)
    {
        switch (code)
        {
            case 0: return "keine";
            case KeyCode.NumEnter: return "Num Enter";
            case KeyCode.NumPlus: return "Num +";
            case KeyCode.NumMinus: return "Num −";
            case KeyCode.NumComma: return "Num ,";
            case KeyCode.NumTimes: return "Num *";
            case KeyCode.NumDivide: return "Num /";
            case >= KeyCode.Num0 and <= KeyCode.Num0 + 9: return "Num " + (code - KeyCode.Num0);
        }
        int key = code & 0xFF;
        if (key is >= 0x70 and <= 0x87) return "F" + (key - 0x6F);
        // Windows kennt den Namen in der Sprache der Tastatur
        var name = new char[64];
        int scan = MapVirtualKeyW((uint)key, 0) << 16 | ((code & KeyCode.Extended) != 0 ? 1 << 24 : 0);
        int length = GetKeyNameTextW(scan, name, name.Length);
        return length > 0 ? new string(name, 0, length) : $"Taste {key:X2}";
    }

    [DllImport("user32.dll")] private static extern int MapVirtualKeyW(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetKeyNameTextW(int scan, [Out] char[] name, int size);
}
