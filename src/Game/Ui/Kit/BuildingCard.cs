using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>What a <see cref="BuildingCard"/> says about its building.</summary>
public enum CardState
{
    /// <summary>Can be built now.</summary>
    Available = 0,

    /// <summary>Open, but the stores hold too little (red numbers).</summary>
    Short = 1,

    /// <summary>Not open yet: dimmed with a lock; it cannot be chosen, its hover card still tells everything.</summary>
    Locked = 2,
}

/// <summary>One price of a card: an icon, how much it takes and how much the stores hold.</summary>
/// <param name="Icon">The item's icon, or null.</param>
/// <param name="Need">The price.</param>
/// <param name="Have">What the stores hold.</param>
public sealed record CardCost(Texture2D? Icon, long Need, long Have);

/// <summary>
/// A tile of the build shelf (UI v2 wave 6, CONTROLS §4.5 A, FINAL-SPEC §7, mockup 03_build): the building's art (up to 96 wide, a
/// crop of <c>BuildingArt</c>, nearest filter), its name and its price as small chips (red where the stores hold less), an era badge
/// «3/4» in the corner while the era limits the type. Hovered or chosen it lifts by 6 pixels in 0.25 s with the accent ring; a locked
/// tile is dimmed with a lock and cannot be chosen. Drawn in code from the active style's tokens.
/// </summary>
public partial class BuildingCard : Button
{
    // The lift of a hovered or chosen tile (FINAL-SPEC §7: 6–14 px in 0.25 s).
    private const float LiftPixels = 6f;
    private const float LiftSeconds = 0.25f;

    private readonly List<CardCost> _costs = [];
    private string _name = string.Empty;
    private Texture2D? _art;
    private int _built;
    private int _limit;
    private float _lift;

