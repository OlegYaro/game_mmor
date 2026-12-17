using System.Globalization;
using System.Text;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The embassies of the window «Мир» (O opens the window; UI v2 wave 5, mockup 06_world; FR-FAC-05, FR-UI-04; iteration 2, B12; step 2
/// wave 2.6b: no tab of their own, they stand under the map's dossier): one card per AI faction with the
/// relation as a signed number, a word and a bar, what the player knows of it (settlements seen, the strength as counted by his eyes
/// and scouts, <see cref="FactionsText.Knowledge"/>) and a mark when its chief's Great Horde is on (<see cref="FactionsText.HordeOf"/>).
/// A click on a card chooses the faction; under the cards the window says what it gives in its stance, shows its Horde with the
/// readiness bar, offers what to do with a faction that is not hostile (trade: <see cref="TradeRequested"/> opens the trade
/// window; wave 1a, ONB-007), lists its deeds (subjugated camps to release, the captives held; wave 6) and the reasons
/// of the relation with their signs and its settlements (level, place, the garrison as counted). Every button sends the Core command of
/// the same name and is shut with the Core refusal as its reason. The window only shows <see cref="FactionsView"/>.
/// </summary>
public partial class FactionsPane : HubPane
{
    // The side of the races that never trade (data/races: "good" or "evil").
    private const string EvilSide = "evil";

    private readonly List<FactionCard> _cards = [];
    private readonly StringBuilder _text = new();
    private readonly List<KitButton> _deedButtons = [];
    private readonly List<Label> _deedLabels = [];
    private HFlowContainer _cardRow = null!;
    private Label _empty = null!;
    private Label _detailTitle = null!;
    private Label _gives = null!;
    private KitPanel _hordePanel = null!;
    private StatusLine _hordeLine = null!;
    private Bar _hordeBar = null!;
    private Control _actions = null!;
    private Label _details = null!;
    private VBoxContainer _deeds = null!;
    private string _deedsShown = string.Empty;
    private string _detailsShown = string.Empty;
    private bool _languageDirty = true;
    private int _selected = -1;
    private int _asking = -1;

    /// <summary>
    /// Raised by the action of a faction that is not hostile (wave 1a, ONB-007): asks for the trade window. The owner opens it.
    /// </summary>
    public event Action? TradeRequested;

    /// <summary>True while the actions of a friendly faction (trade) are shown.</summary>
    public bool ShowsFriendlyActions => _actions.Visible;

    /// <summary>The buttons of the deeds now shown (wave 6; named <c>release_camp_&lt;id&gt;</c>, <c>captive_release_&lt;id&gt;</c>, <c>captive_ransom_&lt;id&gt;</c>).</summary>
    public IReadOnlyList<Button> DeedButtons => _deedButtons;

    /// <summary>The text of the deeds block (the lines above the buttons), for the smoke test.</summary>
    public string DeedsText => string.Join('\n', _deedLabels.Select(l => l.Text));

    /// <summary>Number of faction cards shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The faction whose details are shown, or -1.</summary>
    public int Selected => _selected;

    /// <summary>The text of the details block (reasons and settlements of the chosen faction).</summary>
    public string DetailsText => _details.Text;

    /// <summary>The line of what the chosen faction gives (smoke tests and shots).</summary>
    public string GivesText => _gives.Text;

    /// <summary>The Horde line of the chosen faction (empty while it has none).</summary>
    public string HordeText => _hordePanel.Visible ? _hordeLine.Text : string.Empty;

    /// <summary>The readiness bar of the Horde block.</summary>
    public Bar HordeBar => _hordeBar;

    /// <summary>The text of card <paramref name="index"/>: its faction, relation and stance.</summary>
    public string RowText(int index) => _cards[index].Summary;

    /// <summary>The «Horde» mark of card <paramref name="index"/> is shown (smoke tests).</summary>
    public bool CardShowsHorde(int index) => _cards[index].Horde.Visible;

    /// <summary>Node name under the parking of the hub's parts.</summary>
    public const string NodeName = "FactionsPane";

    /// <summary>Chooses the faction whose details are shown.</summary>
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

    /// <inheritdoc/>
    protected override void Build()
    {
        VBoxContainer body = this;
        body.ThemeTypeVariation = UiTheme.LooseColumn;
        _cardRow = new HFlowContainer { Name = "Cards", MouseFilter = MouseFilterEnum.Ignore, TooltipText = "ui.factions.action.hint" };
        body.AddChild(_cardRow);
        _empty = UiTheme.Label("ui.factions.empty", UiTheme.Muted);
        _empty.Name = "Empty";
        body.AddChild(_empty);
        body.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });

        _detailTitle = UiTheme.Label(string.Empty, UiTheme.Title);
        _detailTitle.Name = "DetailTitle";
        body.AddChild(_detailTitle);
        _gives = UiTheme.Label(string.Empty, UiTheme.Muted);
        _gives.Name = "Gives";
        _gives.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_gives);

        // The Great Horde of the chosen faction: what it is doing and, while the camps gather, how far they are from the march.
        _hordePanel = new KitPanel("Horde", PanelKind.Alert) { Visible = false };
        var horde = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _hordeLine = new StatusLine("HordeLine", wrap: true);
        _hordeBar = new Bar("HordeReadiness", BarKind.Warn);
        horde.AddChild(_hordeLine);
        horde.AddChild(_hordeBar);
        _hordePanel.AddChild(horde);
        body.AddChild(_hordePanel);

        // Wave 1a (ONB-007): what to do with a faction that is not hostile — trade, not march on it.
        var actions = new HBoxContainer { Name = "Actions", MouseFilter = MouseFilterEnum.Ignore, Visible = false, ThemeTypeVariation = UiTheme.TightRow };
        var trade = new KitButton("Trade", ButtonKind.Secondary, "ui.factions.action.trade");
        trade.Pressed += () => TradeRequested?.Invoke();
        actions.AddChild(trade);
        _actions = actions;
        body.AddChild(actions);

        // The deeds (a camp to release, captives, an order) come first: they are what the player acts on; the long reasons list follows.
        _deeds = new VBoxContainer { Name = "Deeds", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        body.AddChild(_deeds);
        _details = UiTheme.Label(string.Empty);
        _details.Name = "Details";
        _details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _details.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        body.AddChild(_details);
    }

    protected override void OnBound()
    {
        foreach (FactionCard card in _cards)
        {
            card.Panel.QueueFree();
        }

        _cards.Clear();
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

        while (_cards.Count < view.Count)
        {
            FactionCard card = NewCard(_cards.Count);
            _cards.Add(card);
            _cardRow.AddChild(card.Panel);
        }

        Func<string, string> tr = key => Tr(key);
        for (int i = 0; i < _cards.Count; i++)
        {
            _cards[i].Panel.Visible = i < view.Count;
        }

        ShownRows = view.Count;
        for (int i = 0; i < view.Count; i++)
        {
            UpdateCard(sim, _cards[i], view[i], tr);
        }

        FactionView? chosen = _selected < 0 ? null : view.First(f => f.Faction == _selected);
        _detailTitle.Visible = chosen is not null;
        _gives.Visible = chosen is not null;
        _actions.Visible = chosen is not null && chosen.Side != EvilSide && !FactionRules.IsHostile(sim, FactionIds.Player, chosen.Faction);
        UpdateChosen(sim, chosen, tr);
        string details = chosen is null ? string.Empty : Describe(sim, chosen);
        if (_languageDirty || !string.Equals(details, _detailsShown, StringComparison.Ordinal))
        {
            _detailsShown = details;
            _details.Text = details;
        }

        UpdateDeeds(sim, chosen);
        _languageDirty = false;
    }

    private FactionCard NewCard(int index)
    {
        var panel = new KitPanel("Card" + index.ToString(CultureInfo.InvariantCulture), PanelKind.Inset)
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(Tok.CardWidth * 2, 0),
        };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label title = UiTheme.Label(string.Empty, UiTheme.Title);
        title.Name = "Title";
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var horde = new Badge("HordeMark", BadgeKind.Alert, "ui.factions.horde.badge") { Visible = false };
        head.AddChild(title);
        head.AddChild(horde);
        var relation = new StatusLine("Relation");
        var bar = new Bar("RelationBar", BarKind.Neutral) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Label known = UiTheme.Label(string.Empty, UiTheme.Muted);
        known.Name = "Known";
        known.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Label strength = UiTheme.Label(string.Empty);
        strength.Name = "Strength";
        strength.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(head);
        column.AddChild(relation);
        column.AddChild(bar);
        column.AddChild(known);
        column.AddChild(strength);
        panel.AddChild(column);
        var card = new FactionCard(panel, title, relation, bar, known, strength, horde);
        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Select(card.Faction);
                panel.AcceptEvent();
            }
        };
        return card;
    }

    private void UpdateCard(CoreSimulation sim, FactionCard card, FactionView faction, Func<string, string> tr)
    {
        card.Faction = faction.Faction;
        string name = Tr(RaceKey(faction.RaceId));
        string standing = string.Create(CultureInfo.InvariantCulture, $"{Signed(faction.Relation)}  ·  {Tr("ui.factions.stance." + faction.Stance)}");
        card.Summary = name + ":  " + standing;
        card.Title.Text = name;
        card.Relation.Set(StatusOf(faction.Stance), standing);
        card.Bar.Set(FactionsText.RelationPermille(faction.Relation), 1000);
        card.Bar.Kind = BarOf(faction.Stance);
        FactionsText.FactionKnowledge known = FactionsText.Knowledge(sim, faction);
        card.Known.Text = FactionsText.KnownLine(known, tr);
        card.Strength.Text = FactionsText.StrengthLine(known, tr);
        card.Horde.Visible = FactionsText.HordeOf(sim, faction, tr).Kind != FactionsText.HordeCardKind.None;
        PanelKind kind = faction.Faction == _selected ? PanelKind.Window : PanelKind.Inset;
        if (card.Panel.Kind != kind)
        {
            card.Panel.Kind = kind;
        }
    }

    // The header of the chosen faction: its name, what it gives and its Horde.
    private void UpdateChosen(CoreSimulation sim, FactionView? chosen, Func<string, string> tr)
    {
        if (chosen is null)
        {
            _hordePanel.Visible = false;
            return;
        }

        _detailTitle.Text = Tr(RaceKey(chosen.RaceId));
        _gives.Text = FactionsText.Gives(sim, chosen, tr);
        FactionsText.HordeCardInfo horde = FactionsText.HordeOf(sim, chosen, tr);
        _hordePanel.Visible = horde.Kind != FactionsText.HordeCardKind.None;
        if (!_hordePanel.Visible)
        {
            return;
        }

        _hordeLine.Set(horde.Kind switch
        {
            FactionsText.HordeCardKind.Marching => StatusKind.Bad,
            FactionsText.HordeCardKind.Beaten => StatusKind.Good,
            _ => StatusKind.Warn,
        }, horde.Text);
        _hordeBar.Visible = horde.Kind == FactionsText.HordeCardKind.Gathering;
        _hordeBar.Set(horde.ReadinessPermille, 1000);
    }

    // Wave 6: the deeds of the faction — its subjugated camps and the captives — each with its buttons. The rows are rebuilt
    // only when what they show changes (a button under the mouse is not replaced every refresh).
    private void UpdateDeeds(CoreSimulation sim, FactionView? chosen)
    {
        var rows = new List<DeedRow>();
        if (chosen is not null)
        {
            Func<string, string> tr = key => Tr(key);
            foreach (FactionSettlementView s in chosen.Settlements.Where(s => s.State == "subjugated"))
            {
                string? why = TakeRules.WhyNotRelease(sim, s.Id);
                rows.Add(new DeedRow(FactionsText.SubjugatedLine(s, tr),
                [
                    new DeedButton("release_camp_" + s.Id, Tr("ui.factions.camp.release"), why is null ? Tr("ui.factions.camp.release.tip") : FactionsText.ReleaseRefusal(why, tr), why is not null,
                        () => Host?.Send(new ReleaseCampCommand(s.Id))),
                ]));
            }

            foreach (FactionCaptiveView c in chosen.Captives)
            {
                // Step 3b, wave 3б.6 (A2-20, A2-21): «Допросить ▾» opens the three ways under the row, «Отпустить и проследить» sends a scout after it.
                int id = c.Id;
                string? release = CaptiveRules.WhyNotRelease(sim, id);
                string? follow = CaptiveFollow.WhyNot(sim, id);
                bool askable = FactionsText.CanBeAsked(sim, id);
                bool open = askable && _asking == id;

                // Step 4, wave 4.18 (A3-30): «В ученики» for a captive of a unit with masters while something is left to teach.
                string? apprentice = CaptiveRules.WhyNotApprentice(sim, id);
                DeedButton[] master = apprentice is CaptiveRules.NoMaster || Core.Heroes.WarTrophyRules.Rules(sim) is null
                    ? []
                    : [new DeedButton("captive_apprentice_" + id, Tr("ui.factions.captive.apprentice"),
                        apprentice is null ? FactionsText.ApprenticeTip(sim, tr) : FactionsText.CaptiveRefusal(apprentice, tr), apprentice is not null,
                        () => Host?.Send(new CaptiveOrderCommand(id, CaptiveOrder.Apprentice)))];
                rows.Add(new DeedRow(FactionsText.CaptiveLineWithTalk(sim, c, tr),
                [
                    .. master,
                    new DeedButton("captive_release_" + id, Tr("ui.factions.captive.release"),
                        release is null ? FactionsText.ReleaseTip(sim, tr) : FactionsText.CaptiveRefusal(release, tr), release is not null,
                        () => Host?.Send(new CaptiveOrderCommand(id, CaptiveOrder.Release))),
                    new DeedButton("captive_ransom_" + id, FactionsText.RansomLabel(c, tr), FactionsText.RansomTip(c, tr, sim), c.RansomRefusal is not null,
                        () => Host?.Send(new CaptiveOrderCommand(id, CaptiveOrder.Ransom))),
                    new DeedButton("captive_ask_" + id, Tr(open ? "ui.factions.captive.ask.close" : "ui.factions.captive.ask"), FactionsText.AskTip(sim, id, tr), !askable,
                        () => ToggleAsk(id)),
                    new DeedButton("captive_follow_" + id, Tr("ui.factions.captive.follow"), FactionsText.FollowTip(sim, id, tr), follow is not null,
                        () => Host?.Send(new CaptiveOrderCommand(id, CaptiveOrder.ReleaseFollow))),
                ]));
                if (open)
                {
                    rows.Add(new DeedRow(string.Empty, [.. new[] { (InterrogationWay.Intimidate, CaptiveOrder.Intimidate), (InterrogationWay.Bribe, CaptiveOrder.Bribe),
                        (InterrogationWay.Feed, CaptiveOrder.Feed) }.Select(w => new DeedButton("captive_" + CaptiveOrderNames.Ways[(int)w.Item1] + "_" + id,
                            FactionsText.WayLabel(sim, w.Item1, tr), FactionsText.WayTip(sim, id, w.Item1, tr), Interrogation.WhyNot(sim, id, w.Item1) is not null,
                            () => Ask(id, w.Item2)))]));
                }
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
            _deeds.AddChild(UiTheme.Label("ui.factions.deeds.title", UiTheme.Muted));
        }

        foreach (DeedRow row in rows)
        {
            if (row.Text.Length > 0)
            {
                Label label = UiTheme.Label(row.Text);
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _deeds.AddChild(label);
                _deedLabels.Add(label);
            }

            // Wave 3б.6: a captive's row holds four orders, so the buttons wrap in the narrow column of the map's dossier.
            var line = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore }; // the theme's flow spacing (SpaceS both ways) wraps the buttons
            foreach (DeedButton spec in row.Buttons)
            {
                var button = new KitButton(spec.Name, ButtonKind.Secondary, spec.Text);
                button.Pressed += spec.Press;
                if (spec.Disabled)
                {
                    button.Disable(spec.Tip);
                }
                else
                {
                    button.TooltipText = spec.Tip;
                }

                line.AddChild(button);
                _deedButtons.Add(button);
            }

            _deeds.AddChild(line);
        }
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (the search card's «Допросить пленного»): chooses <paramref name="faction"/> and opens the ways of asking of its captive
    /// <paramref name="captive"/> under its row.
    /// </summary>
    public void AskCaptive(int faction, int captive)
    {
        _asking = captive;
        Select(faction);
    }

    /// <summary>The captive whose ways of asking are open under its row, or −1 (smoke tests).</summary>
    public int Asking => _asking;

    // «Допросить ▾» opens (or closes) the ways of asking under the captive's row.
    private void ToggleAsk(int captive)
    {
        _asking = _asking == captive ? -1 : captive;
        if (IsOpen)
        {
            Refresh();
        }
    }

    // A way was chosen: the order goes, the ways close.
    private void Ask(int captive, CaptiveOrder order)
    {
        _asking = -1;
        Host?.Send(new CaptiveOrderCommand(captive, order));
    }

    private sealed record DeedButton(string Name, string Text, string Tip, bool Disabled, Action Press);

    private sealed record DeedRow(string Text, IReadOnlyList<DeedButton> Buttons);

    private static string RaceKey(string raceId) => "ui.factions.race." + raceId;

    private static string Signed(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static StatusKind StatusOf(string stance) => stance switch
    {
        FactionsView.Hostile => StatusKind.Bad,
        FactionsView.Unfriendly => StatusKind.Warn,
        FactionsView.Friendly or FactionsView.Alliance => StatusKind.Good,
        _ => StatusKind.Info,
    };

    private static BarKind BarOf(string stance) => stance switch
    {
        FactionsView.Hostile => BarKind.Bad,
        FactionsView.Unfriendly => BarKind.Warn,
        FactionsView.Friendly or FactionsView.Alliance => BarKind.Good,
        _ => BarKind.Neutral,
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
                if (FactionsText.GarrisonOf(sim, s) is { } garrison)
                {
                    text.Append(BuildingText.Format(this, "ui.factions.settlement.garrison", FactionsText.Range(garrison.Low, garrison.High)));
                }

                if (FactionsText.SettlementState(s, key => Tr(key)) is { Length: > 0 } state)
                {
                    text.Append(", ").Append(state);
                }
            }

            text.Append('\n');
        }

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

    // The controls of a faction's card and what it shows now.
    private sealed class FactionCard(KitPanel panel, Label title, StatusLine relation, Bar bar, Label known, Label strength, Badge horde)
    {
        public KitPanel Panel { get; } = panel;

        public Label Title { get; } = title;

        public StatusLine Relation { get; } = relation;

        public Bar Bar { get; } = bar;

        public Label Known { get; } = known;

        public Label Strength { get; } = strength;

        public Badge Horde { get; } = horde;

        public int Faction { get; set; }

        public string Summary { get; set; } = string.Empty;
    }
}
