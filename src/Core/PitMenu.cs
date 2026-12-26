using System.Numerics;

namespace IRacingOverlay.Core;

/// <summary>Boxenbefehl des iRacing-SDK (irsdk_PitCommandMode mit Wert)</summary>
public readonly record struct PitCommand(int Mode, int Value = 0)
{
    public const int WindShield = 1, Fuel = 2, FrontLeft = 3, FrontRight = 4, RearLeft = 5, RearRight = 6, ClearTires = 7,
        FastRepair = 8, ClearWindShield = 9, ClearFastRepair = 10, ClearFuel = 11, Compound = 12;
}

/// <summary>Funktionen des Keypads. Kennungen wie in der Vorlage.</summary>
public sealed record KeypadAction(string Id, string Name, int DefaultKey)
{
    public static readonly IReadOnlyList<KeypadAction> All =
    [
        new("fuel", "Tanken ja/nein", KeyCode.NumEnter),
        new("fuel_up", "Mehr Sprit", KeyCode.NumPlus),
        new("fuel_down", "Weniger Sprit", KeyCode.NumMinus),
        new("tires", "Alle 4 Reifen an/aus", KeyCode.Num0),
        new("front", "Vorderreifen an/aus", KeyCode.Num0 + 4),
        new("rear", "Hinterreifen an/aus", KeyCode.Num0 + 1),
        new("tc", "Trocken / Regen", KeyCode.NumComma),
        new("fr", "Fast Repair an/aus", KeyCode.Num0 + 6),
        new("ws", "Scheibe reinigen an/aus", KeyCode.Num0 + 3),
    ];
}

/// <summary>Eine Taste als Zahl: Windows-Tastencode, bei "erweiterten" Tasten plus 0x100. So bleibt die große Enter-Taste
/// von der des Ziffernblocks unterscheidbar.</summary>
public static class KeyCode
{
    public const int Extended = 0x100, NumEnter = Extended | 0x0D, NumPlus = 0x6B, NumMinus = 0x6D, NumComma = 0x6E, Num0 = 0x60,
        NumTimes = 0x6A, NumDivide = 0x6F, Escape = 0x1B;

    /// <summary>Ziffernblock ohne Num Lock: Einfg, Ende, Pfeil runter ... sind dieselben Tasten wie 0, 1, 2 ...</summary>
    private static readonly Dictionary<int, int> WithoutNumLock = new()
    {
        [0x2D] = Num0, [0x23] = Num0 + 1, [0x28] = Num0 + 2, [0x22] = Num0 + 3, [0x25] = Num0 + 4, [0x0C] = Num0 + 5, [0x27] = Num0 + 6,
        [0x24] = Num0 + 7, [0x26] = Num0 + 8, [0x21] = Num0 + 9, [0x2E] = NumComma,
    };

    public static int From(int virtualKey, bool extended)
    {
        if (virtualKey is >= Num0 and <= NumDivide) return virtualKey;
        if (extended) return virtualKey | Extended;
        return WithoutNumLock.GetValueOrDefault(virtualKey, virtualKey);
    }

    /// <summary>In iRacing schon vergeben (Active Reset und Chat), darf nicht abgefangen werden</summary>
    public static bool UsedByIRacing(int code) => code is NumDivide or NumTimes or Num0 + 7 or Num0 + 8;

    /// <summary>Umschalt, Strg, Alt und Windows-Tasten</summary>
    public static bool IsModifier(int code) => (code & 0xFF) is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);
}

/// <summary>Was gerade in iRacings Boxenmenü eingestellt ist (Vorlage: pit_action, fuel_room, pit_status)</summary>
/// <param name="Room">so viele Liter passen noch in den Tank, null = unbekannt</param>
/// <param name="AutoFuel">iRacing bestimmt die Menge selbst</param>
public sealed record PitMenu(int Flags, double Fuel, int Compound, double? Room, bool AutoFuel)
{
    private const int Front = 0x03, Rear = 0x0C, Tires = 0x0F, FuelOn = 0x10, WindShield = 0x20, FastRepair = 0x40;
    private const double Rest = 0.05;

