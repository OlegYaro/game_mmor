using System.Globalization;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Card;

/// <summary>
/// A chip of a price (CONTROLS §2 «чего не хватает», FINAL-SPEC §5.1 and mockup 01): the item's icon and the number; when there is
/// enough a warm tint and a tick («25 ✓»), when not the red hatching, «8/15» and the shortfall «−7». Drawn from the style's tokens.
/// </summary>
public partial class CostChip : Control
{
    private Texture2D? _icon;
    private int _need;
    private long _have;

    /// <summary>A chip of the card's height.</summary>
    public CostChip()
    {
        MouseFilter = MouseFilterEnum.Pass;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(0, Tok.ButtonHeight);
    }

    /// <summary>The item's content id.</summary>
    public string Item { get; private set; } = string.Empty;

    /// <summary>True while there is enough.</summary>
    public bool Enough => _have >= _need;

    /// <summary>Shows <paramref name="need"/> of <paramref name="item"/> with <paramref name="have"/> in the storages.</summary>
    public void Set(string item, Texture2D? icon, int need, long have, string tooltip)
    {
        TooltipText = tooltip;
        if (Item == item && _icon == icon && _need == need && _have == have)
        {
            return;
        }

        (Item, _icon, _need, _have) = (item, icon, need, have);
        UpdateMinimumSize();
        QueueRedraw();
    }

    public override Vector2 _GetMinimumSize()
    {
        Font? strong = UiTheme.FontOf(Tok.Strong);
        float w = Tok.SpaceXs + Tok.IconM + Tok.SpaceXs + HudDraw.Width(strong, Tok.Strong.Size, Main()) + Tok.SpaceXs;
        w += Enough ? Tok.IconS : Tok.SpaceS + HudDraw.Width(strong, Tok.Strong.Size, Short());
        return new Vector2(w + Tok.SpaceXs, Tok.ButtonHeight);
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        bool parchment = UiTheme.Style == UiStyleId.Parchment;
        if (Enough)
        {
            HudDraw.Round(this, box, Tok.AccentGold with { A = 0.14f }, 3);
            HudDraw.Ring(this, box, Tok.AccentGold with { A = 0.55f }, 3);
        }
        else
        {
            HudDraw.Hatch(this, box, Tok.StateBad with { A = 0.26f }, Tok.StateBad with { A = 0.06f }, 3, 3f, parchment);
            HudDraw.Ring(this, box, Tok.StateBad, 3);
        }

        float x = Tok.SpaceXs;
        float middle = Size.Y / 2;
        if (_icon is not null)
        {
            DrawTextureRect(_icon, new Rect2(x, middle - (Tok.IconM / 2f), Tok.IconM, Tok.IconM), false);
        }

        x += Tok.IconM + Tok.SpaceXs;
        Font? strong = UiTheme.FontOf(Tok.Strong);
        x += HudDraw.Text(this, strong, Tok.Strong.Size, Main(), x, middle, Tok.TextMain);
        if (Enough)
        {
            // The tick.
            float s = Tok.IconS / 2f;
            var c = new Vector2(x + s, middle);
            Color tick = parchment ? Tok.StateGood : Tok.AccentGoldLight;
            DrawPolyline([c + new Vector2(-s * .6f, 0), c + new Vector2(-s * .15f, s * .45f), c + new Vector2(s * .6f, -s * .5f)], tick, 2f, true);
        }
        else
        {
            x += Tok.SpaceS;
            string shortfall = Short();
            float w = HudDraw.Width(strong, Tok.Strong.Size, shortfall);
            HudDraw.Round(this, new Rect2(x - Tok.SpaceXs, Tok.SpaceS, w + Tok.SpaceS, Size.Y - Tok.SpaceL), Tok.StateBad, 2);
            HudDraw.Text(this, strong, Tok.Strong.Size, shortfall, x, middle, Tok.AccentOnPrimary);
        }
    }

    // «25» when there is enough, «8/15» when not.
    private string Main() => Enough
        ? _need.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{_have}/{_need}");

    private string Short() => "−" + (_need - _have).ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// A round portrait slot (the card's worker row, the garrison, the dwellers, «Назначения»): the face cut round in a ring, the name
/// under it, a skill badge; an empty slot is a dashed ring with «+». It is a button: the owner decides what a click does.
/// </summary>
public partial class PortraitSlot : Button
{
    private string? _portrait;
    private string _name = string.Empty;
    private int _skill = -1;
    private bool _chosen;
    private bool _alert;

