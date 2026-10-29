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

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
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

    /// <summary>Marks the trade button (accent) while a caravan stands at the storage.</summary>
    public void SetCaravanHere(bool here)
    {
        string variation = here ? UiTheme.AccentButton : string.Empty;
        if (TradeButton is not null && TradeButton.ThemeTypeVariation != variation)
        {
            TradeButton.ThemeTypeVariation = variation;
        }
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
