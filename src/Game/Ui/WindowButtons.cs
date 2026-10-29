using Godot;

namespace Game.Ui;

/// <summary>
/// The tool row under the resource bar in the top right corner: build menu (B), residents (J), storage (K), factions (O), trade (T),
/// map (M) and command mode (Tab), each with its key on the button. The buttons only raise events; the owner opens the panels.
/// </summary>
public partial class WindowButtons : HBoxContainer
{
    /// <summary>Distance from the top of the screen (under the resource bar).</summary>
    public const int Top = 72;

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

    /// <summary>The "Command mode" button was pressed.</summary>
    public event Action? CommandRequested;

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

    /// <summary>The "Command mode" button.</summary>
    public Button CommandButton { get; private set; } = null!;

    private bool _pulse;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetProcess(false);
        SetAnchorsPreset(LayoutPreset.TopRight);
        OffsetLeft = -UiTheme.SpaceL;
        OffsetRight = -UiTheme.SpaceL;
        OffsetTop = Top;
        OffsetBottom = Top;
        GrowHorizontal = GrowDirection.Begin;
        AddThemeConstantOverride("separation", 6);
        BuildButton = Add("ui.window.build_button", () => BuildRequested?.Invoke(), UiTheme.AccentButton);
        ResidentsButton = Add("ui.window.residents_button", () => ResidentsRequested?.Invoke());
        StorageButton = Add("ui.window.storage_button", () => StorageRequested?.Invoke());
        FactionsButton = Add("ui.window.factions_button", () => FactionsRequested?.Invoke());
        TradeButton = Add("ui.window.trade_button", () => TradeRequested?.Invoke());
        MapButton = Add("ui.window.map_button", () => MapRequested?.Invoke());
        CommandButton = Add("ui.window.command_button", () => CommandRequested?.Invoke());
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
        SetProcess(here);
        if (!here)
        {
            TradeButton.SelfModulate = Colors.White;
        }
    }

    /// <summary>True while the trade button pulses (a caravan stands or the hero is at a market).</summary>
    public bool Pulsing => _pulse;

    public override void _Process(double delta)
    {
        if (!_pulse || TradeButton is null)
        {
            return;
        }

        float wave = 0.5f + (0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * Mathf.Tau * 0.8f));
        float v = 0.85f + (0.35f * wave);
        TradeButton.SelfModulate = new Color(v, v, v, 1f);
    }

    /// <summary>Marks the command mode button as on (accent) or off.</summary>
    public void SetCommandActive(bool on) => CommandButton.ThemeTypeVariation = on ? UiTheme.AccentButton : string.Empty;

    private Button Add(string key, Action pressed, string? variation = null)
    {
        Button button = UiKit.Button(key, pressed);
        button.CustomMinimumSize = new Vector2(0, 38);
        if (variation is not null)
        {
            button.ThemeTypeVariation = variation;
        }

        AddChild(button);
        return button;
    }
}
