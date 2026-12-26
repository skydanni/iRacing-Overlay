using System.Windows;
using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>TC | Gang | km/h | ABS (Vorlage: GearPanel)</summary>
public sealed class GearPanel() : ViewPanel<GearView>(W, H, GearView.From)
{
    private const double W = 330, H = 92;

    protected override void Draw(DrawingContext dc, GearView v)
    {
        Frame(dc, "#282c34", "#57606a", 7);
        Setting(dc, 26, "TC", v.Tc, "#ffd33d", v.TcActive ? "#4a3f12" : null);

        dc.DrawRoundedRectangle(Fill("#22262e"), null, new Rect(54, 10, 98, H - 20), 5, 5);
        string gear = v.Shift switch { ShiftState.Now => "#ff4d4d", ShiftState.Soon => "#ffd33d", _ => "#ffffff" };
        Text(dc, v.Gear, 103, H * 0.47, Mono, 44, gear);
        Text(dc, "GANG", 103, H * 0.86, Sans, 7, "#8b949e");

        Text(dc, v.Speed, 222, H * 0.42, Mono, 30, "#ffffff");
        Text(dc, "km/h", 222, H * 0.80, Sans, 9, "#c9d1d9");

        dc.DrawLine(Line("#3a3f48"), new Point(278, 16), new Point(278, H - 16));
        Setting(dc, W - 26, "ABS", v.Abs, "#539bf5", v.AbsActive ? "#15335c" : null);
    }

    private void Setting(DrawingContext dc, double x, string label, string value, string color, string? tint)
    {
        if (tint is not null) dc.DrawRoundedRectangle(Fill(tint), null, new Rect(x - 19, 9, 38, H - 18), 4, 4);
        Text(dc, value, x, H * 0.44, Mono, 24, color);
        Text(dc, label, x, H * 0.80, SansBold, 8, "#8b949e");
    }
}