    public static PitMenu From(ITelemetry t)
    {
        SessionNode driver = t.Session["DriverInfo"];
        double tank = (driver["DriverCarFuelMaxLtr"].Number ?? 0) * (driver["DriverCarMaxFuelPct"].Number is { } share and not 0 ? share : 1);
        return new((int)(t.Get("PitSvFlags") ?? 0), t.Get("PitSvFuel") ?? 0, (int)(t.Get("PitSvTireCompound") ?? 0),
            tank > 0 ? Math.Max(0, tank - (t.Get("FuelLevel") ?? 0)) : null, t.Get("dpFuelAutoFillActive") is > 0 || t.Get("dpFuelAutoFillEnabled") is > 0);
    }

    /// <summary>Befehle für eine Taste</summary>
    /// <param name="step">Liter je Tastendruck</param>
    public IReadOnlyList<PitCommand> Commands(string action, double step) => action switch
    {
        "tc" => [new(PitCommand.Compound, Compound >= 1 ? 0 : 1)],
        "tires" => (Flags & Tires) != 0 ? [new(PitCommand.ClearTires)] : [.. Wheels(Tires)],
        "front" => Axle(Front, Rear),
        "rear" => Axle(Rear, Front),
        "fr" => [new((Flags & FastRepair) != 0 ? PitCommand.ClearFastRepair : PitCommand.FastRepair)],
        "ws" => [new((Flags & WindShield) != 0 ? PitCommand.ClearWindShield : PitCommand.WindShield)],
        "fuel" => [new((Flags & FuelOn) != 0 ? PitCommand.ClearFuel : PitCommand.Fuel)],
        "fuel_up" => [Amount(step)],
        "fuel_down" => [Amount(-step)],
        _ => [],
    };

    private static IEnumerable<PitCommand> Wheels(int which) =>
        Enumerable.Range(0, 4).Where(i => (which & (1 << i)) != 0).Select(i => new PitCommand(PitCommand.FrontLeft + i));

    /// <summary>iRacing kann nur alle Reifen auf einmal abwählen. Die andere Achse deshalb danach wieder setzen.</summary>
    private IReadOnlyList<PitCommand> Axle(int mine, int other)
    {
        if ((Flags & mine) == 0) return [.. Wheels(mine)];
        return [new(PitCommand.ClearTires), .. (Flags & other) != 0 ? Wheels(other) : []];
    }

    private PitCommand Amount(double change)
    {
        double full = Room ?? double.PositiveInfinity;      // was über den vollen Tank geht, zählt nicht, sonst reagiert Minus scheinbar nicht
        double amount = Math.Min(Math.Max(0, Math.Min(Fuel, full) + change), full);
        if (amount <= 0) return new(PitCommand.ClearFuel);
        return new(PitCommand.Fuel, (int)(amount >= full - Rest ? Math.Ceiling(full) : Math.Round(amount)));     // voll: aufrunden, sonst fehlt ein Rest
    }

    /// <summary>Klartext für die Keypad-Leiste: was jetzt wirklich eingestellt ist</summary>
    public string Text(string action)
    {
        string OnOff(int bit) => (Flags & bit) != 0 ? "AN" : "AUS";
        switch (action)
        {
            case "tc": return "Reifen beim Stopp: " + (Compound >= 1 ? "REGEN" : "TROCKEN");
            case "tires" or "front" or "rear":
                string[] names = [.. new[] { "VL", "VR", "HL", "HR" }.Where((_, i) => (Flags & (1 << i)) != 0)];
                return "Reifenwechsel: " + (names.Length > 0 ? string.Join(' ', names) : "keiner");
            case "fr": return "Fast Repair: " + OnOff(FastRepair);
            case "ws": return "Scheibe reinigen: " + OnOff(WindShield);
            case "fuel" or "fuel_up" or "fuel_down":
                string text = (Flags & FuelOn) == 0 ? "Tanken: AUS"
                    : $"Tanken: AN, +{Formats.Fixed(Math.Min(Fuel, Room ?? Fuel), 1)} L" + (Fuel >= Room - Rest ? " (Tank voll)" : "");
                return text + (AutoFuel && action != "fuel" ? "  (Autofuel an!)" : "");
            default: return "";
        }
    }
}
