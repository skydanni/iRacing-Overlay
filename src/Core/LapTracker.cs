using System.Text.Json;

namespace IRacingOverlay.Core;

/// <summary>Misst das Delta selbst, unabhängig von iRacings Delta-Werten (Vorlage: LapTracker).
/// Die Rundenzeit kommt aus der Session-Uhr, die Zieldurchfahrt wird zwischen zwei Messpunkten berechnet.
/// Für die schnellste vollständige Runde wird die Zeit an jeder Streckenposition gemerkt.</summary>
public sealed class LapTracker
{
    private List<double>? _refPos, _refTime;
    private (double Pos, double Time)? _prev;
    private readonly List<(double Pos, double Time)> _samples = [];
    private readonly List<(double Now, double Delta)> _history = [];
    private string? _file;

    /// <summary>Schnellste selbst gemessene Runde</summary>
    public double? Best { get; private set; }
    /// <summary>Session-Zeit bei der letzten Zieldurchfahrt</summary>
    public double? LapStart { get; private set; }
    /// <summary>Die laufende Runde ist nicht vollständig oder nicht gültig.</summary>
    public bool OutLap { get; private set; } = true;

    public void Reset()
    {
        (_refPos, _refTime, Best, _prev, LapStart, OutLap, _file) = (null, null, null, null, null, true, null);
        _samples.Clear();
        _history.Clear();
    }

    /// <returns>null, oder bei Zieldurchfahrt: War die beendete Runde vollständig und keine Out-/Inlap?</returns>
    public bool? Update(double? position, double? sessionTime, bool onPit)
    {
        if (position is not >= 0 || sessionTime is not { } st)
        {
            _prev = null;
            return null;
        }
        double pct = position.Value;
        bool? crossed = null;
        if (onPit) OutLap = true;
        if (_prev is var (p0, s0))
        {
            if (p0 > 0.8 && pct < 0.2)      // Ziellinie überquert
            {
                double way = 1 - p0 + pct;
                double cross = s0 + (way > 0 ? (1 - p0) / way : 0) * (st - s0);
                bool full = LapStart is not null && !OutLap && _samples.Count > 50
                    && _samples[0].Pos < 0.05 && _samples[^1].Pos > 0.95;
                crossed = full;
                if (full)
                {
                    double lap = cross - LapStart!.Value;
                    if (lap > 10 && (Best is null || lap < Best))
                    {
                        Best = lap;
                        _refPos = [0, .. _samples.Select(s => s.Pos), 1];
                        _refTime = [0, .. _samples.Select(s => s.Time), lap];
                        SaveReference();
                    }
                }
                LapStart = cross;
                _samples.Clear();
                _history.Clear();
                OutLap = onPit;
            }
            else if (pct < p0 - 0.02) OutLap = true;    // rückwärts, Reset, Abschleppen
        }
        _prev = (pct, st);
        if (LapStart is { } start && (_samples.Count == 0 || pct > _samples[^1].Pos)) _samples.Add((pct, st - start));
        return crossed;
    }

    /// <summary>Delta zur Bestrunde. Ist die offizielle Bestzeit schneller als die aufgezeichnete Runde
    /// (z. B. weil das Overlay da noch nicht lief), wird deren Verlauf auf die offizielle Zeit umgerechnet.</summary>
    /// <param name="now">fortlaufende Uhr in Sekunden, nur für den Trend</param>
    public (double? Delta, double Trend) Delta(double now, double? official = null)
    {
        if (OutLap || _refPos is null || _refTime is null || LapStart is null || _samples.Count == 0) return (null, 0);
        (double pct, double time) = _samples[^1];
        double reference = Between(_refPos, _refTime, pct);
        if (official > 0 && Best > 0 && official < Best - 0.005) reference *= official.Value / Best.Value;

        double delta = time - reference;
        _history.Add((now, delta));
        _history.RemoveAll(h => now - h.Now > 0.6);
        double trend = 0;
        if (_history.Count > 2 && _history[^1].Now - _history[0].Now is > 0.2 and var span)
            trend = (_history[^1].Delta - _history[0].Delta) / span;
        return (delta, trend);
    }

    /// <summary>Zeit in der Bestrunde bis zu einer Streckenposition, null = noch keine Bestrunde (Vorlage: ref_time)</summary>
    public double? TimeAt(double position) => _refPos is null || _refTime is null || Best is null ? null : Between(_refPos, _refTime, position);

    /// <summary>Streckenposition zu einer Zeit der Bestrunde, auch vor der Ziellinie (Vorlage: pct_at_time)</summary>
    public double? PositionAt(double time) => _refPos is null || _refTime is null || Best is not { } best ? null
        : Between(_refTime, _refPos, time - Math.Floor(time / best) * best);

    /// <summary>Wert zu x zwischen zwei Stützstellen</summary>
    private static double Between(List<double> xs, List<double> ys, double x)
    {
        int i = xs.BinarySearch(x);
        if (i < 0) i = ~i;
        else while (i > 0 && xs[i - 1] == x) i--;       // bei gleichen Werten der erste, wie bisect_left
        i = Math.Min(Math.Max(i, 1), xs.Count - 1);
        double x0 = xs[i - 1], x1 = xs[i];
        return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - x0) / (x1 - x0 is var d && d != 0 ? d : 1e-9);
    }

    private sealed record RefLap(List<double> p, List<double> t, double? best);     // Dateiformat der Vorlage

    /// <summary>Gespeicherte Bestrunde der Session laden und neue dort ablegen, damit ein Neustart sie nicht vergisst.</summary>
    /// <param name="since">ältere Dateien nicht laden (UTC)</param>
    public void UseReferenceFile(string path, DateTime? since = null)
    {
        _file = path;
        try
        {
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < since) return;
            if (JsonSerializer.Deserialize<RefLap>(File.ReadAllText(path)) is not { p.Count: > 1, t: not null, best: > 0 } r
                || r.p.Count != r.t.Count) return;
            (_refPos, _refTime, Best) = (r.p, r.t, r.best);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    private void SaveReference()
    {
        if (_file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".neu", JsonSerializer.Serialize(new RefLap(_refPos!, _refTime!, Best)));
            File.Move(_file + ".neu", _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
