using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

/// <summary>Reifen-Rundenzähler. Die Hakenfolgen entsprechen echten Stopps.</summary>
public class TyreWatchTests
{
    private static int Stop(int[] flags, bool race = true, bool leaveCar = false)
    {
        var w = new TyreWatch();
        w.Update(new(9, false, false, true, false, new(false, flags[0], true, race)));
        w.Update(new(9, true, false, true, false, new(false, flags[0], true, race)));
        foreach (int f in flags) w.Update(new(9, true, true, true, false, new(true, f, true, race)));
        if (leaveCar) w.Update(new(9, true, true, true, false, new(false, flags[^1], false, race)));
        w.Update(new(10, true, true, true, false, new(false, flags[^1], true, race)));     // Ziellinie in der Boxengasse
        w.Update(new(10, false, false, true, false, new(false, flags[^1], true, race)));
        for (int lap = 10; lap < 14; lap++) w.Update(new(lap, false, false, true, false, new(false, 0x3F, true, race)));    // zählt danach weiter
        return w.Since;
    }

    [Fact] public void AlleVierNacheinanderGewechselt() => Assert.Equal(10, Stop([0x3F, 0x0F, 0x0D, 0x0C, 0x04, 0]));
    [Fact] public void ErstAmBoxenplatzAngewaehlt() => Assert.Equal(10, Stop([0x30, 0x37, 0x3F, 0x0F, 0x0D, 0x0C, 0x04, 0]));
    [Fact] public void NurGetankt() => Assert.Equal(0, Stop([0x30, 0x10, 0]));
    [Fact] public void WaehrendDesStoppsAbgewaehlt() => Assert.Equal(0, Stop([0x3F, 0x1F, 0x10, 0]));
    [Fact] public void NurHintenGewechselt() => Assert.Equal(0, Stop([0x0C, 0x04, 0]));
    [Fact] public void VornAbgewaehltHintenGewechselt() => Assert.Equal(0, Stop([0x0F, 0x0C, 0x04, 0]));
    [Fact] public void GarageImTraining() => Assert.Equal(10, Stop([0], race: false, leaveCar: true));
    [Fact] public void AussteigenImRennen() => Assert.Equal(0, Stop([0], leaveCar: true));

    [Fact]
    public void HakenAusserhalbDesStoppsZaehlenNicht()
    {
        var w = new TyreWatch();
        foreach (int f in new[] { 15, 13, 12, 4, 0 }) w.Update(new(9, true, false, true, false, new(false, f, true, true)));
        w.Update(new(9, false, false, true, false, new(false, 0, true, true)));
        Assert.Equal(0, w.Since);
    }

    [Theory]
    [InlineData(true, false, 5), InlineData(false, false, 0), InlineData(false, true, 5)]
    public void Gegner(bool stops, bool otherCompound, int since)
    {
        var w = new TyreWatch();
        w.Update(new(4, false, false, true, false, null));
        w.Update(new(4, true, false, true, false, null));
        w.Update(new(5, true, stops, true, otherCompound, null));
        w.Update(new(5, true, false, true, otherCompound, null));
        w.Update(new(5, false, false, true, otherCompound, null));
        w.Update(new(6, false, false, true, otherCompound, null));
        Assert.Equal(since, w.Since);
        w.Update(new(8, true, false, true, otherCompound, null));       // danach nur durchgefahren
        w.Update(new(8, false, false, true, otherCompound, null));
        Assert.Equal(since, w.Since);
    }
}
