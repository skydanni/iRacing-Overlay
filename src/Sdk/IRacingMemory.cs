using System.IO.MemoryMappedFiles;
using System.Text;
using IRacingOverlay.Core;

namespace IRacingOverlay.Sdk;

/// <summary>Liest den gemeinsamen Speicher, in dem iRacing seine Telemetrie bereitstellt (nur lesend).
/// Aufbau nach dem öffentlichen iRacing-SDK (irsdk_defines.h). Eigener Leser statt der Bibliothek IRSDKSharper,
/// weil deren Lizenz (GPL 3) für das ganze weitergegebene Programm gelten würde.</summary>
public sealed class IRacingMemory(string mapName = IRacingMemory.MapName) : ITelemetry, IDisposable
{
    public const string MapName = @"Local\IRSDKMemMapFileName";
    private const int VarHeaderSize = 144, BufferEntrySize = 16, MaxBuffers = 4, ConnectedBit = 1;
    // Positionen im Kopf
    private const int Status = 4, InfoUpdate = 12, InfoLength = 16, InfoOffset = 20, VarCount = 24, VarOffset = 28,
        BufferCount = 32, BufferLength = 36, Buffers = 48;

    private enum VarType { Char, Bool, Int, BitField, Float, Double }

    private readonly Dictionary<string, (VarType Type, int Offset, int Count)> _vars = [];
    private MemoryMappedFile? _map;
    private MemoryMappedViewAccessor? _view;
    private byte[] _data = [];
    private (int Vars, int Length, int Info) _layout = (-1, -1, -1);
    private int _tick = -1;

    public SessionNode Session { get; private set; } = SessionNode.Empty;

    public enum State { NotRunning, NoNewData, NewData }

    /// <summary>Den neuesten vollständigen Messpunkt holen.</summary>
    public State Refresh()
    {
        if (_view is null && !Open()) return State.NotRunning;
        MemoryMappedViewAccessor v = _view!;
        if ((v.ReadInt32(Status) & ConnectedBit) == 0)
        {
            Close();        // offen gehalten bliebe der Speicher eines beendeten Simulators bestehen
            return State.NotRunning;
        }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            int count = Math.Clamp(v.ReadInt32(BufferCount), 0, MaxBuffers), newest = -1, tick = -1;
            for (int i = 0; i < count; i++)
                if (v.ReadInt32(Buffers + i * BufferEntrySize) is var t && t > tick) (newest, tick) = (i, t);
            if (newest < 0 || tick == _tick) return State.NoNewData;

            int entry = Buffers + newest * BufferEntrySize, length = v.ReadInt32(BufferLength), offset = v.ReadInt32(entry + 4);
            if (length <= 0 || offset <= 0 || (long)offset + length > v.Capacity) return State.NoNewData;
            if (_data.Length != length) _data = new byte[length];
            v.ReadArray(offset, _data, 0, length);
            Thread.MemoryBarrier();
            if (v.ReadInt32(entry) != tick) continue;       // währenddessen überschrieben: noch einmal
            _tick = tick;
            ReadLayout(v);
            return State.NewData;
        }
        return State.NoNewData;
    }

    public double? Get(string name) => Get(name, 0);

    public double? Get(string name, int index)
    {
        if (!_vars.TryGetValue(name, out var x) || index < 0 || index >= x.Count) return null;
        int size = x.Type switch { VarType.Char or VarType.Bool => 1, VarType.Double => 8, _ => 4 };
        x.Offset += index * size;
        if (x.Offset < 0 || x.Offset + size > _data.Length) return null;
        double v = x.Type switch
        {
            VarType.Char or VarType.Bool => _data[x.Offset],
            VarType.Int => BitConverter.ToInt32(_data, x.Offset),
            VarType.BitField => BitConverter.ToUInt32(_data, x.Offset),
            VarType.Float => BitConverter.ToSingle(_data, x.Offset),
            VarType.Double => BitConverter.ToDouble(_data, x.Offset),
            _ => double.NaN,
        };
        return double.IsFinite(v) ? v : null;
    }

    public void Close()
    {
        _view?.Dispose();
        _map?.Dispose();
        (_view, _map, _tick, _layout, Session) = (null, null, -1, (-1, -1, -1), SessionNode.Empty);
        _vars.Clear();
    }

    public void Dispose() => Close();

    private bool Open()
    {
        try
        {
            _map = MemoryMappedFile.OpenExisting(mapName, MemoryMappedFileRights.Read);
            _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Close();
            return false;
        }
    }

    /// <summary>Variablenliste und Session-Daten nur bei Änderungen neu lesen.</summary>
    private void ReadLayout(MemoryMappedViewAccessor v)
    {
        var layout = (v.ReadInt32(VarCount), v.ReadInt32(BufferLength), v.ReadInt32(InfoUpdate));
        if (layout == _layout) return;

        int length = v.ReadInt32(InfoLength), offset = v.ReadInt32(InfoOffset);
        if (length > 0 && offset > 0 && (long)offset + length <= v.Capacity)
        {
            var text = new byte[length];
            v.ReadArray(offset, text, 0, length);
            if (v.ReadInt32(InfoUpdate) != layout.Item3) return;    // gerade in Änderung, nächstes Mal
            int end = Array.IndexOf(text, (byte)0);
            // Neuere iRacing-Versionen melden UTF-8 gleich am Anfang
            bool utf8 = text.AsSpan(0, Math.Min(length, 64)).IndexOf("Encoding: UTF8"u8) >= 0;
            Session = SessionNode.Parse((utf8 ? Encoding.UTF8 : Encoding.Latin1).GetString(text, 0, end < 0 ? length : end));
        }

        _vars.Clear();
        int start = v.ReadInt32(VarOffset);
        var header = new byte[VarHeaderSize];
        for (int i = 0; i < layout.Item1 && (long)start + (i + 1) * VarHeaderSize <= v.Capacity; i++)
        {
            v.ReadArray(start + i * VarHeaderSize, header, 0, VarHeaderSize);
            string name = Encoding.ASCII.GetString(header, 16, 32).TrimEnd('\0');
            _vars[name] = ((VarType)BitConverter.ToInt32(header, 0), BitConverter.ToInt32(header, 4), BitConverter.ToInt32(header, 8));
        }
        _layout = layout;
    }
}