    /// <summary>A tile with the id <paramref name="id"/>.</summary>
    public BuildingCard(string id)
    {
        KitIds.Set(this, id);
        ToggleMode = true;
        FocusMode = FocusModeEnum.None;
        Flat = true;
        ThemeTypeVariation = UiTheme.GhostButton;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(TileWidth, TileHeight);
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public BuildingCard()
        : this("BuildingCard")
    {
    }

    /// <summary>The width of a tile.</summary>
    public static int TileWidth => Tok.CardWidth - Tok.SpaceL;

    /// <summary>The height of a tile (the art box, the name and the price).</summary>
    public static int TileHeight => (Tok.IconXl * 2) - Tok.SpaceXs;

    /// <summary>The widest the art is drawn (FINAL-SPEC: 96 px building art).</summary>
    public static int ArtWidth => Tok.IconXl + Tok.IconM;

    /// <summary>The height of the art box.</summary>
    public static int ArtHeight => Tok.IconXl + Tok.SpaceS;

    /// <summary>The state shown.</summary>
    public CardState State { get; private set; }

    /// <summary>The name as shown.</summary>
    public string NameText => _name;

    /// <summary>The prices as shown.</summary>
    public IReadOnlyList<CardCost> Costs => _costs;

    /// <summary>The tooltip content of the tile (the shelf shows its own hover card; kept for the Kit's sample and the ring).</summary>
    public TipContent? Tip { get; set; }

    /// <summary>The line of a locked tile («Нужна ратуша ур. 2»), empty otherwise.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>The lift now, 0 to 1 (smoke tests read it).</summary>
    public float Lift => _lift;

    /// <summary>
    /// Fills the tile: <paramref name="name"/> (translated), the art, the prices, what it gives (kept for the hover card), the workers it
    /// takes and the era count (<paramref name="built"/> of <paramref name="limit"/>; a limit of 0 or less hides it).
    /// </summary>
    public void Fill(string name, Texture2D? art, IReadOnlyList<CardCost> costs, string gives, int workers, Texture2D? workerIcon, int built, int limit)
    {
        ArgumentNullException.ThrowIfNull(costs);
        _name = name;
        _art = art;
        _built = built;
        _limit = limit;
        _costs.Clear();
        _costs.AddRange(costs);
        if (State != CardState.Locked)
        {
            SetState(costs.Any(c => c.Have < c.Need) ? CardState.Short : CardState.Available, null);
        }

        TooltipText = string.Empty;
        QueueRedraw();
    }

    /// <summary>
    /// Sets the state; a locked tile takes its reason («Нужна ратуша ур. 2», required) and cannot be chosen. Open tiles still
    /// choose; a short one only shows its red numbers.
    /// </summary>
    public void SetState(CardState state, string? reason)
    {
        if (state == CardState.Locked)
        {
            ArgumentException.ThrowIfNullOrEmpty(reason);
        }

        State = state;
        bool locked = state == CardState.Locked;
        Disabled = locked;
        if (locked)
        {
            SetPressedNoSignal(false);
        }

        Reason = reason ?? string.Empty;
        QueueRedraw();
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override void _Process(double delta)
    {
        float target = (IsHovered() || ButtonPressed) && !Disabled ? 1f : 0f;
        if (!Mathf.IsEqualApprox(_lift, target))
        {
            float step = (float)delta / LiftSeconds;
            _lift = target > _lift ? Math.Min(target, _lift + step) : Math.Max(target, _lift - step);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        bool parchment = UiTheme.Style == UiStyleId.Parchment;
        bool lit = (IsHovered() || ButtonPressed) && !Disabled;
        float up = MathF.Round(_lift * LiftPixels);
        var box = new Rect2(new Vector2(0, -up), Size);
        float radius = parchment ? 6 : 3;
        Color tint = State == CardState.Locked ? UiTheme.LockedTint : Colors.White;

        // The tile: a raised well, the accent ring and glow when lit.
        if (lit)
        {
            HudDraw.Round(this, box.Grow(2), Tok.AccentGold with { A = 0.16f }, radius + 2);
            HudDraw.Gradient(this, box, Tok.AccentGold with { A = parchment ? 0.22f : 0.16f }, Tok.AccentGold with { A = 0.04f }, radius);
            HudDraw.Ring(this, box, Tok.AccentGold, radius, parchment ? 2f : 1f);
        }
        else
        {
            HudDraw.Round(this, box, Tok.SurfaceRaised, radius);
            HudDraw.Ring(this, box, Tok.LineHair, radius);
        }

        // The art, kept in its aspect inside the art box, never upscaled by a fraction.
        var artBox = new Rect2(box.Position.X + ((box.Size.X - ArtWidth) / 2), box.Position.Y + Tok.SpaceXs, ArtWidth, ArtHeight);
        if (_art is not null)
        {
            Vector2 size = _art.GetSize();
            float scale = Math.Min(artBox.Size.X / size.X, artBox.Size.Y / size.Y);
            scale = scale >= 1 ? MathF.Floor(scale) : scale;
            Vector2 shown = size * scale;
            var at = new Rect2((artBox.Position + ((artBox.Size - shown) / 2)).Round(), shown.Round());
            DrawTextureRect(_art, at, false, State == CardState.Locked ? tint with { A = 0.55f } : Colors.White);
        }

        Font? font = UiTheme.FontOf(Tok.Strong);
        Font? small = UiTheme.FontOf(Tok.Caption);
        float nameMiddle = artBox.End.Y + (Tok.Strong.Size / 2f) + Tok.SpaceXs;
        if (font is not null && _name.Length > 0)
        {
            string shown = Fit(font, Tok.Strong.Size, _name, box.Size.X - Tok.SpaceS);
            float w = HudDraw.Width(font, Tok.Strong.Size, shown);
            HudDraw.Text(this, font, Tok.Strong.Size, shown, box.Position.X + ((box.Size.X - w) / 2), nameMiddle,
                State == CardState.Locked ? Tok.TextDisabled : lit ? (parchment ? Tok.TextMain : Tok.AccentGoldLight) : Tok.TextMain);
        }

        DrawCosts(box, small, nameMiddle + (Tok.Strong.Size / 2f) + Tok.SpaceXs + (Tok.IconS / 2f));

        // The era's count in the top right corner, the lock in the top left.
        if (_limit > 0 && small is not null)
        {
            string era = string.Create(CultureInfo.InvariantCulture, $"{_built}/{_limit}");
            float w = HudDraw.Width(small, Tok.Caption.Size, era) + Tok.SpaceS;
            var pill = new Rect2(box.End.X - w - Tok.SpaceXs, box.Position.Y + Tok.SpaceXs, w, Tok.BadgeHeight + 2);
            HudDraw.Pill(this, pill, _built >= _limit ? Tok.StateBad : Tok.SurfaceInset, Tok.LineHair, 0);
            HudDraw.Text(this, small, Tok.Caption.Size, era, pill.Position.X + (Tok.SpaceS / 2f), pill.Position.Y + (pill.Size.Y / 2),
                _built >= _limit ? Tok.AccentOnPrimary : Tok.TextMuted);
        }

        if (State == CardState.Locked && BuildIcons.State("lock") is { } lockIcon)
        {
            DrawTextureRect(lockIcon, new Rect2(box.Position + new Vector2(Tok.SpaceXs, Tok.SpaceXs), new Vector2(Tok.IconS, Tok.IconS)), false);
        }
    }

    // The prices under the name: an icon of 16 and the number, red when the stores hold less; centred in one line.
    private void DrawCosts(Rect2 box, Font? font, float middle)
    {
        if (font is null || _costs.Count == 0)
        {
            return;
        }

        int size = Tok.Caption.Size;
        float total = 0;
        foreach (CardCost cost in _costs)
        {
            total += Tok.IconS + 2 + HudDraw.Width(font, size, Number(cost)) + Tok.SpaceS;
        }

        float x = box.Position.X + ((box.Size.X - total + Tok.SpaceS) / 2);
        foreach (CardCost cost in _costs)
        {
            if (cost.Icon is not null)
            {
                DrawTextureRect(cost.Icon, new Rect2(MathF.Round(x), MathF.Round(middle - (Tok.IconS / 2f)), Tok.IconS, Tok.IconS), false);
            }

            x += Tok.IconS + 2;
            bool shortOf = cost.Have < cost.Need;
            x += HudDraw.Text(this, font, size, Number(cost), x, middle, shortOf ? Tok.StateBad : State == CardState.Locked ? Tok.TextDisabled : Tok.TextMain);
            x += Tok.SpaceS;
        }
    }

    private static string Number(CardCost cost) => cost.Need.ToString(CultureInfo.InvariantCulture);

    // The text cut with an ellipsis to fit `width`.
    private static string Fit(Font font, int size, string text, float width)
    {
        if (HudDraw.Width(font, size, text) <= width)
        {
            return text;
        }

        for (int n = text.Length - 1; n > 1; n--)
        {
            string cut = text[..n].TrimEnd() + "…";
            if (HudDraw.Width(font, size, cut) <= width)
            {
                return cut;
            }
        }

        return text;
    }
}
