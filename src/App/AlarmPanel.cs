using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRacingOverlay.App;

/// <summary>Einblendung des Renn-Weckers, aufgebaut wie die Tabellen. Pink, damit sie nicht wie eine Warnung aussieht.</summary>
public sealed class AlarmPanel() : DrawnPanel(W, H)
{
    private const double W = 300, H = 86, Head = 32;
    private const string Example = "20:45";

    private string _time = Example;

    /// <summary>null = Beispielzeit</summary>
    public void Show(DateTime? due)
    {
        string time = due?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? Example;
        if (time == _time) return;
        _time = time;
        InvalidateVisual();
    }

    public override void Update(Core.CarFrame frame) { }

    protected override void Draw(DrawingContext dc)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 6);
        dc.DrawRoundedRectangle(Fill("#e0379b"), null, new Rect(9, 11, 3, 13), 1.5, 1.5);
        Text(dc, "RENN-WECKER", 17, 17.5, SansBold, 8, "#ffffff", Align.Left);
        Text(dc, _time, W - 10, 17.5, Mono, 11, "#ffffff", Align.Right);
        dc.DrawLine(Line("#3a3f48"), new Point(8, Head), new Point(W - 8, Head));
        Text(dc, "Fürs Rennen registrieren", W / 2, (Head + H) / 2 - 1, SansBold, 13, "#ffffff");
    }
}
