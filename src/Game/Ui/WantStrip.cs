using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The tab «Ремёсла» of the Residents window (iteration 2, В9, 04_ui_design.md §B5; wave 1b, ECO-001, CTRL-001): one card of the
/// Kit per trade of <see cref="LaborBalanceDef.Wants"/> — the trade's icon and name, «3 / хочу 3» («(авто)» while it follows the
/// trade's automatic rule), a <see cref="Stepper"/> for the want, the flag «Авто» (on: the want follows the village; off: the
/// number the stepper shows stays) and the trade's stock limit under it («food 40 of 60», amber when reached: its people rest or
/// do hands work). Lowering the want under the people the trade has shows how many go back to the laborers, before the player
/// has let go of the button. Under the cards the laborers' pool. A change sends <see cref="SetWantCommand"/>; a want just sent is
/// shown until Core has it, at most a few seconds. The control only shows Core state and sends commands.
/// </summary>
public partial class WantStrip : VBoxContainer
{
    private const ulong PendingMsec = 3000;

    private readonly List<Card> _cards = [];
    private readonly Dictionary<string, (int Want, ulong Until)> _pending = new(StringComparer.Ordinal);
    private Func<SimulationHost?> _host = () => null;
    private ContentCatalog? _content;
    private VBoxContainer _flow = null!;
    private Label _pool = null!;

    /// <summary>The trades of the cards, in data order (for the smoke test).</summary>
    public IReadOnlyList<string> Trades => _cards.Select(c => c.Profession).ToArray();

    /// <summary>The «have / want» text of card <paramref name="index"/> (for the smoke test).</summary>
    public string CountText(int index) => _cards[index].Count.Text;

    /// <summary>The line that says how many go back to the laborers when the want of card <paramref name="index"/> is lowered (empty when none).</summary>
    public string ReleaseText(int index) => _cards[index].Release.Text;

    /// <summary>The laborers' line (for the smoke test).</summary>
    public string PoolText => _pool.Text;

    /// <summary>Presses «+» (<paramref name="up"/>) or «−» of card <paramref name="index"/> (for the smoke test).</summary>
    public void Press(int index, bool up) => _cards[index].Step.Press(up);

