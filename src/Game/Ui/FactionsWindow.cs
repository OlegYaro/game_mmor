using System.Globalization;
using System.Text;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Factions" (O; FR-FAC-05, FR-UI-04): one row per AI faction with the relation as a signed number and as a word
/// (hostile, cold, neutral, friendly, allied; the bands come from the factions balance via <see cref="FactionsView"/>), and,
/// for the chosen faction, the reasons of the relation with their signs (the largest ones, the rest as "other") and its
/// settlements (level and place once explored). The window only shows <see cref="FactionsView"/>; it sends nothing. Wave 1a
/// (ONB-007): for a faction that is not hostile it offers what to do with it — trade and poach (<see cref="TradeRequested"/>
/// opens the trade window) — instead of a march. Wave 6 adds the deeds of the chosen faction under the details: its subjugated camps
/// («Отпустить лагерь»), the captives the player holds («Отпустить», «Выкуп») and its open order («Отдать» / «Показать на карте»); each
/// button sends the Core command of the same name and is greyed out with the Core refusal as its tooltip.
/// </summary>
public partial class FactionsWindow : ToggleWindow
{
    // The side of the races that never trade (data/races: "good" or "evil").
    private const string EvilSide = "evil";

    private readonly List<FactionRow> _rows = [];
    private readonly StringBuilder _text = new();
    private VBoxContainer _list = null!;
    private Control _actions = null!;
    private Label _actionsHint = null!;
    private Label _details = null!;
    private VBoxContainer _deeds = null!;
    private readonly List<Button> _deedButtons = [];
    private readonly List<Label> _deedLabels = [];
    private string _deedsShown = string.Empty;
    private Label _empty = null!;
    private string _detailsShown = string.Empty;
    private bool _languageDirty = true;
    private int _selected = -1;

    /// <summary>
    /// Raised by the actions of a faction that is not hostile (wave 1a, ONB-007): true asks for the trade window's "Specialists"
    /// tab (poaching), false for its goods. The owner opens the trade window.
    /// </summary>
    public event Action<bool>? TradeRequested;

    /// <summary>True while the actions of a friendly faction (trade, poach) are shown.</summary>
    public bool ShowsFriendlyActions => _actions.Visible;

    /// <summary>
    /// Raised by «Показать на карте» of a lair order (wave 6): the tile column and row to centre the camera on. The owner centres the camera.
    /// </summary>
    public event Action<int, int>? ShowOnMapRequested;

    /// <summary>The buttons of the deeds now shown (wave 6; named <c>release_camp_&lt;id&gt;</c>, <c>captive_release_&lt;id&gt;</c>, <c>captive_ransom_&lt;id&gt;</c>, <c>order_deliver_&lt;race&gt;</c>, <c>order_show_&lt;race&gt;</c>).</summary>
    public IReadOnlyList<Button> DeedButtons => _deedButtons;

    /// <summary>The text of the deeds block (the lines above the buttons), for the smoke test.</summary>
    public string DeedsText => string.Join('\n', _deedLabels.Select(l => l.Text));

    /// <summary>Number of faction rows shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The faction whose details are shown, or -1.</summary>
    public int Selected => _selected;

    /// <summary>The text of the details block (reasons and settlements of the chosen faction).</summary>
    public string DetailsText => _details.Text;

    /// <summary>The text of row <paramref name="index"/>.</summary>
    public string RowText(int index) => _rows[index].Button.Text;

    protected override string TitleKey => "ui.factions.title";

    protected override Key ToggleKey => Key.O;

    protected override Vector2 WindowSize => new(900, 640);

