namespace IRacingOverlay.Core;

/// <summary>Eine Uhrzeit des Renn-Weckers (Ortszeit des PCs)</summary>
/// <param name="Set">Wann sie eingestellt wurde. Eine einmalige Erinnerung gilt für das nächste Mal danach und ist dann verbraucht.</param>
public sealed record AlarmTime(int Hour, int Minute, DateTime Set);

/// <summary>Renn-Wecker: erinnert zu eingestellten Uhrzeiten an die Registrierung für das nächste Rennen.</summary>
public static class RaceAlarm
{
    public const string Once = "once", Hourly = "hour", Daily = "day";
    /// <summary>So lange bleibt die Einblendung stehen</summary>
    public static readonly TimeSpan Shown = TimeSpan.FromMinutes(1);

    /// <summary>Erinnerung, die jetzt gerade zu sehen sein soll, null = keine. Verpasste Erinnerungen werden nicht nachgeholt.</summary>
    public static DateTime? Current(IEnumerable<AlarmTime> times, string repeat, DateTime now) =>
        Due(times, repeat, now - Shown) is { } due && due <= now ? due : null;

    /// <summary>Nächste Erinnerung nach diesem Zeitpunkt, null = keine gestellt</summary>
    public static DateTime? Next(IEnumerable<AlarmTime> times, string repeat, DateTime now) => Due(times, repeat, now);

    /// <summary>Einmalige Erinnerung, die schon zu sehen war oder verpasst wurde</summary>
    public static bool IsSpent(AlarmTime time, string repeat, DateTime now) => repeat is not (Hourly or Daily) && After(time, repeat, time.Set) + Shown <= now;

    private static DateTime? Due(IEnumerable<AlarmTime> times, string repeat, DateTime after) =>
        times.Select(t => (DateTime?)After(t, repeat, repeat is Hourly or Daily && after > t.Set ? after : t.Set)).Where(d => d > after).Min();

    /// <summary>Erstes Mal nach diesem Zeitpunkt</summary>
    private static DateTime After(AlarmTime t, string repeat, DateTime from)
    {
        DateTime due = from.Date.AddHours(repeat == Hourly ? from.Hour : t.Hour).AddMinutes(t.Minute);
        return due > from ? due : repeat == Hourly ? due.AddHours(1) : due.AddDays(1);
    }
}
