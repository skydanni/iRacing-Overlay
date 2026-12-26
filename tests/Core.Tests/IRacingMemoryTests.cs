using System.IO.MemoryMappedFiles;
using System.Text;
using IRacingOverlay.Sdk;
using Xunit;

namespace IRacingOverlay.Tests;

/// <summary>Nachgebauter Speicherbereich im Format des iRacing-SDK, unter eigenem Namen.</summary>
public sealed class IRacingMemoryTests : IDisposable
{
    private const int Vars = 4000, Info = 1000, Data = 8000, Length = 64;
    private readonly string _name = @"Local\overlay-test-" + Guid.NewGuid();
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _v;

    public IRacingMemoryTests()
    {
        _map = MemoryMappedFile.CreateNew(_name, 16384);
        _v = _map.CreateViewAccessor();
        int[] head = [2, 1, 60, 1, 500, Info, 6, Vars, 3, Length];
        for (int i = 0; i < head.Length; i++) _v.Write(i * 4, head[i]);
        for (int i = 0; i < 3; i++) _v.Write(48 + i * 16 + 4, Data + i * Length);
        Var(0, 1, 0, "IsOnTrack");
        Var(1, 2, 4, "Gear");
        Var(2, 4, 8, "Speed");
        Var(3, 5, 16, "SessionTime");
        Var(4, 3, 24, "EngineWarnings");
        Var(5, 2, 28, "CarIdxPosition", 3);
        Session("WeekendInfo:\n TrackName: Nürburg\n");
    }

    public void Dispose()
    {
        _v.Dispose();
        _map.Dispose();
    }

    private void Var(int index, int type, int offset, string name, int count = 1)
    {
        int at = Vars + index * 144;
        _v.Write(at, type);
        _v.Write(at + 4, offset);
        _v.Write(at + 8, count);
        byte[] text = Encoding.ASCII.GetBytes(name);
        _v.WriteArray(at + 16, text, 0, text.Length);
    }

    private void Session(string yaml)
    {
        byte[] text = Encoding.Latin1.GetBytes(yaml + "\0");
        _v.WriteArray(Info, text, 0, text.Length);
    }

    private void Tick(int buffer, int tick, int gear, float speed)
    {
        int at = Data + buffer * Length;
        _v.Write(at, (byte)1);
        _v.Write(at + 4, gear);
        _v.Write(at + 8, speed);
        _v.Write(at + 16, 123.456);
        _v.Write(at + 24, 0x80000010u);
        for (int i = 0; i < 3; i++) _v.Write(at + 28 + i * 4, 7 + i);
        _v.Write(48 + buffer * 16, tick);
    }

    [Fact]
    public void LiestDenNeuestenMesspunkt()
    {
        using var m = new IRacingMemory(_name);
        Tick(0, 10, 3, 50);
        Tick(1, 11, -1, 51.5f);
        Assert.Equal(IRacingMemory.State.NewData, m.Refresh());
        Assert.Equal((1, -1, 51.5, 123.456, 0x80000010),
            (m.Get("IsOnTrack"), m.Get("Gear"), m.Get("Speed"), m.Get("SessionTime"), m.Get("EngineWarnings")));
        Assert.Null(m.Get("dcABS"));
        Assert.Equal((7, 9, null, null), (m.Get("CarIdxPosition", 0), m.Get("CarIdxPosition", 2), m.Get("CarIdxPosition", 3), m.Get("CarIdxPosition", -1)));
        Assert.Equal("Nürburg", m.Session["WeekendInfo"]["TrackName"].Text);
        Assert.Equal(IRacingMemory.State.NoNewData, m.Refresh());

        Session("WeekendInfo:\n TrackName: Spa\n");
        _v.Write(12, 2);
        Tick(2, 12, 4, 60);
        Assert.Equal(IRacingMemory.State.NewData, m.Refresh());
        Assert.Equal((4.0, "Spa"), (m.Get("Gear"), m.Session["WeekendInfo"]["TrackName"].Text));

        _v.Write(4, 0);     // Simulator meldet sich ab
        Assert.Equal(IRacingMemory.State.NotRunning, m.Refresh());
        Assert.Null(m.Get("Gear"));
        _v.Write(4, 1);     // und kommt wieder
        Assert.Equal(IRacingMemory.State.NewData, m.Refresh());
    }

    [Fact]
    public void OhneSimulator()
    {
        using var m = new IRacingMemory(_name + "-fehlt");
        Assert.Equal(IRacingMemory.State.NotRunning, m.Refresh());
        Assert.Null(m.Get("Gear"));
    }
}
