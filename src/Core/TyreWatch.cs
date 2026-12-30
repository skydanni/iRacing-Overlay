namespace IRacingOverlay.Core;

/// <summary>Erkennt, wann ein Auto neue Reifen hat. Die Vorlage nahm das bei jeder Boxenausfahrt an.
/// Eigenes Auto: iRacing löscht während des Stopps die Haken im Boxenmenü Reifen für Reifen, sobald daran gearbeitet wird.
/// Gegner: iRacing meldet keinen Wechsel. Nach einem Halt am Boxenplatz gelten die Reifen als neu, nach einer Durchfahrt nicht.</summary>
public sealed class TyreWatch
{
    private const int All = 15;                     // LF 1, RF 2, LR 4, RR 8
    private bool _onPitRoad, _stopped, _fresh;
    private bool? _wet, _driving;
    private int _changed;
    private int? _flags;

    /// <summary>Runde, in der die jetzigen Reifen drauf kamen</summary>
    public int Since { get; private set; }

    public void Update(TyreSample s)
    {
        if (s.OnPitRoad && !_onPitRoad) (_stopped, _fresh, _changed) = (false, false, 0);
        if (s.InStall) _stopped = true;
        bool before = _fresh;
        if (s.Present)
        {
            if (_wet is { } wet && wet != s.Wet && (s.OnPitRoad || _onPitRoad)) _fresh = true;       // andere Mischung: sicher gewechselt
            _wet = s.Wet;
        }
        if (s.Service is { } own)
        {
            int flags = own.Flags & All, gone = (_flags ?? flags) & ~flags;
            // Alle vier oder eine ganze Achse im selben Moment: im Menü abgewählt, nicht gewechselt
            if (own.Active && gone is 1 or 2 or 4 or 8 or 5 or 10) _changed |= gone;
            if (_changed == All) _fresh = true;
            _flags = flags;
            // Außerhalb des Rennens gibt es nach der Garage immer frische Reifen
            if (!own.Race && _driving == false && own.Driving && s.OnPitRoad) _fresh = true;
            _driving = own.Driving;
        }
        else if (_stopped && _onPitRoad && !s.OnPitRoad) _fresh = true;

        // Schon am Boxenplatz auf 0, und noch einmal bei der Ausfahrt: Die Ziellinie in der Boxengasse zählt nicht als Runde
        if (_fresh && (!before || !s.OnPitRoad)) Since = s.Lap ?? Since;
        if (!s.OnPitRoad) (_fresh, _changed) = (false, 0);
        _onPitRoad = s.OnPitRoad;
    }
}

/// <param name="Present">Auto ist auf der Strecke oder in der Box, nicht verschwunden</param>
/// <param name="Service">Boxenservice, nur beim eigenen Auto bekannt</param>
public readonly record struct TyreSample(int? Lap, bool OnPitRoad, bool InStall, bool Present, bool Wet, TyreService? Service);

/// <param name="Active">Boxencrew arbeitet</param>
/// <param name="Flags">Haken im Boxenmenü</param>
/// <param name="Driving">Fahrer sitzt im Auto</param>
public readonly record struct TyreService(bool Active, int Flags, bool Driving, bool Race);
