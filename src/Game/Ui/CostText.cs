using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// A cost line for the menus: every item as a dot in its category colour, the name and the amount; an amount the settlement
/// does not have (<see cref="Construction.CountAvailable"/>) is red. The label is rebuilt only when an amount, a stock or the
/// language changed (the last state is kept in the label's meta data).
/// </summary>
public static class CostText
{
    private const string MetaKey = "cost_key";
    private const int DotSize = 12;

    private static readonly Dictionary<Color, Texture2D> _dots = [];

    /// <summary>An empty cost label of <paramref name="width"/> that wraps and ignores the mouse.</summary>
    public static RichTextLabel Create(int width)
    {
        var label = new RichTextLabel
        {
            FitContent = true,
            ScrollActive = false,
            BbcodeEnabled = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(width, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("normal_font_size", UiTheme.FontSmall);
        label.AddThemeColorOverride("default_color", UiTheme.Ink);
        return label;
    }

    /// <summary>State of <paramref name="cost"/> in <paramref name="sim"/> as text: amounts and stocks (changes when either does).</summary>
    public static string Key(Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(cost);
        var key = new StringBuilder();
        foreach (ItemAmountDef entry in cost)
        {
            int have = sim.Content.TryGetId(entry.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            key.Append(entry.Item).Append(':').Append(entry.Count).Append(have >= entry.Count ? '+' : '-').Append(';');
        }

        return key.Append(TranslationServer.GetLocale()).ToString();
    }

    /// <summary>Writes <paramref name="cost"/> into <paramref name="label"/> (no change when nothing changed).</summary>
    public static void Fill(RichTextLabel label, Node owner, Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(owner);
        string key = Key(sim, cost);
        if (label.HasMeta(MetaKey) && label.GetMeta(MetaKey).AsString() == key)
        {
            return;
        }

        label.SetMeta(MetaKey, key);
        label.Clear();
        if (cost.Count == 0)
        {
            label.PushColor(UiTheme.Mute);
            label.AddText(owner.Tr("ui.build.details.free"));
            label.Pop();
            return;
        }

        for (int i = 0; i < cost.Count; i++)
        {
            ItemAmountDef entry = cost[i];
            int have = sim.Content.TryGetId(entry.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            string? category = sim.Content.TryGet(entry.Item, out ItemDef def) ? def.Category : null;
            if (i > 0)
            {
                label.AddText("  ");
            }

            label.AddImage(Dot(UiTheme.CategoryColor(category)), DotSize, DotSize);
            label.PushColor(have >= entry.Count ? UiTheme.Ink : UiTheme.Bad);
            // No break inside "Wood 20": the non-breaking spaces keep a pair on one line.
            label.AddText("\u00a0" + BuildingText.ItemName(owner, sim.Content, entry.Item).Replace(' ', '\u00a0') + "\u00a0" + entry.Count.ToString(CultureInfo.InvariantCulture));
            label.Pop();
        }
    }

    // A round dot texture of the colour (made once).
    private static Texture2D Dot(Color color)
    {
        if (_dots.TryGetValue(color, out Texture2D? cached))
        {
            return cached;
        }

        Image image = Image.CreateEmpty(DotSize, DotSize, false, Image.Format.Rgba8);
        float r = DotSize / 2f;
        Color rim = color.Darkened(0.45f);
        for (int y = 0; y < DotSize; y++)
        {
            for (int x = 0; x < DotSize; x++)
            {
                float dx = x + 0.5f - r;
                float dy = y + 0.5f - r;
                float d = MathF.Sqrt((dx * dx) + (dy * dy));
                image.SetPixel(x, y, d > r ? new Color(0, 0, 0, 0) : d > r - 1.5f ? rim : color);
            }
        }

        Texture2D texture = ImageTexture.CreateFromImage(image);
        _dots[color] = texture;
        return texture;
    }
}
