using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The settlement's stock limits "hold N" (wave 1b, ECO-003, CTRL-006; replaces the gathering toggles of P-77): one row per
/// limit of <see cref="LaborBalanceDef.StockLimits"/> — the name, the stock against the hold ("150 / 200"), "−" and "+" by the
/// limit's step, and "∞" for no limit. A reached limit is amber and says that its people rest or do hands work. Each press sends
/// <see cref="SetStockLimitCommand"/>; a hold just sent is shown until Core has it, at most a few seconds (e.g. on pause). Shown
/// in the Storage window (K) and in a storage's inspector panel. The control only shows Core state and sends commands.
/// </summary>
public partial class StockLimitList : VBoxContainer
{
    private const ulong PendingMsec = 3000;

    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, (int Hold, ulong Until)> _pending = new(StringComparer.Ordinal);
    private Func<SimulationHost?> _host = () => null;
    private ContentCatalog? _content;
    private GridContainer _grid = null!;

    /// <summary>The limit ids of the rows, in data order (for the smoke test).</summary>
    public IReadOnlyList<string> Limits => _rows.Select(r => r.Id).ToArray();

    /// <summary>The hold label of row <paramref name="index"/> (for the smoke test).</summary>
    public string HoldText(int index) => _rows[index].Hold.Text;

    /// <summary>Presses "+" (<paramref name="up"/>) or "−" of row <paramref name="index"/> (for the smoke test).</summary>
    public void Press(int index, bool up) => (up ? _rows[index].Plus : _rows[index].Minus).EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Creates the list; <paramref name="host"/> gives the host the holds are sent through.</summary>
    public static StockLimitList Create(Func<SimulationHost?> host)
    {
        var list = new StockLimitList { MouseFilter = MouseFilterEnum.Ignore };
        list._host = host;
        list.AddThemeConstantOverride("separation", 2);
        Label title = UiTheme.Label("ui.storage.limits", UiTheme.Muted);
        title.TooltipText = "ui.storage.limits.tooltip";
        title.MouseFilter = MouseFilterEnum.Pass;
        list.AddChild(title);
        list._grid = new GridContainer { Columns = 6, MouseFilter = MouseFilterEnum.Ignore };
        list._grid.AddThemeConstantOverride("h_separation", 6);
        list._grid.AddThemeConstantOverride("v_separation", 2);
        list.AddChild(list._grid);
        return list;
    }

    /// <summary>Shows the limits of <paramref name="sim"/>; the rows are made again when the content changes.</summary>
    public void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is null)
        {
            return;
        }

        if (!ReferenceEquals(_content, sim.Content))
        {
            Rebuild(sim.Content);
        }

        IReadOnlyList<StockLimitView> views = StockLimits.Capture(sim);
        for (int i = 0; i < _rows.Count && i < views.Count; i++)
        {
            StockLimitView view = views[i];
            int hold = EffectiveHold(view);
            Row row = _rows[i];
            row.Hold.Text = hold < 0 ? "∞" : hold == 0 ? Tr("ui.storage.limit.none") : view.Def.IsFoodDays
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.storage.limit.days"), hold)
                : hold.ToString(CultureInfo.InvariantCulture);
            row.Stock.Text = view.Def.IsFoodDays
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.storage.limit.food_stock"), view.Stored, view.Target < 0 ? "∞" : view.Target.ToString(CultureInfo.InvariantCulture))
                : view.Target < 0 ? view.Stored.ToString(CultureInfo.InvariantCulture)
                : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", view.Stored, view.Target);
            Color color = view.Reached ? UiTheme.Warn : UiTheme.Ink;
            row.Stock.AddThemeColorOverride("font_color", color);
            row.Name.AddThemeColorOverride("font_color", hold == 0 ? UiTheme.Mute : color);
            row.Stock.TooltipText = view.Reached ? Tr("ui.storage.limit.reached") : Tr("ui.storage.limit.gathering");
            row.Infinite.SetPressedNoSignal(hold < 0);
            row.Minus.Disabled = hold == 0;
            row.Plus.Disabled = hold >= view.Def.Max;
        }
    }

    private void Rebuild(ContentCatalog content)
    {
        foreach (Node child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        _rows.Clear();
        _pending.Clear();
        _content = content;
        for (int i = 0; i < content.Labor.StockLimits.Count; i++)
        {
            StockLimitDef def = content.Labor.StockLimits[i];
            int index = i;
            Label name = UiTheme.Label("ui.storage.limit." + def.Id);
            name.CustomMinimumSize = new Vector2(150, 0);
            Label stock = UiTheme.Label(string.Empty, UiTheme.Muted);
            stock.CustomMinimumSize = new Vector2(140, 0);
            stock.MouseFilter = MouseFilterEnum.Pass;
            Button minus = SmallButton("−", "ui.storage.limit.minus", () => Step(index, -1));
            Label hold = UiTheme.Label(string.Empty, null, HorizontalAlignment.Center);
            hold.CustomMinimumSize = new Vector2(90, 0);
            Button plus = SmallButton("+", "ui.storage.limit.plus", () => Step(index, +1));
            var infinite = new CheckBox { Text = "∞", FocusMode = FocusModeEnum.None, TooltipText = "ui.storage.limit.infinite" };
            infinite.Pressed += () => ToggleInfinite(index);
            foreach (Control control in new Control[] { name, stock, minus, hold, plus, infinite })
            {
                _grid.AddChild(control);
            }

            _rows.Add(new Row(def.Id, name, stock, minus, hold, plus, infinite));
        }
    }

    private static Button SmallButton(string text, string tooltip, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(36, 32), FocusMode = FocusModeEnum.None, TooltipText = tooltip };
        button.Pressed += pressed;
        return button;
    }

    // Core's hold, or the one just sent until Core shows it (or the time is up).
    private int EffectiveHold(StockLimitView view)
    {
        if (_pending.TryGetValue(view.Def.Id, out (int Hold, ulong Until) pending))
        {
            if (pending.Hold == view.Hold || Time.GetTicksMsec() >= pending.Until)
            {
                _pending.Remove(view.Def.Id);
            }
            else
            {
                return pending.Hold;
            }
        }

        return view.Hold;
    }

    // "−"/"+": one step down or up (from "no limit" the steps start at the data's default hold).
    private void Step(int index, int direction)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        StockLimitView view = StockLimits.Capture(host.Simulation)[index];
        int hold = EffectiveHold(view);
        int start = hold < 0 ? Math.Max(view.Def.Hold, view.Def.Step) : hold;
        int next = hold < 0 ? start : Math.Clamp(start + (direction * view.Def.Step), 0, view.Def.Max);
        Send(host, view.Def.Id, next);
    }

    // "∞": no limit, or back to the data's default hold.
    private void ToggleInfinite(int index)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        StockLimitView view = StockLimits.Capture(host.Simulation)[index];
        Send(host, view.Def.Id, EffectiveHold(view) < 0 ? Math.Max(view.Def.Hold, view.Def.Step) : LaborBalanceDef.Unlimited);
    }

    private void Send(SimulationHost host, string limit, int hold)
    {
        host.Send(new SetStockLimitCommand(limit, hold));
        _pending[limit] = (hold, Time.GetTicksMsec() + PendingMsec);
        Update(host.Simulation);
    }

    private sealed record Row(string Id, Label Name, Label Stock, Button Minus, Label Hold, Button Plus, CheckBox Infinite);
}
