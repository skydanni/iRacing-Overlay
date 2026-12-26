namespace IRacingOverlay.Core;

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

public static class ScreenPlacement
{
    /// <summary>So viel einer Anzeige muss sichtbar sein, damit man sie noch greifen kann.</summary>
    public const int MinVisible = 24;

    /// <summary>Position unverändert, wenn die Anzeige auf einem Monitor greifbar ist, sonst auf den Hauptmonitor holen.</summary>
    /// <param name="monitors">alle Monitore, der Hauptmonitor zuerst</param>
    public static (int X, int Y) Rescue(PixelRect overlay, IReadOnlyList<PixelRect> monitors)
    {
        if (monitors.Count == 0 || monitors.Any(m => Visible(overlay, m))) return (overlay.X, overlay.Y);
        PixelRect main = monitors[0];
        return (Fit(overlay.X, overlay.Width, main.X, main.Right), Fit(overlay.Y, overlay.Height, main.Y, main.Bottom));
    }

    private static bool Visible(PixelRect o, PixelRect m) =>
        Math.Min(o.Right, m.Right) - Math.Max(o.X, m.X) >= MinVisible &&
        Math.Min(o.Bottom, m.Bottom) - Math.Max(o.Y, m.Y) >= MinVisible;

    private static int Fit(int pos, int size, int from, int to) => Math.Max(from, Math.Min(pos, to - size));
}
