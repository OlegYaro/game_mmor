using Godot;

namespace Game.Ui;

/// <summary>
/// The window buttons on the right of the <see cref="TopBar"/>: build menu (B), residents (J), storage (K), factions (O), trade
/// (T) and map (M), each with its key on the button, in a grid of <see cref="Columns"/> columns (two rows), so the right part of
/// the bar stays narrow and the resource strip in the middle has room (30.10.2026, docs/research/resource-bar.md variant A;
/// the command mode button is gone since 30.10.2026: fighters are selected and ordered without a mode). The buttons only raise
/// events; the owner opens the panels.
/// </summary>
public partial class WindowButtons : GridContainer
{
    /// <summary>Buttons per row (wave 5a: seven buttons, the chief's among them, in two rows).</summary>
    public const int ButtonColumns = 4;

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

    /// <summary>The "Chief" button (wave 5a): it glows while a talent waits to be chosen.</summary>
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

    private bool _pulse;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetProcess(false);
        Columns = ButtonColumns;
        AddThemeConstantOverride("h_separation", 6);
        AddThemeConstantOverride("v_separation", 6);
        BuildButton = Add("ui.window.build_button", () => BuildRequested?.Invoke(), UiTheme.AccentButton);
        ResidentsButton = Add("ui.window.residents_button", () => ResidentsRequested?.Invoke());
        StorageButton = Add("ui.window.storage_button", () => StorageRequested?.Invoke());
        FactionsButton = Add("ui.window.factions_button", () => FactionsRequested?.Invoke());
        TradeButton = Add("ui.window.trade_button", () => TradeRequested?.Invoke());
        MapButton = Add("ui.window.map_button", () => MapRequested?.Invoke());
        HeroButton = Add("ui.window.hero_button", () => HeroRequested?.Invoke());
    }

    /// <summary>
    /// Wave 5a: marks the chief's button while a talent waits to be chosen (the gold style, «Вождь: талант!», the same soft pulse as
    /// the caravan's) and names the chief's level on it otherwise.
    /// </summary>
    public void SetChief(int level, bool talentPending)
    {
        if (HeroButton is null)
        {
            return;
        }

        string text = talentPending
            ? Tr("ui.window.hero_talent")
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.window.hero_level"), level);
        if (!string.Equals(HeroButton.Text, text, StringComparison.Ordinal))
        {
            HeroButton.Text = text;
        }

        string variation = talentPending ? UiTheme.CaravanButton : string.Empty;
        if (HeroButton.ThemeTypeVariation != variation)
        {
            HeroButton.ThemeTypeVariation = variation;
        }

        TalentPending = talentPending;
        SetProcess(_pulse || talentPending);
        if (!talentPending)
        {
            HeroButton.SelfModulate = Colors.White;
        }
    }

    /// <summary>
    /// Marks the trade button while somebody trades: its own gold style and a soft pulse of brightness. With
    /// <paramref name="hoursLeft"/> of at least 0 the button also says how long the caravan stays ("Caravan: 11 h").
    /// </summary>
    public void SetCaravanHere(bool here, int hoursLeft = -1)
    {
        if (TradeButton is null)
        {
            return;
        }

        string variation = here ? UiTheme.CaravanButton : string.Empty;
        if (TradeButton.ThemeTypeVariation != variation)
        {
            TradeButton.ThemeTypeVariation = variation;
        }

        string text = here && hoursLeft >= 0
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.window.trade_here"), hoursLeft)
            : Tr("ui.window.trade_button");
        if (!string.Equals(TradeButton.Text, text, StringComparison.Ordinal))
        {
            TradeButton.Text = text;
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
        if (_pulse)
        {
            TradeButton.SelfModulate = new Color(v, v, v, 1f);
        }

        if (TalentPending)
        {
            HeroButton.SelfModulate = new Color(v, v, v, 1f);
        }
    }

    private Button Add(string key, Action pressed, string? variation = null)
    {
        Button button = UiKit.Button(key, pressed);
        button.CustomMinimumSize = new Vector2(0, UiTheme.SlotHeight);
        if (variation is not null)
        {
            button.ThemeTypeVariation = variation;
        }

        AddChild(button);
        return button;
    }
}
