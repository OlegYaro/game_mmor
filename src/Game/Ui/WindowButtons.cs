using System.Globalization;
using System.Text.RegularExpressions;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The window buttons on the right of the <see cref="TopBar"/> (iteration 2, В7, 04_ui_design.md §B4): one square icon button per
/// window — build (B), residents (J), storage (K), factions (O), trade (T), map (M) and the chief (C) — in one row, each with its key
/// in a badge in the corner. The name and the key are in the tooltip. The width never changes: «Караван: 11 ч» is a timer badge on
/// the trade button and «Вождь: талант!» a «!» badge on the chief's, not longer texts. The buttons only raise events; the owner opens
/// the panels. The key of a button is read from the end of its tooltip text («Жители (J)»), so strings.csv stays the one place that
/// names it.
/// </summary>
public partial class WindowButtons : HBoxContainer
{
    private static readonly Regex _keyOf = KeyPattern();

    /// <summary>The "Build" button was pressed.</summary>
    public event Action? BuildRequested;

    /// <summary>The "Residents" button was pressed.</summary>
    public event Action? ResidentsRequested;

    /// <summary>The "Storage" button was pressed.</summary>
    public event Action? StorageRequested;

    /// <summary>The "Factions" button was pressed.</summary>
    public event Action? FactionsRequested;

    /// <summary>The "Trade" button was pressed.</summary>
    public event Action? TradeRequested;

    /// <summary>The "Map" button was pressed.</summary>
    public event Action? MapRequested;

    /// <summary>The "Chief" button was pressed (wave 5a).</summary>
    public event Action? HeroRequested;

    /// <summary>The "Chief" button (wave 5a): it glows and carries a «!» while a talent waits to be chosen.</summary>
    public Button HeroButton { get; private set; } = null!;

    /// <summary>True while the chief's button says a talent waits.</summary>
    public bool TalentPending { get; private set; }

    /// <summary>The "Build" button.</summary>
    public Button BuildButton { get; private set; } = null!;

    /// <summary>The "Residents" button.</summary>
    public Button ResidentsButton { get; private set; } = null!;

    /// <summary>The "Storage" button.</summary>
    public Button StorageButton { get; private set; } = null!;

    /// <summary>The "Factions" button.</summary>
    public Button FactionsButton { get; private set; } = null!;

    /// <summary>The "Trade" button.</summary>
    public Button TradeButton { get; private set; } = null!;

    /// <summary>The "Map" button.</summary>
    public Button MapButton { get; private set; } = null!;

    /// <summary>Every button, left to right (the smoke test measures them).</summary>
    public IReadOnlyList<Button> All => [BuildButton, ResidentsButton, StorageButton, FactionsButton, TradeButton, MapButton, HeroButton];

    /// <summary>The text of the badge on the trade button (the caravan's hours), or empty.</summary>
    public string TradeBadgeText => _tradeBadge.Visible ? _tradeBadge.Text : string.Empty;

    /// <summary>True while the chief's button shows its «!» badge.</summary>
    public bool HeroBadgeShown => _heroBadge.Visible;

