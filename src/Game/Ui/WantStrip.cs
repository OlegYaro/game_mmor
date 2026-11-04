using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "want N" strip of the Residents window (wave 1b, ECO-001, CTRL-001): one box per trade of <see cref="LaborBalanceDef.Wants"/>
/// — "Farmers 2 / want 3" with "−" and "+" ("want 3 (auto)" while it follows the trade's automatic rule, "A" to go back to it),
/// and the trade's stock limit under it ("food 40 of 60", amber when reached: its people
/// rest or do hands work) — then the laborers' pool ("Laborers: 4 — build, unload, help on the fields"). A press sends
/// <see cref="SetWantCommand"/>; a want just sent is shown until Core has it, at most a few seconds. The control only shows Core
/// state and sends commands.
/// </summary>
public partial class WantStrip : HFlowContainer
{
    private const ulong PendingMsec = 3000;

    private readonly List<Box> _boxes = [];
    private readonly Dictionary<string, (int Want, ulong Until)> _pending = new(StringComparer.Ordinal);
    private Func<SimulationHost?> _host = () => null;
    private ContentCatalog? _content;
    private Label _pool = null!;

    /// <summary>The trades of the boxes, in data order (for the smoke test).</summary>
    public IReadOnlyList<string> Trades => _boxes.Select(b => b.Profession).ToArray();

    /// <summary>The "have / want" text of box <paramref name="index"/> (for the smoke test).</summary>
    public string CountText(int index) => _boxes[index].Count.Text;

    /// <summary>The laborers' line (for the smoke test).</summary>
    public string PoolText => _pool.Text;

    /// <summary>Presses "+" (<paramref name="up"/>) or "−" of box <paramref name="index"/> (for the smoke test).</summary>
    public void Press(int index, bool up) => (up ? _boxes[index].Plus : _boxes[index].Minus).EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Creates the strip; <paramref name="host"/> gives the host the wants are sent through.</summary>
    public static WantStrip Create(Func<SimulationHost?> host)
    {
        var strip = new WantStrip { MouseFilter = MouseFilterEnum.Ignore };
        strip._host = host;
        strip.AddThemeConstantOverride("h_separation", 14);
        strip.AddThemeConstantOverride("v_separation", 4);
        return strip;
    }