    /// <summary>Presses the flag «Авто» of card <paramref name="index"/> (for the smoke test).</summary>
    public void PressAuto(int index) => _cards[index].Auto.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Creates the strip; <paramref name="host"/> gives the host the wants are sent through.</summary>
    public static WantStrip Create(Func<SimulationHost?> host)
    {
        var strip = new WantStrip { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        strip._host = host;
        strip._flow = new VBoxContainer { Name = "Cards", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        strip.AddChild(strip._flow);
        strip._pool = UiTheme.Label(string.Empty);
        strip._pool.Name = "Pool";
        strip._pool.TooltipText = "ui.residents.want.pool.tooltip";
        strip._pool.MouseFilter = MouseFilterEnum.Pass;
        strip.AddChild(strip._pool);
        return strip;
    }

    /// <summary>Shows the wants of <paramref name="sim"/>; the cards are made again when the content changes.</summary>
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
        for (int i = 0; i < _cards.Count && i < views.Count; i++)
        {
            WantView view = views[i];
            int want = EffectiveWant(view);
            Card card = _cards[i];
            WantDef def = sim.Content.Labor.Wants[i];
            bool auto = view.Auto && !_pending.ContainsKey(view.Profession);
            card.Count.Text = string.Format(CultureInfo.InvariantCulture, Tr(auto ? "ui.residents.want.count_auto" : "ui.residents.want.count"), view.Have, want);
            card.Count.TooltipText = view.Auto ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.auto.tooltip"), def.PerResidents) : string.Empty;
            card.Count.ThemeTypeVariation = view.Have < want ? UiTheme.WarnText : UiTheme.Strong;
            card.Gauge.Set(view.Have, Math.Max(1, Math.Max(want, view.Have)));
            BarKind gauge = view.Have < want ? BarKind.Warn : BarKind.Good;
            if (card.Gauge.Kind != gauge)
            {
                card.Gauge.Kind = gauge;
            }
            if (!card.Step.IsEditing)
            {
                card.Step.SetValueNoSignal(want);
            }

            card.Auto.Visible = def.PerResidents > 0;
            card.Auto.SetPressedNoSignal(auto);
            card.Release.Text = view.Have > want ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.release"), view.Have - want) : string.Empty;
            if (view.Limit is { } limit)
            {
                card.Stock.Text = limit.Target < 0
                    ? string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.stock_free"), Tr("ui.storage.limit." + limit.Def.Id), limit.Stored)
                    : string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.stock"), Tr("ui.storage.limit." + limit.Def.Id), limit.Stored, limit.Target);
                card.Stock.ThemeTypeVariation = limit.Reached ? UiTheme.WarnText : UiTheme.Muted;
                card.Stock.TooltipText = limit.Reached ? "ui.residents.want.stock_reached" : string.Empty;
            }
            else
            {
                card.Stock.Text = string.Empty;
            }
        }

        int laborers = Wants.CountOf(world, Wants.LaborerId(sim.Content));
        _pool.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.residents.want.pool"), laborers);
    }

    private void Rebuild(ContentCatalog content)
    {
        foreach (Node child in _flow.GetChildren())
        {
            child.QueueFree();
        }

        _cards.Clear();
        _pending.Clear();
        _content = content;
        for (int i = 0; i < content.Labor.Wants.Count; i++)
        {
            string profession = content.Labor.Wants[i].Profession;
            int index = i;

            // A gauge of the hub «Люди» (wave 5): the trade's face, its name and «3 / хочу 3 (авто)», the bar of have against want and the
            // stock line under it; the stepper and «Авто» at the right.
            var panel = new KitPanel("WantCard" + profession, PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
            row.AddChild(new TextureRect
            {
                Name = "Icon",
                Texture = ResidentsWindow.ProfessionIcon(profession),
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            });
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
            Label name = UiTheme.Label("profession." + profession + ".plural", UiTheme.Strong);
            name.Name = "Name";
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(name);
            Label count = UiTheme.Label(string.Empty, UiTheme.Strong);
            count.Name = "Count";
            count.MouseFilter = MouseFilterEnum.Pass;
            head.AddChild(count);
            var gauge = new Bar("WantGauge" + profession, BarKind.Good) { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceXs) };
            var step = new Stepper("WantStep" + profession, 0, content.Labor.MaxWant, 1) { TooltipText = "ui.residents.want.button", SizeFlagsVertical = SizeFlags.ShrinkCenter };
            step.ValueChanged += value => Set(index, (int)value);
            var auto = new KitButton("WantAuto" + profession, ButtonKind.Ghost, "ui.residents.want.auto.toggle")
            {
                ToggleMode = true,
                TooltipText = "ui.residents.want.auto.button",
                Visible = false,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            auto.Pressed += () => ToggleAuto(index);
            Label release = UiTheme.Label(string.Empty, UiTheme.WarnText);
            release.Name = "Release";
            Label stock = UiTheme.Label(string.Empty, UiTheme.Muted);
            stock.Name = "Stock";
            stock.MouseFilter = MouseFilterEnum.Pass;
            column.AddChild(head);
            column.AddChild(gauge);
            column.AddChild(stock);
            column.AddChild(release);
            row.AddChild(column);
            row.AddChild(step);
            row.AddChild(auto);
            panel.AddChild(row);
            _flow.AddChild(panel);
            _cards.Add(new Card(profession, count, step, auto, release, stock, gauge));
        }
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

    // The flag «Авто»: on, the want follows the village again (one per perResidents residents); off, the number shown stays.
    private void ToggleAuto(int index)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        WantView view = Wants.Capture(host.Simulation)[index];
        if (view.Auto && !_pending.ContainsKey(view.Profession))
        {
            Set(index, view.Want);
            return;
        }

        _pending.Remove(view.Profession);
        host.Send(new SetWantCommand(view.Profession, LaborBalanceDef.AutoWant));
        Update(host.Simulation);
    }

    private void Set(int index, int want)
    {
        if (_host() is not { IsRunning: true } host)
        {
            return;
        }

        WantView view = Wants.Capture(host.Simulation)[index];
        int next = Math.Clamp(want, 0, host.Simulation.Content.Labor.MaxWant);
        host.Send(new SetWantCommand(view.Profession, next));
        _pending[view.Profession] = (next, Time.GetTicksMsec() + PendingMsec);
        Update(host.Simulation);
    }

    private sealed record Card(string Profession, Label Count, Stepper Step, KitButton Auto, Label Release, Label Stock, Bar Gauge);
}