    private Badge _tradeBadge = null!;
    private Badge _heroBadge = null!;
    private bool _pulse;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetProcess(false);
        BuildButton = Add("Build", "build", "ui.window.build_button", () => BuildRequested?.Invoke());
        ResidentsButton = Add("Residents", "residents", "ui.window.residents_button", () => ResidentsRequested?.Invoke());
        StorageButton = Add("Storage", "stocks", "ui.window.storage_button", () => StorageRequested?.Invoke());
        FactionsButton = Add("Factions", "factions", "ui.window.factions_button", () => FactionsRequested?.Invoke());
        TradeButton = Add("Trade", "trade", "ui.window.trade_button", () => TradeRequested?.Invoke());
        MapButton = Add("Map", "map", "ui.window.map_button", () => MapRequested?.Invoke());
        HeroButton = Add("Hero", "hero", "ui.window.hero_button", () => HeroRequested?.Invoke());
        _tradeBadge = CornerBadge(TradeButton, BadgeKind.Count);
        _heroBadge = CornerBadge(HeroButton, BadgeKind.Alert);
    }

    /// <summary>
    /// Wave 5a: marks the chief's button while a talent waits to be chosen (the gold style, a «!» badge, the same soft pulse as the
    /// caravan's); otherwise the tooltip names the chief's level.
    /// </summary>
    public void SetChief(int level, bool talentPending)
    {
        if (HeroButton is null)
        {
            return;
        }

        string text = talentPending
            ? Tr("ui.window.hero_talent")
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.window.hero_level"), level);
        if (!string.Equals(HeroButton.TooltipText, text, StringComparison.Ordinal))
        {
            HeroButton.TooltipText = text;
        }

        SetVariation(HeroButton, talentPending);
        _heroBadge.Visible = talentPending;
        TalentPending = talentPending;
        SetProcess(_pulse || talentPending);
        if (!talentPending)
        {
            HeroButton.SelfModulate = Colors.White;
        }
    }

    /// <summary>
    /// Marks the trade button while somebody trades: its own gold style, a soft pulse of brightness and, with
    /// <paramref name="hoursLeft"/> of at least 0, a badge with how long the caravan stays («11 ч»).
    /// </summary>
    public void SetCaravanHere(bool here, int hoursLeft = -1)
    {
        if (TradeButton is null)
        {
            return;
        }

        SetVariation(TradeButton, here);
        bool timer = here && hoursLeft >= 0;
        _tradeBadge.Visible = timer;
        if (timer)
        {
            _tradeBadge.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.window.trade_here_badge"), hoursLeft);
        }

        string tip = timer
            ? string.Format(CultureInfo.InvariantCulture, Tr("ui.window.trade_here"), hoursLeft)
            : Tr("ui.window.trade_button");
        if (!string.Equals(TradeButton.TooltipText, tip, StringComparison.Ordinal))
        {
            TradeButton.TooltipText = tip;
        }

        _pulse = here;
        SetProcess(here || TalentPending);
        if (!here)
        {
            TradeButton.SelfModulate = Colors.White;
        }
    }

    /// <summary>True while the trade button pulses (a caravan stands or the hero is at a market).</summary>
    public bool Pulsing => _pulse;

    public override void _Process(double delta)
    {
        if (TradeButton is null || (!_pulse && !TalentPending))
        {
            return;
        }

        float wave = 0.5f + (0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * Mathf.Tau * 0.8f));
        float v = 0.85f + (0.35f * wave);
        Color tint = (Colors.White * v) with { A = 1f };
        if (_pulse)
        {
            TradeButton.SelfModulate = tint;
        }

        if (TalentPending)
        {
            HeroButton.SelfModulate = tint;
        }
    }

    // The gold style of a button that calls the player; the plain icon button otherwise.
    private static void SetVariation(Button button, bool calling)
    {
        string variation = calling ? UiTheme.CaravanButton : UiTheme.IconButton;
        if (button.ThemeTypeVariation != variation)
        {
            button.ThemeTypeVariation = variation;
        }
    }

    // One icon button with its key in the corner; the key is the one in brackets at the end of the tooltip text.
    private KitButton Add(string id, string window, string tipKey, Action pressed)
    {
        var button = new KitButton(id, ButtonKind.Icon, string.Empty, IconTextures.Window(window)) { TooltipText = tipKey };
        Match key = _keyOf.Match(Tr(tipKey));
        button.SetKey(key.Success ? key.Groups[1].Value : null);
        button.Pressed += pressed;
        AddChild(button);
        return button;
    }

    // A badge in the bottom right corner of a button (a timer, a «!»).
    private static Badge CornerBadge(Button button, BadgeKind kind)
    {
        var badge = new Badge("State", kind) { Visible = false };
        button.AddChild(badge);

        // Laid by hand: the badge sits on the button's bottom right corner whatever the size of either.
        void Place() => badge.Position = button.Size - badge.Size;
        button.Resized += Place;
        badge.Resized += Place;
        badge.VisibilityChanged += Place;
        return badge;
    }

    [GeneratedRegex(@"\(([^()\s])\)\s*$")]
    private static partial Regex KeyPattern();
}