    /// <summary>Chooses the faction whose reasons and settlements are shown.</summary>
    public void Select(int faction)
    {
        _selected = faction;
        if (IsOpen)
        {
            Refresh();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    protected override void BuildContent(VBoxContainer column)
    {
        _list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _list.AddThemeConstantOverride("separation", 2);
        column.AddChild(_list);
        _empty = UiKit.Label("ui.factions.empty");
        column.AddChild(_empty);
        column.AddChild(new HSeparator());

        // Wave 1a (ONB-007): what to do with a faction that is not hostile — trade and poach, not march on it.
        var actions = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        actions.AddThemeConstantOverride("separation", 4);
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        buttons.AddChild(UiKit.Button("ui.factions.action.trade", () => TradeRequested?.Invoke(false)));
        buttons.AddChild(UiKit.Button("ui.factions.action.poach", () => TradeRequested?.Invoke(true)));
        actions.AddChild(buttons);
        _actionsHint = UiKit.Label("ui.factions.action.hint");
        _actionsHint.ThemeTypeVariation = UiTheme.Muted;
        _actionsHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        actions.AddChild(_actionsHint);
        _actions = actions;
        column.AddChild(actions);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _details = UiKit.Label(string.Empty, 18);
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _details.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // The deeds (a camp to release, captives, an order) come first: they are what the player acts on; the long reasons list follows.
        _deeds = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _deeds.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        body.AddChild(_deeds);
        body.AddChild(_details);
        scroll.AddChild(body);
        column.AddChild(scroll);
    }

    protected override void OnBound()
    {
        foreach (FactionRow row in _rows)
        {
            row.Button.QueueFree();
        }

        _rows.Clear();
        ShownRows = 0;
        _selected = -1;
        _detailsShown = string.Empty;
        _deedsShown = string.Empty;
        _languageDirty = true;
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        IReadOnlyList<FactionView> view = FactionsView.Build(sim);
        _empty.Visible = view.Count == 0;
        if (_selected < 0 || view.All(f => f.Faction != _selected))
        {
            _selected = view.Count > 0 ? view[0].Faction : -1;
        }

        while (_rows.Count < view.Count)
        {
            var row = new FactionRow(this);
            _rows.Add(row);
            _list.AddChild(row.Button);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Button.Visible = i < view.Count;
        }

        ShownRows = view.Count;
        for (int i = 0; i < view.Count; i++)
        {
            FactionView faction = view[i];
            FactionRow row = _rows[i];
            row.Faction = faction.Faction;
            string text = string.Create(CultureInfo.InvariantCulture,
                $"{Tr(RaceKey(faction.RaceId))}:  {Signed(faction.Relation)}  ({Tr("ui.factions.stance." + faction.Stance)})");
            if (!string.Equals(text, row.Button.Text, StringComparison.Ordinal))
            {
                row.Button.Text = text;
            }

            row.Button.SetPressedNoSignal(faction.Faction == _selected);
            Color color = StanceColor(faction.Stance);
            row.Button.AddThemeColorOverride("font_color", color);
            row.Button.AddThemeColorOverride("font_hover_color", color);
            row.Button.AddThemeColorOverride("font_pressed_color", color);
            row.Button.AddThemeColorOverride("font_hover_pressed_color", color);
        }

        FactionView? chosen = _selected < 0 ? null : view.First(f => f.Faction == _selected);
        _actions.Visible = chosen is not null && chosen.Side != EvilSide && !FactionRules.IsHostile(sim, FactionIds.Player, chosen.Faction);
        string details = chosen is null ? string.Empty : Describe(sim, chosen);
        if (_languageDirty || !string.Equals(details, _detailsShown, StringComparison.Ordinal))
        {
            _detailsShown = details;
            _details.Text = details;
        }

        UpdateDeeds(sim, chosen);
        _languageDirty = false;
    }


    // Wave 6: the deeds of the faction — its subjugated camps, the captives and the open order — each with its buttons. The rows are rebuilt
    // only when what they show changes (a button under the mouse is not replaced every refresh).
    private void UpdateDeeds(CoreSimulation sim, FactionView? chosen)
    {
        var rows = new List<DeedRow>();
        if (chosen is not null)
        {
            Func<string, string> tr = key => Tr(key);
            foreach (FactionSettlementView s in chosen.Settlements.Where(s => s.State == "subjugated"))
            {
                string? why = SubjugationRules.WhyNotRelease(sim, s.Id);
                rows.Add(new DeedRow(FactionsText.SubjugatedLine(s, tr),
                [
                    new DeedButton("release_camp_" + s.Id, Tr("ui.factions.camp.release"), why is null ? Tr("ui.factions.camp.release.tip") : FactionsText.ReleaseRefusal(why, tr), why is not null,
                        () => Host?.Send(new ReleaseCampCommand(s.Id))),
                ]));
            }

            foreach (FactionCaptiveView c in chosen.Captives)
            {
                rows.Add(new DeedRow(FactionsText.CaptiveLine(c, tr),
                [
                    new DeedButton("captive_release_" + c.Id, Tr("ui.factions.captive.release"), FactionsText.ReleaseTip(sim, tr), false,
                        () => Host?.Send(new CaptiveReleaseCommand(c.Id))),
                    new DeedButton("captive_ransom_" + c.Id, FactionsText.RansomLabel(c, tr), FactionsText.RansomTip(c, tr, sim), c.RansomRefusal is not null,
                        () => Host?.Send(new CaptiveRansomCommand(c.Id))),
                ]));
            }

            if (chosen.Order is { } order)
            {
                bool goods = order.Kind == "goods";
                string? why = goods ? order.DeliverRefusal : null;
                DeedButton button = goods
                    ? new DeedButton("order_deliver_" + order.RaceId, Tr("ui.factions.order.deliver"), why is null ? Tr("ui.factions.order.deliver.tip") : FactionsText.DeliverRefusal(why, tr),
                        why is not null, () => Host?.Send(new OrderDeliverCommand(order.RaceId)))
                    : new DeedButton("order_show_" + order.RaceId, Tr("ui.factions.order.show"), Tr("ui.factions.order.show.tip"), order.LairX < 0,
                        () => ShowOnMapRequested?.Invoke(order.LairX, order.LairY));
                rows.Add(new DeedRow(FactionsText.OrderLine(order, tr), [button]));
            }
        }

        string signature = string.Join('\u001f', rows.Select(r => r.Text + "|" + string.Join(',', r.Buttons.Select(b => b.Name + ":" + b.Text + ":" + b.Disabled + ":" + b.Tip))));
        if (!_languageDirty && string.Equals(signature, _deedsShown, StringComparison.Ordinal))
        {
            return;
        }

        _deedsShown = signature;
        foreach (Node child in _deeds.GetChildren())
        {
            _deeds.RemoveChild(child);
            child.QueueFree();
        }

        _deedButtons.Clear();
        _deedLabels.Clear();
        if (rows.Count > 0)
        {
            Label title = UiKit.Label("ui.factions.deeds.title");
            title.ThemeTypeVariation = UiTheme.Muted;
            _deeds.AddChild(title);
        }

        foreach (DeedRow row in rows)
        {
            var label = UiKit.Label(row.Text);
            label.CustomMinimumSize = new Vector2(0, 30); // room for the glyphs' full height: the row's buttons start below it
            label.VerticalAlignment = VerticalAlignment.Center;
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _deeds.AddChild(label);
            _deedLabels.Add(label);
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.SpaceS);
            foreach (DeedButton spec in row.Buttons)
            {
                Button button = UiKit.Button(string.Empty, spec.Press);
                button.Name = spec.Name;
                button.Text = spec.Text;
                button.Disabled = spec.Disabled;
                button.TooltipText = spec.Tip;
                line.AddChild(button);
                _deedButtons.Add(button);
            }

            _deeds.AddChild(line);
        }
    }

    private sealed record DeedButton(string Name, string Text, string Tip, bool Disabled, Action Press);

    private sealed record DeedRow(string Text, IReadOnlyList<DeedButton> Buttons);

    private static string RaceKey(string raceId) => "ui.factions.race." + raceId;

    private static string Signed(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static Color StanceColor(string stance) => stance switch
    {
        FactionsView.Hostile => UiTheme.Bad,
        FactionsView.Unfriendly => UiTheme.Warn,
        FactionsView.Friendly or FactionsView.Alliance => UiTheme.Good,
        _ => UiTheme.Ink,
    };

    private string Describe(CoreSimulation sim, FactionView faction)
    {
        StringBuilder text = _text.Clear();
        text.Append(BuildingText.Format(this, "ui.factions.base", Signed(faction.Base), Signed(faction.Relation - faction.Base))).Append('\n');
        text.Append(Tr("ui.factions.reasons")).Append('\n');
        if (faction.Reasons.Count == 0)
        {
            text.Append("  ").Append(Tr("ui.factions.reasons.none")).Append('\n');
        }

        foreach (FactionReasonView reason in faction.Reasons)
        {
            text.Append("  ").Append(Signed(reason.Value)).Append("  ").Append(ReasonName(sim, reason)).Append('\n');
        }

        text.Append('\n').Append(Tr("ui.factions.settlements")).Append('\n');
        if (faction.Settlements.Count == 0)
        {
            text.Append("  ").Append(Tr("ui.factions.settlements.none")).Append('\n');
        }

        foreach (FactionSettlementView s in faction.Settlements)
        {
            text.Append("  ");
            if (!s.Explored)
            {
                text.Append(BuildingText.Format(this, "ui.factions.settlement.unexplored", s.Id));
            }
            else
            {
                text.Append(BuildingText.Format(this, "ui.factions.settlement", s.Id, Tr("ui.factions.level." + s.LevelId), s.Level, s.X, s.Y));
                if (FactionsText.SettlementState(s, key => Tr(key)) is { Length: > 0 } state)
                {
                    text.Append(", ").Append(state);
                }
            }

            text.Append('\n');
        }

        text.Append('\n').Append(FactionsText.Tiers(sim, key => Tr(key))).Append('\n');
        return text.ToString();
    }

    private string ReasonName(CoreSimulation sim, FactionReasonView reason)
    {
        if (reason.Reason == FactionsView.OtherReason)
        {
            return BuildingText.Format(this, "ui.factions.reason.other", reason.Count);
        }

        string name = Tr(FactionsText.ReasonKey(reason.Reason));
        // The mirrored reason says whom the player befriended (the param is the evil faction).
        if (string.Equals(reason.Reason, sim.Content.Factions.FriendOfEvilReason, StringComparison.Ordinal) && FactionIds.IsAi(sim.Content, reason.Param))
        {
            name += " (" + Tr(RaceKey(FactionIds.RaceOf(sim.Content, reason.Param).Id)) + ")";
        }

        return name;
    }

    private sealed class FactionRow
    {
        public FactionRow(FactionsWindow window)
        {
            Button = new Button
            {
                ToggleMode = true,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 40),
                FocusMode = Control.FocusModeEnum.None,
            };
            Button.Pressed += () => window.Select(Faction);
        }

        public Button Button { get; }

        public int Faction { get; set; }
    }
}