    /// <summary>Shows the wants of <paramref name="sim"/>; the boxes are made again when the content changes.</summary>
    public void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(_content, sim.Content))
        {
            Rebuild(sim.Content);
        }

        IReadOnlyList<WantView> views = Wants.Capture(sim);
        for (int i = 0; i < _boxes.Count && i < views.Count; i++)
        {
            WantView view = views[i];
            int want = EffectiveWant(view);
            Box box = _boxes[i];
            WantDef def = sim.Content.Labor.Wants[i];
            box.Count.Text = view.Auto && !_pending.ContainsKey(view.Profession)
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.count_auto"), view.Have, want)
                : string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.count"), view.Have, want);
            box.Count.TooltipText = view.Auto ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.auto.tooltip"), def.PerResidents) : string.Empty;
            box.Auto.Visible = def.PerResidents > 0 && !view.Auto;
            box.Count.AddThemeColorOverride("font_color", view.Have < want ? UiTheme.Warn : UiTheme.Ink);
            box.Minus.Disabled = want == 0;
            box.Plus.Disabled = want >= sim.Content.Labor.MaxWant;
            if (view.Limit is { } limit)
            {
                box.Stock.Text = limit.Target < 0
                    ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.stock_free"), Tr("ui.storage.limit." + limit.Def.Id), limit.Stored)
                    : string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.stock"), Tr("ui.storage.limit." + limit.Def.Id), limit.Stored, limit.Target);
                box.Stock.AddThemeColorOverride("font_color", limit.Reached ? UiTheme.Warn : UiTheme.Mute);
                box.Stock.TooltipText = limit.Reached ? "ui.residents.want.stock_reached" : string.Empty;
            }
            else
            {
                box.Stock.Text = string.Empty;
            }
        }

        int laborers = Wants.CountOf(world, Wants.LaborerId(sim.Content));
        _pool.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.pool"), laborers);
    }

    private void Rebuild(ContentCatalog content)
    {
        foreach (Node child in GetChildren())
        {
            child.QueueFree();
        }

        _boxes.Clear();
        _pending.Clear();
        _content = content;
        Label title = UiTheme.Label("ui.residents.want.title", UiTheme.Muted);
        title.TooltipText = "ui.residents.want.tooltip";
        title.MouseFilter = MouseFilterEnum.Pass;
        title.VerticalAlignment = VerticalAlignment.Center;
        AddChild(title);
        for (int i = 0; i < content.Labor.Wants.Count; i++)
        {
            string profession = content.Labor.Wants[i].Profession;
            int index = i;
            var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Panel2, UiTheme.Line));
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 0);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 4);
            Label name = UiTheme.Label("profession." + profession + ".plural");
            name.CustomMinimumSize = new Vector2(120, 0);
            name.VerticalAlignment = VerticalAlignment.Center;
            Button minus = SmallButton("−", () => Step(index, -1));
            Label count = UiTheme.Label(string.Empty, null, HorizontalAlignment.Center);
            count.CustomMinimumSize = new Vector2(96, 0);
            count.VerticalAlignment = VerticalAlignment.Center;
            Button plus = SmallButton("+", () => Step(index, +1));
            Button auto = SmallButton("A", () => BackToAuto(index));
            auto.TooltipText = "ui.residents.want.auto.button";
            auto.Visible = false;
            count.MouseFilter = MouseFilterEnum.Pass;
            row.AddChild(name);
            row.AddChild(minus);
            row.AddChild(count);
            row.AddChild(plus);
            row.AddChild(auto);
            Label stock = UiTheme.Label(string.Empty, UiTheme.Muted);
            stock.MouseFilter = MouseFilterEnum.Pass;
            column.AddChild(row);
            column.AddChild(stock);
            panel.AddChild(column);
            AddChild(panel);
            _boxes.Add(new Box(profession, count, minus, plus, stock, auto));
        }

        _pool = UiTheme.Label(string.Empty);
        _pool.TooltipText = "ui.residents.want.pool.tooltip";
        _pool.MouseFilter = MouseFilterEnum.Pass;
        _pool.VerticalAlignment = VerticalAlignment.Center;
        AddChild(_pool);
    }

    private static Button SmallButton(string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(34, 30), FocusMode = FocusModeEnum.None, TooltipText = "ui.residents.want.button" };
        button.Pressed += pressed;
        return button;
    }

    // Core's want, or the one just sent until Core shows it (or the time is up).
    private int EffectiveWant(WantView view)
    {
        if (_pending.TryGetValue(view.Profession, out (int Want, ulong Until) pending))
        {
            if (pending.Want == view.Want || Time.GetTicksMsec() >= pending.Until)
            {
                _pending.Remove(view.Profession);
            }
            else
            {
                return pending.Want;
            }
        }

        return view.Want;
    }

    // "A": the trade's want follows its automatic rule again (one per perResidents residents).
    private void BackToAuto(int index)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        WantView view = Wants.Capture(host.Simulation)[index];
        _pending.Remove(view.Profession);
        host.Send(new SetWantCommand(view.Profession, LaborBalanceDef.AutoWant));
    }

    private void Step(int index, int direction)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        WantView view = Wants.Capture(host.Simulation)[index];
        int next = Math.Clamp(EffectiveWant(view) + direction, 0, host.Simulation.Content.Labor.MaxWant);
        host.Send(new SetWantCommand(view.Profession, next));
        _pending[view.Profession] = (next, Time.GetTicksMsec() + PendingMsec);
        Update(host.Simulation);
    }

    private sealed record Box(string Profession, Label Count, Button Minus, Button Plus, Label Stock, Button Auto);
}
