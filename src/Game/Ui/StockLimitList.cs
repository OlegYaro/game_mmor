using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The settlement's stock limits "hold N" (wave 1b, ECO-003, CTRL-006; iteration 2, B3): one control per limit of
/// <see cref="LaborBalanceDef.StockLimits"/> — a <see cref="Stepper"/> by the limit's step, "∞" for no limit and, when the stock
/// reached the hold, a <see cref="StatusLine"/> that says what stands ("рубка стоит"). Each change sends
/// <see cref="SetStockLimitCommand"/>; a hold just sent is shown until Core has it, at most a few seconds (e.g. on pause).
/// In its list form (the storage's inspector) every limit is a row — the name, the stock against the hold ("150 / 200"), the
/// control; in its table form (the Storage window, <see cref="CreateTable"/>) the list shows nothing itself and hands each
/// limit's control to a row of the stock table (<see cref="CellOf"/>). The control only shows Core state and sends commands.
/// </summary>
public partial class StockLimitList : VBoxContainer
{
    private const ulong PendingMsec = 3000;

    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, (int Hold, ulong Until)> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (bool On, ulong Until)> _pinPending = new(StringComparer.Ordinal);
    private Func<SimulationHost?> _host = () => null;
    private ContentCatalog? _content;
    private GridContainer? _grid;

    /// <summary>The limit ids of the rows, in data order (for the smoke test).</summary>
    public IReadOnlyList<string> Limits => _rows.Select(r => r.Id).ToArray();

    /// <summary>The hold shown for row <paramref name="index"/>: "∞" without a limit, else the number (for the smoke test).</summary>
    public string HoldText(int index) => _rows[index].Cell.HoldText;

    /// <summary>Presses "+" (<paramref name="up"/>) or "−" of row <paramref name="index"/> (for the smoke test).</summary>
    public void Press(int index, bool up) => _rows[index].Cell.Stepper.Press(up);

    /// <summary>The control of limit <paramref name="index"/>; the table form lets a row of the stock table adopt it.</summary>
    public StockHoldCell CellOf(int index) => _rows[index].Cell;

    /// <summary>Presses the pin of row <paramref name="index"/> (for the smoke test).</summary>
    public void PressPin(int index) => SendPin(index);

    /// <summary>Creates the list form; <paramref name="host"/> gives the host the holds are sent through.</summary>
    public static StockLimitList Create(Func<SimulationHost?> host)
    {
        var list = new StockLimitList { MouseFilter = MouseFilterEnum.Ignore };
        list._host = host;
        list.ThemeTypeVariation = UiTheme.TightColumn;
        Label title = UiTheme.Label("ui.storage.limits", UiTheme.Muted);
        title.TooltipText = "ui.storage.limits.tooltip";
        title.MouseFilter = MouseFilterEnum.Pass;
        list.AddChild(title);
        list._grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
        list.AddChild(list._grid);
        return list;
    }

    /// <summary>Creates the table form: no rows of its own, the controls are taken with <see cref="CellOf"/>.</summary>
    public static StockLimitList CreateTable(Func<SimulationHost?> host)
    {
        var list = new StockLimitList { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        list._host = host;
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
        bool steward = StewardRules.IsActive(sim);
        for (int i = 0; i < _rows.Count && i < views.Count; i++)
        {
            StockLimitView view = views[i];
            int hold = EffectiveHold(view);
            Row row = _rows[i];
            row.Cell.Show(view, hold);
            row.Cell.ShowPin(EffectivePin(view.Def.Id, sim.World!.IsPinned(i)), steward);
            if (row.Stock is { } stock)
            {
                stock.Text = view.Def.IsFoodDays
                    ? string.Format(CultureInfo.InvariantCulture, Tr("ui.storage.limit.food_stock"), view.Stored, view.Target < 0 ? "∞" : view.Target.ToString(CultureInfo.InvariantCulture))
                    : view.Target < 0 ? view.Stored.ToString(CultureInfo.InvariantCulture)
                    : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", view.Stored, view.Target);
                stock.ThemeTypeVariation = view.Reached ? UiTheme.WarnText : UiTheme.Muted;
            }

            if (row.Name is { } name)
            {
                name.ThemeTypeVariation = hold == 0 ? UiTheme.Muted : string.Empty;
            }
        }
    }

    private void Rebuild(ContentCatalog content)
    {
        if (_grid is not null)
        {
            foreach (Node child in _grid.GetChildren())
            {
                child.QueueFree();
            }
        }

        foreach (Row old in _rows)
        {
            if (old.Cell.GetParent() is { } parent)
            {
                parent.RemoveChild(old.Cell);
            }

            old.Cell.QueueFree();
        }

        _rows.Clear();
        _pending.Clear();
        _content = content;
        for (int i = 0; i < content.Labor.StockLimits.Count; i++)
        {
            StockLimitDef def = content.Labor.StockLimits[i];
            int index = i;
            var cell = new StockHoldCell(def);
            cell.HoldChosen += hold => Send(index, hold);
            cell.PinPressed += () => SendPin(index);
            Label? name = null;
            Label? stock = null;
            if (_grid is not null)
            {
                name = UiTheme.Label("ui.storage.limit." + def.Id);
                name.CustomMinimumSize = new Vector2(Tok.IconXl * 2, 0);
                stock = UiTheme.Label(string.Empty, UiTheme.Muted);
                stock.CustomMinimumSize = new Vector2(Tok.IconXl * 2, 0);
                stock.MouseFilter = MouseFilterEnum.Pass;
                _grid.AddChild(name);
                _grid.AddChild(stock);
                _grid.AddChild(cell);
            }

            _rows.Add(new Row(def.Id, name, stock, cell));
        }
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

    private void Send(int index, int hold)
    {
        if (_host() is not { IsRunning: true } host || index >= _rows.Count)
        {
            return;
        }

        string limit = _rows[index].Id;
        host.Send(new SetStockLimitCommand(limit, hold));
        _pending[limit] = (hold, Time.GetTicksMsec() + PendingMsec);
        _pinPending[limit] = (true, Time.GetTicksMsec() + PendingMsec); // step 3a, wave 3а.6: a hold set by hand pins itself in Core
        Update(host.Simulation);
    }

    // Step 3a, wave 3а.6 (UX-09): the pin pressed — pins a free limit, gives a pinned one back to the steward.
    private void SendPin(int index)
    {
        if (_host() is not { IsRunning: true } host || index >= _rows.Count)
        {
            return;
        }

        string limit = _rows[index].Id;
        PinCommand command = StewardText.Toggle(host.Simulation, limit) with { On = !EffectivePin(limit, StewardText.IsPinned(host.Simulation, limit)) };
        host.Send(command);
        _pinPending[limit] = (command.On, Time.GetTicksMsec() + PendingMsec);
        Update(host.Simulation);
    }

    // Core's pin, or the one just sent until Core shows it (or the time is up).
    private bool EffectivePin(string limit, bool pinned)
    {
        if (_pinPending.TryGetValue(limit, out (bool On, ulong Until) pending))
        {
            if (pending.On == pinned || Time.GetTicksMsec() >= pending.Until)
            {
                _pinPending.Remove(limit);
            }
            else
            {
                return pending.On;
            }
        }

        return pinned;
    }

    private sealed record Row(string Id, Label? Name, Label? Stock, StockHoldCell Cell);
}
