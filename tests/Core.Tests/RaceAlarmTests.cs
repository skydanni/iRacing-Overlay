using IRacingOverlay.Core;
using Xunit;

namespace IRacingOverlay.Tests;

public class RaceAlarmTests
{
    private static DateTime At(int day, int hour, int minute, int second = 0) => new(2026, 12, day, hour, minute, second);
    private static readonly AlarmTime[] Evening = [new(20, 45, At(27, 19, 0))];

    [Fact]
    public void EinmalGiltNurFuerDasNaechsteMal()
    {
        Assert.Equal(At(27, 20, 45), RaceAlarm.Next(Evening, RaceAlarm.Once, At(27, 19, 0)));
        Assert.Null(RaceAlarm.Current(Evening, RaceAlarm.Once, At(27, 20, 44, 59)));
        Assert.Equal(At(27, 20, 45), RaceAlarm.Current(Evening, RaceAlarm.Once, At(27, 20, 45)));
        Assert.NotNull(RaceAlarm.Current(Evening, RaceAlarm.Once, At(27, 20, 45, 59)));
        Assert.Null(RaceAlarm.Current(Evening, RaceAlarm.Once, At(27, 20, 46)));
        Assert.False(RaceAlarm.IsSpent(Evening[0], RaceAlarm.Once, At(27, 20, 45, 59)));
        Assert.True(RaceAlarm.IsSpent(Evening[0], RaceAlarm.Once, At(27, 20, 46)));
        Assert.Null(RaceAlarm.Next(Evening, RaceAlarm.Once, At(28, 9, 0)));            // Programm lief nicht: am nächsten Tag nicht nachholen
        Assert.Null(RaceAlarm.Current(Evening, RaceAlarm.Once, At(28, 20, 45, 5)));
    }

    [Fact]
    public void NachMitternacht()
    {
        AlarmTime[] late = [new(0, 15, At(31, 23, 50))];
        Assert.Equal(new DateTime(2027, 1, 1, 0, 15, 0), RaceAlarm.Next(late, RaceAlarm.Once, At(31, 23, 50)));
        Assert.NotNull(RaceAlarm.Current([new(23, 59, At(31, 20, 0))], RaceAlarm.Daily, new DateTime(2026, 12, 31, 23, 59, 30)));
    }

    [Fact]
    public void JedeStundeUndJedenTag()
    {
        Assert.Equal(At(27, 21, 45), RaceAlarm.Next(Evening, RaceAlarm.Hourly, At(27, 20, 45)));
        Assert.Equal(At(27, 21, 45), RaceAlarm.Current(Evening, RaceAlarm.Hourly, At(27, 21, 45, 30)));
        Assert.Equal(At(28, 0, 45), RaceAlarm.Next(Evening, RaceAlarm.Hourly, At(27, 23, 50)));
        Assert.Equal(At(28, 20, 45), RaceAlarm.Next(Evening, RaceAlarm.Daily, At(27, 20, 45)));
        Assert.False(RaceAlarm.IsSpent(Evening[0], RaceAlarm.Daily, At(29, 0, 0)));
    }

    [Fact]
    public void MehrereZeitenUndKeine()
    {
        AlarmTime[] two = [new(22, 0, At(27, 19, 0)), .. Evening];
        Assert.Equal(At(27, 20, 45), RaceAlarm.Next(two, RaceAlarm.Once, At(27, 19, 0)));
        Assert.Equal(At(27, 22, 0), RaceAlarm.Next(two, RaceAlarm.Once, At(27, 20, 45)));
        Assert.Null(RaceAlarm.Next([], RaceAlarm.Daily, At(27, 19, 0)));
    }
}
