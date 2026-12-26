using System.Text.Json;

namespace IRacingOverlay.Core;

/// <summary>Übernimmt die Einstellungen des Python-Overlays (iRacing_Overlay_Keypad_config.json oder iRacing_Overlay_config.json).</summary>
public static class PythonImport
{
    /// <summary>Diese drei hatten im Python-Overlay eine feste Deckkraft.</summary>
    private static readonly string[] FixedOpacity = ["delta", "gear", "radar"];

    /// <returns>Anzahl der übernommenen Positionen, 0 = keine Datei des Python-Overlays, nichts geändert</returns>
    public static int Apply(string json, AppSettings settings)
    {
        Dictionary<string, JsonElement>? old;
        try { old = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json); }
        catch (JsonException) { return 0; }
        if (old is null) return 0;

        double? Number(string key) => old.TryGetValue(key, out JsonElement e) && e.ValueKind == JsonValueKind.Number && Math.Abs(e.GetDouble()) < 100_000 ? e.GetDouble() : null;
        bool? Yes(string key) => old.TryGetValue(key, out JsonElement e) && e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.ValueKind == JsonValueKind.True : null;

        int count = 0;
        foreach (OverlayInfo info in OverlayInfo.All)
        {
            if (Number(info.Id + "_x") is not { } x || Number(info.Id + "_y") is not { } y) continue;
            (settings.Layout[info.Id].X, settings.Layout[info.Id].Y) = ((int)x, (int)y);
            count++;
        }
        if (count == 0) return 0;

        if (Number("scale") is { } scale) foreach (OverlayLayout l in settings.Layout.Values) l.Scale = (int)Math.Round(scale * 100);
        if (Number("alpha") is { } alpha)
            foreach (Profile p in settings.Profiles)
                foreach ((string id, OverlaySettings o) in p.Overlays)
                    if (!FixedOpacity.Contains(id)) o.Opacity = (int)Math.Round(alpha * 100);
        if (old.TryGetValue("ref", out JsonElement reference) && reference.ValueKind == JsonValueKind.String) settings.Options.DeltaRef = reference.GetString()!;
        if (Number("pitloss") is { } loss) settings.Options.PitLoss = (int)loss;
        if (Number("map_rot") is { } turn) settings.Options.MapRotation = (int)turn;
        if (Yes("map_flip") is { } flip) settings.Options.MapFlip = flip;
        if (Number("fuel_step") is { } step) settings.Keypad.FuelStep = (int)step;
        if (Yes("pitkeys") is { } keys) settings.Keypad.On = keys;      // steht nur in der Version mit Keypad
        settings.Normalize();
        return count;
    }
}
