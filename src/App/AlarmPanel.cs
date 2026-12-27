using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRacingOverlay.App;

/// <summary>Einblendung des Renn-Weckers</summary>
public sealed class AlarmPanel() : DrawnPanel(W, H)
{
    private const double W = 340, H = 132, Head = 34;
    private const string Example = "20:45", Yellow = "#f5c518";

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
        var body = new Rect(0.75, 0.75, W - 1.5, H - 1.5);
        dc.DrawRoundedRectangle(Fill("#2b2d31"), Line("#141518", 1.5), body, 9, 9);
        dc.PushClip(new RectangleGeometry(Rect.Inflate(body, -0.75, -0.75), 8.5, 8.5));
        dc.DrawRectangle(Fill(Yellow), null, new Rect(0, 0, W, Head));
        dc.Pop();
        Text(dc, "RENN-WECKER", 14, Head / 2, SansBold, 11, "#111111", Align.Left);
        Text(dc, "Fürs Rennen registrieren!", W / 2, 68, SansBold, 17, "#ffffff");

        const double low = 101;
        double before = TextWidth("Es ist ", Sans, 11), clock = TextWidth(_time, Mono, 14), x = (W - before - clock - TextWidth(" Uhr", Sans, 11)) / 2;
        Text(dc, "Es ist ", x, low, Sans, 11, "#c9d1d9", Align.Left);
        Text(dc, _time, x + before, low, Mono, 14, Yellow, Align.Left);
        Text(dc, " Uhr", x + before + clock, low, Sans, 11, "#c9d1d9", Align.Left);
    }
}