    /// <summary>A slot of <paramref name="diameter"/> with a name line under it when <paramref name="named"/>.</summary>
    public PortraitSlot(int diameter, bool named)
    {
        Diameter = diameter;
        Named = named;
        FocusMode = FocusModeEnum.None;
        Flat = true;
        ThemeTypeVariation = UiTheme.GhostButton;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(diameter + Tok.SpaceXs, diameter + (named ? Tok.Caption.Size + Tok.SpaceS : Tok.SpaceXs));
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public PortraitSlot()
        : this(Tok.IconL, true)
    {
    }

    /// <summary>The ring's diameter.</summary>
    public int Diameter { get; }

    /// <summary>True when the name stands under the ring.</summary>
    public bool Named { get; }

    /// <summary>True while the slot holds nobody.</summary>
    public bool Empty => _portrait is null;

    /// <summary>The resident shown, or <see cref="Core.Entities.EntityId.None"/>.</summary>
    public Core.Entities.EntityId Resident { get; set; }

    /// <summary>The name or the empty slot's word as shown.</summary>
    public string NameText => _name;

    /// <summary>Shows a resident (a portrait id), its name and skill (negative: no badge).</summary>
    public void Show(string? portrait, string name, int skill, bool chosen = false, bool alert = false)
    {
        if (_portrait == portrait && _name == name && _skill == skill && _chosen == chosen && _alert == alert)
        {
            return;
        }

        (_portrait, _name, _skill, _chosen, _alert) = (portrait, name, skill, chosen, alert);
        QueueRedraw();
    }

    /// <summary>Shows an empty slot with <paramref name="word"/> under it («место», «найм»).</summary>
    public void ShowEmpty(string word, bool chosen = false) => Show(null, word, -1, chosen);

    public override void _Draw()
    {
        float r = Diameter / 2f;
        var c = new Vector2(Size.X / 2, r + 1);
        bool hover = IsHovered() && !Disabled;
        Color ring = _chosen ? Tok.AccentChosen : _alert ? Tok.StateBad : hover ? Tok.AccentGold : Tok.LineStrong;
        if (_portrait is null)
        {
            DrawCircle(c, r - 1, Tok.SurfaceInset);
            DrawDashedRing(c, r - 1, ring);
            float p = r * .32f;
            Color plus = hover || _chosen ? Tok.AccentGold : Tok.TextMuted;
            DrawLine(c + new Vector2(-p, 0), c + new Vector2(p, 0), plus, 2f);
            DrawLine(c + new Vector2(0, -p), c + new Vector2(0, p), plus, 2f);
        }
        else
        {
            float scale = MathF.Max(1, MathF.Round(Diameter / (float)PortraitAtlasLayout.Logical));
            ResidentFaces.DrawFramed(this, _portrait, c, r, scale, ring, _chosen || hover ? 2.5f : 2f);
            if (_skill >= 0)
            {
                float b = Tok.IconS / 2f + 1;
                var at = c + new Vector2(r * .72f, r * .72f);
                DrawCircle(at, b, Tok.AccentGold);
                DrawArc(at, b, 0, Mathf.Tau, 24, Tok.SurfacePanelEnd, 1.5f, true);
                Font? font = UiTheme.FontOf(Tok.KeyCap);
                string s = _skill.ToString(CultureInfo.InvariantCulture);
                float w = HudDraw.Width(font, Tok.KeyCap.Size, s);
                HudDraw.Text(this, font, Tok.KeyCap.Size, s, at.X - (w / 2), at.Y, Tok.AccentOnGold);
            }
        }

        if (Named && _name.Length > 0)
        {
            Font? font = UiTheme.FontOf(Tok.Caption);
            float w = HudDraw.Width(font, Tok.Caption.Size, _name);
            HudDraw.Text(this, font, Tok.Caption.Size, _name, (Size.X - w) / 2, Diameter + (Tok.Caption.Size / 2f) + Tok.SpaceXs, _portrait is null ? Tok.TextMuted : Tok.TextMain);
        }
    }

    private void DrawDashedRing(Vector2 c, float r, Color color)
    {
        const int dashes = 16;
        for (int i = 0; i < dashes; i++)
        {
            float a = i * Mathf.Tau / dashes;
            DrawArc(c, r, a, a + (Mathf.Tau / dashes * .55f), 4, color, 1.5f, true);
        }
    }
}
