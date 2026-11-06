using System.Globalization;
using Core.Content;
using Core.Economy;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "hold N" control of one stock limit (<see cref="StockLimitList"/>, iteration 2, B3): a <see cref="Stepper"/> by the
/// limit's step (days for a food limit), "∞" for no limit, and a <see cref="StatusLine"/> that names what stands while the
/// stock is at the hold ("рубка стоит"). It only shows a view and raises <see cref="HoldChosen"/>; the list sends the command.
/// </summary>
public partial class StockHoldCell : HBoxContainer
{
    private readonly StockLimitDef _def;
    private readonly CheckBox _infinite;
    private readonly Label _unit;
    private readonly StatusLine _status;
    private bool _noLimit;

    /// <summary>The control of <paramref name="def"/>.</summary>
    public StockHoldCell(StockLimitDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        _def = def;
        KitIds.Set(this, "Cell_" + def.Id);
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Ignore;
        Stepper = new Stepper("Hold_" + def.Id, 0, def.Max, def.Step);
        Stepper.ValueChanged += value => HoldChosen?.Invoke((int)value);
        _unit = UiTheme.Label(def.IsFoodDays ? "ui.storage.limit.unit_days" : string.Empty, UiTheme.Muted);
        _unit.Name = "Unit";
        _infinite = new CheckBox { Name = "Infinite", Text = "∞", FocusMode = FocusModeEnum.None, TooltipText = "ui.storage.limit.infinite" };
        _infinite.Pressed += () => HoldChosen?.Invoke(_noLimit ? DefaultHold : LaborBalanceDef.Unlimited);
        _status = new StatusLine("Stops_" + def.Id) { Visible = false, CustomMinimumSize = new Vector2((Tok.IconXl * 2) + Tok.IconM, 0) };
        AddChild(Stepper);
        AddChild(_unit);
        AddChild(_infinite);
        AddChild(_status);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public StockHoldCell()
        : this(new StockLimitDef("none", [], StockLimitDef.ItemsUnit, 0, 1, 1))
    {
    }

    /// <summary>Raised with the hold the player chose (-1 no limit, else 0 up to the limit's maximum).</summary>
    public event Action<int>? HoldChosen;

    /// <summary>The stepper of the hold.</summary>
    public Stepper Stepper { get; }

    /// <summary>The line that says what stands at the hold (visible only then).</summary>
    public StatusLine Stops => _status;

    /// <summary>"∞" without a limit, else the hold as a number.</summary>
    public string HoldText => _noLimit ? "∞" : Stepper.Value.ToString(CultureInfo.InvariantCulture);

    // The hold "∞" turns back into (the data's default, at least one step).
    private int DefaultHold => Math.Max(_def.Hold, _def.Step);

    /// <summary>Shows <paramref name="view"/> with <paramref name="hold"/> (the one just sent while Core has not caught up).</summary>
    public void Show(StockLimitView view, int hold)
    {
        _noLimit = hold < 0;
        _infinite.SetPressedNoSignal(_noLimit);
        if (!IsTyping())
        {
            Stepper.SetValueNoSignal(_noLimit ? DefaultHold : hold);
        }

        Stepper.Modulate = _noLimit ? UiTheme.LockedTint : Colors.White;
        bool reached = view.Reached && !_noLimit;
        _status.Visible = reached;
        if (reached)
        {
            _status.Set(StatusKind.Warn, Tr("ui.storage.limit.stops." + _def.Id));
            _status.TooltipText = Tr("ui.storage.limit.reached");
        }
    }

    // True while the player types a number into the stepper's field (the refresh must not overwrite it).
    private bool IsTyping() => GetViewport()?.GuiGetFocusOwner() is { } owner && Stepper.IsAncestorOf(owner);
}
