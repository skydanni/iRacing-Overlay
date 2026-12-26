using System.Globalization;

namespace IRacingOverlay.Core;

/// <summary>Die Session-Daten von iRacing (YAML). Ein eigener, nachsichtiger Leser für genau diese einfache Form,
/// weil iRacing Fahrernamen nicht immer regelgerecht schreibt. Fehlende Einträge ergeben <see cref="Empty"/>.</summary>
public sealed class SessionNode
{
    public static readonly SessionNode Empty = new();

    private Dictionary<string, SessionNode>? _map;
    private List<SessionNode>? _list;

    /// <summary>Wert als Text, null bei Gruppen und fehlenden Einträgen</summary>
    public string? Text { get; private init; }
    public IReadOnlyList<SessionNode> Items => _list ?? [];

    public SessionNode this[string key] => _map?.GetValueOrDefault(key) ?? Empty;
    public SessionNode this[int index] => _list is { } l && index >= 0 && index < l.Count ? l[index] : Empty;

    public double? Number => double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    public static SessionNode Parse(string yaml)
    {
        var lines = new List<(int Indent, string Text)>();
        foreach (string raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r', ' ', '\0');
            string text = line.TrimStart(' ');
            if (text.Length > 0 && text is not ("---" or "...")) lines.Add((line.Length - text.Length, text));
        }
        int pos = 0;
        return lines.Count == 0 ? Empty : Block(lines, ref pos, lines[0].Indent);
    }

    private static bool IsItem(string text) => text == "-" || text.StartsWith("- ", StringComparison.Ordinal);

    private static SessionNode Block(List<(int Indent, string Text)> lines, ref int pos, int indent)
    {
        var node = new SessionNode();
        bool list = IsItem(lines[pos].Text);
        while (pos < lines.Count)
        {
            (int at, string text) = lines[pos];
            if (at < indent || (at == indent && IsItem(text) != list)) break;
            if (at > indent) { pos++; continue; }       // unerwartete Einrückung überspringen
            if (list)
            {
                // "- Key: Wert" wie eine eingerückte Zeile ohne Strich behandeln
                string rest = text.Length > 1 ? text[1..].TrimStart(' ') : "";
                if (rest.Length == 0) { pos++; continue; }
                int inner = indent + text.Length - rest.Length;
                lines[pos] = (inner, rest);
                (node._list ??= []).Add(Block(lines, ref pos, inner));
                continue;
            }
            int colon = text.IndexOf(':');
            pos++;
            if (colon <= 0) continue;
            string value = text[(colon + 1)..].Trim();
            SessionNode child;
            if (value.Length > 0) child = new() { Text = Unquote(value) };
            else if (pos < lines.Count && (lines[pos].Indent > indent || (lines[pos].Indent == indent && IsItem(lines[pos].Text))))
                child = Block(lines, ref pos, lines[pos].Indent);
            else child = new() { Text = "" };
            (node._map ??= [])[text[..colon].Trim()] = child;
        }
        return node;
    }

    private static string Unquote(string v) =>
        v.Length >= 2 && v[0] == v[^1] && v[0] is '"' or '\'' && v.Length >= 2 ? v[1..^1] : v;
}
