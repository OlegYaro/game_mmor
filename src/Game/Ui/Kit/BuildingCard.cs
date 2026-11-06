using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>What a <see cref="BuildingCard"/> says about its building.</summary>
public enum CardState
{
    /// <summary>Can be built now.</summary>
    Available = 0,

    /// <summary>Open, but the stores hold too little (red chips).</summary>
    Short = 1,

    /// <summary>Not open yet: dimmed, a lock and «Нужна ратуша ур. N»; it cannot be chosen, its tooltip still tells everything.</summary>
    Locked = 2,
}

/// <summary>One price of a card: an icon, how much it takes and how much the stores hold.</summary>
/// <param name="Icon">The item's icon, or null.</param>
/// <param name="Need">The price.</param>
/// <param name="Have">What the stores hold.</param>
public sealed record CardCost(Texture2D? Icon, long Need, long Have);

/// <summary>
/// The card of a building in the build menu (iteration 2, В2, 04_ui_design.md §A6 and §B1): the art (size.iconXl, a crop of
/// <c>BuildingArt</c>, nearest filter: it is pixel art), the name, the price as chips (red where short), what it gives in one
/// line, the workers (icon and number) and the era badge «3/4». A locked card is dimmed with a lock and the reason and cannot be
/// chosen.
/// </summary>
public partial class BuildingCard : Button
{
    private readonly TextureRect _art;
    private readonly Label _name;
    private readonly HFlowContainer _costs;
    private readonly Label _gives;
    private readonly ResourceChip _workers;
    private readonly Badge _era;
    private readonly Badge _lock;
    private readonly Label _reason;

    /// <summary>A card with the id <paramref name="id"/>.</summary>
    public BuildingCard(string id)
    {
        KitIds.Set(this, id);
        ToggleMode = true;
        FocusMode = FocusModeEnum.None;
        ThemeTypeVariation = UiTheme.CardButton;
        CustomMinimumSize = new Vector2(Tok.CardWidth, 0);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore };
        column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var top = new HBoxContainer { Name = "Top", MouseFilter = MouseFilterEnum.Ignore };
        _art = new TextureRect
        {
            Name = "Art",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconXl, Tok.IconXl),
        };
        _era = new Badge("Era", BadgeKind.Count) { Visible = false, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _lock = new Badge("Lock", BadgeKind.Lock) { Visible = false, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        top.AddChild(_art);
        top.AddChild(_era);
        top.AddChild(_lock);
        _name = UiTheme.Label(string.Empty, UiTheme.Strong);
        _name.Name = "BuildingName";
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _costs = new HFlowContainer { Name = "Costs", MouseFilter = MouseFilterEnum.Ignore };
        _gives = UiTheme.Label(string.Empty, UiTheme.Small);
        _gives.Name = "Gives";
        _gives.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _workers = new ResourceChip("Workers") { Visible = false };
        _reason = UiTheme.Label(string.Empty, UiTheme.Muted);
        _reason.Name = "Reason";
        _reason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reason.Visible = false;
        column.AddChild(top);
        column.AddChild(_name);
        column.AddChild(_costs);
        column.AddChild(_gives);
        column.AddChild(_workers);
        column.AddChild(_reason);
        AddChild(column);
        column.MinimumSizeChanged += () => CustomMinimumSize = new Vector2(Tok.CardWidth, column.GetCombinedMinimumSize().Y);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public BuildingCard()
        : this("BuildingCard")
    {
    }

    /// <summary>The state shown.</summary>
    public CardState State { get; private set; }

    /// <summary>The tooltip of the card (all the data, also on a locked card).</summary>
    public TipContent? Tip { get; set; }

    /// <summary>
    /// Fills the card: <paramref name="name"/> (translated), the art, the prices, what it gives, the workers it takes (0 hides
    /// them) and the era count (<paramref name="built"/> of <paramref name="limit"/>; a limit of 0 hides it).
    /// </summary>
    public void Fill(string name, Texture2D? art, IReadOnlyList<CardCost> costs, string gives, int workers, Texture2D? workerIcon, int built, int limit)
    {
        ArgumentNullException.ThrowIfNull(costs);
        _name.Text = name;
        _art.Texture = art;
        _gives.Text = gives;
        _gives.Visible = gives.Length > 0;
        _workers.Visible = workers > 0;
        _workers.SetIcon(workerIcon);
        _workers.SetStock(workers);
        _era.Visible = limit > 0;
        _era.Text = string.Create(CultureInfo.InvariantCulture, $"{built}/{limit}");
        _era.Kind = limit > 0 && built >= limit ? BadgeKind.Alert : BadgeKind.Count;
        while (_costs.GetChildCount() > costs.Count)
        {
            Node last = _costs.GetChild(_costs.GetChildCount() - 1);
            _costs.RemoveChild(last);
            last.QueueFree();
        }

        bool shortOfAny = false;
        for (int i = 0; i < costs.Count; i++)
        {
            if (i >= _costs.GetChildCount())
            {
                _costs.AddChild(new ResourceChip("Cost" + i.ToString(CultureInfo.InvariantCulture), ChipKind.Cost));
            }

            var chip = (ResourceChip)_costs.GetChild(i);
            chip.SetIcon(costs[i].Icon);
            chip.SetCost(costs[i].Need, costs[i].Have);
            shortOfAny |= chip.IsShort;
        }

        if (State != CardState.Locked)
        {
            SetState(shortOfAny ? CardState.Short : CardState.Available, null);
        }

        TooltipText = Tip?.Title ?? name;
    }

    /// <summary>
    /// Sets the state; a locked card takes its reason («Нужна ратуша ур. 2», required) and cannot be chosen. Open cards still
    /// choose; a short one only shows its red chips.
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

        Modulate = locked ? UiTheme.LockedTint : Colors.White;
        _lock.Visible = locked;
        _reason.Visible = locked;
        _reason.Text = reason ?? string.Empty;
    }

    public override GodotObject? _MakeCustomTooltip(string forText) => Tip is { } tip ? KitTooltip.Build(tip) : null;
}
