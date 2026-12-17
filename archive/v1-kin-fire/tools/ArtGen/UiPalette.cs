using System.Globalization;
using System.Text.Json;

namespace ArtGen;

/// <summary>
/// The colour tokens of one interface style, read from <c>data/ui/theme.json</c> (UI v2 wave 1): the atlas of a style is drawn
/// from the same values the game's theme uses, so a token changed in the data changes the frames too (and the atlas test asks
/// for a fresh <c>tools/artgen.sh ui</c>). Tokens are named by their path under <c>styles.&lt;id&gt;.colors</c>, as
/// <c>surface.panel</c> or <c>hud.edge</c>.
/// </summary>
public sealed class UiPalette
{
    private readonly Dictionary<string, Rgba> _colors = new(StringComparer.Ordinal);

    private UiPalette(string style) => Style = style;

    /// <summary>The style id (<c>crystal</c> or <c>parchment</c>).</summary>
    public string Style { get; }

    /// <summary>True for «Пергамент и чернила».</summary>
    public bool Parchment => Style == "parchment";

    /// <summary>The token <paramref name="path"/> (throws for an unknown one: a typo is a bug).</summary>
    public Rgba this[string path] => _colors.TryGetValue(path, out Rgba c) ? c : throw new KeyNotFoundException($"theme.json has no colour {Style}.{path}");

    /// <summary>The palette of <paramref name="style"/> from the repository's <c>data/ui/theme.json</c>.</summary>
    public static UiPalette Load(string style)
    {
        string path = Path.Combine(ArtGenerator.FindRepoRoot(AppContext.BaseDirectory), "data", "ui", "theme.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement colors = doc.RootElement.GetProperty("styles").GetProperty(style).GetProperty("colors");
        var palette = new UiPalette(style);
        palette.Read(colors, string.Empty);
        return palette;
    }

    /// <summary>Reads <c>#rrggbb</c> or <c>#rrggbbaa</c>.</summary>
    public static Rgba Parse(string hex)
    {
        byte Part(int at) => byte.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new Rgba(Part(1), Part(3), Part(5), hex.Length == 9 ? Part(7) : (byte)255);
    }

    private void Read(JsonElement node, string prefix)
    {
        foreach (JsonProperty p in node.EnumerateObject())
        {
            string name = prefix.Length == 0 ? p.Name : prefix + "." + p.Name;
            if (p.Value.ValueKind == JsonValueKind.Object)
            {
                Read(p.Value, name);
            }
            else if (p.Value.ValueKind == JsonValueKind.String)
            {
                _colors[name] = Parse(p.Value.GetString()!);
            }
        }
    }
}
