namespace IRacingOverlay.Core;

/// <summary>Kompakte Form der Tabellen zum Vergleich mit dem Python-Original (Gegenstück: tests/tabellen.py)</summary>
public static class TableRecord
{
    /// <summary>Das Original schneidet nach 6 Zeichen ab.</summary>
    private static string Short(License l) => l.Text.Length > 6 ? l.Text[..6] : l.Text;

    public static object? Of(Surroundings? s) => s is null ? null : new
    {
        map = s.Track is { Shape: null } ? new { msg = s.Track.Message } : (object)new
        {
            cars = s.Track.Cars.OrderBy(c => c.At).Select(c => new object?[] { c.At, c.Place, c.Me, c.Color }), multi = s.Track.Multiclass,
            pit = s.Track.Box is { } b ? new[] { b.From, b.To } : null, loss = s.Track.Loss, split = s.Track.Split is { } p ? new[] { p.Lane, p.Service } : null,
        },
        // Nur welche Seite belegt ist: Die Abstände zeigt der Neubau bewusst anders als das Original.
        radar = s.Radar is not { } r || (r.Left ?? r.Right) is null ? null : new[] { r.Left is not null, r.Right is not null },
        flag = s.Flag is not { } f ? null : new object[] { f.Name, f.Waving },
        inc = s.Incident is not { } i ? null : new object?[]
        {
            i.Place, i.Number, i.Name, i.Class, i.Distance, i.Status, i.Material, i.Duration, i.Mine, i.His, i.TrackLength,
        },
    };

    public static object? Of(Tables? t) => t is null ? null : new
    {
        stand = t.Standings is not { } s ? null : new
        {
            session = s.Session, remain = s.Remain, race = s.IsRace, multi = s.Multiclass,
            classes = s.Classes.Select(c => new
            {
                name = c.Name, color = c.Color, sof = c.Sof, lap = c.Lap, laps = c.Laps, est = c.Estimated,
                rows = c.Rows.Select(r => new object?[]
                {
                    r.Index, r.Position, r.Gain, r.Car, r.Number, r.Name, Short(r.License), r.License.Color, r.License.Rating, r.RatingChange,
                    r.WetTyres ? "W" : "D", r.TyreLaps, r.GapText, r.Best, r.Last, r.Status, r.Stand, r.Me,
                }),
            }),
        },
        rel = t.Relative.Rows.Select(r => new object?[]
        {
            r.Position, r.Number, r.Name, r.Badge, r.Flag, Short(r.License), r.License.Color, r.License.Rating, r.WetTyres ? "W" : "D", r.Gap, r.Laps, r.Me, r.ClassColor,
        }),
        weather = new object?[] { t.Weather.Wetness, t.Weather.Rain, t.Weather.RainChance, t.Weather.Air, t.Weather.Track, t.Weather.Humidity },
        info = new object?[] { t.Info.Session, t.Info.Remain, t.Info.Sof, t.Info.Incidents, t.Info.IncidentLimit, t.Info.Setup, t.Info.SetupModified, t.Info.InBox },
    };
}