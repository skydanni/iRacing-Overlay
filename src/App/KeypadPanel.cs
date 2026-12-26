using System.Windows.Media;
using IRacingOverlay.Core;

namespace IRacingOverlay.App;

/// <summary>Kurze Rückmeldung nach jedem Keypad-Tastendruck (Vorlage: KeypadToast)</summary>
public sealed class KeypadPanel() : DrawnPanel(W, H)
{
    private const double W = 300, H = 34, TextAt = 70;
    private const string Example = "Rückmeldung zu Tastendrücken";

    private string _text = Example;

    /// <summary>null = Beispieltext</summary>
    public void Show(string? text)
    {
        text ??= Example;
        if (text == _text) return;
        _text = text;
        Resize(Math.Max(W, TextAt + TextWidth(text, SansBold, 10) + 12), H);       // "Tank voll (Autofuel an!)" ist länger als die Vorlage breit
        InvalidateVisual();
    }

    public override void Update(CarFrame frame) { }

    protected override void Draw(DrawingContext dc)
    {
        Frame(dc, "#1b1e24", "#3a3f48", 8);
        Text(dc, "KEYPAD", 10, H / 2, SansBold, 7, "#8b949e", Align.Left);
        Text(dc, _text, TextAt, H / 2, SansBold, 10, _text == Example ? "#8b949e" : "#ffffff", Align.Left);
    }
}
