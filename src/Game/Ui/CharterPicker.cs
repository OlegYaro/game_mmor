using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The charters of the town hall (wave 4b-4, 05_progression §2.3, ADR 0037): in the inspector of a town hall of the player one card per
/// charter on offer — its name, what it does (the lasting effects, <see cref="LadderText.EffectLine"/>), what it opens, what choosing it
/// costs (the first one is free, a change costs gold and waits out a delay) and its state (not open yet, in force, in force in N days).
/// The button sends <see cref="ChooseCharterCommand"/>; a refusal is Core's (<see cref="CharterRules.WhyNot"/>) and shows before the
/// press as the button's reason. The card of the charter in force has no button.
/// </summary>
public partial class CharterPicker : VBoxContainer
{
    /// <summary>Node name under the inspector.</summary>
    public const string NodeName = "CharterPicker";

    private sealed record Card(string Id, KitPanel Panel, Label Title, StatusLine State, Label Effects, Label Opens, Label Cost, KitButton Choose);

    private readonly List<Card> _cards = [];
    private Func<SimulationHost?> _host = () => null;

    /// <summary>The charter buttons, in the data's order.</summary>
    public IReadOnlyList<KitButton> ChooseButtons => _cards.Select(c => c.Choose).ToArray();

    /// <summary>Every line of every card as shown (smoke tests and shots read it).</summary>
    public string Text => string.Join("\n", _cards.Select(c => string.Join(" | ", c.Title.Text, c.State.Text, c.Effects.Text, c.Opens.Text, c.Cost.Text, c.Choose.Reason)));

    /// <summary>Connects the picker to the host the commands go to.</summary>
    public void Bind(Func<SimulationHost?> host) => _host = host;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.TightColumn;
        Visible = false;
        AddChild(new HSeparator());
        Label title = UiTheme.Label("ui.charter.title", UiTheme.Muted);
        title.TooltipText = "ui.charter.hint";
        title.MouseFilter = MouseFilterEnum.Stop;
        AddChild(title);
    }

    /// <summary>Shows the town hall's charters now (hides the picker when the data have none).</summary>
    public void Update(Simulation sim)
    {
        IReadOnlyList<CharterCard> cards = LadderText.Charters(sim);
        Visible = cards.Count > 0;
        while (_cards.Count < cards.Count)
        {
            _cards.Add(MakeCard(cards[_cards.Count].Id));
        }

        Func<string, string> tr = key => Tr(key);
        for (int i = 0; i < cards.Count; i++)
        {
            Fill(_cards[i], cards[i], tr);
        }
    }

    private Card MakeCard(string id)
    {
        var panel = new KitPanel("Charter_" + id, PanelKind.Inset);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        panel.AddChild(column);
        Label title = UiTheme.Label(string.Empty, UiTheme.Strong);
        var state = new StatusLine("CharterState_" + id, wrap: true);
        Label effects = Wrapped();
        Label opens = Wrapped();
        Label cost = Wrapped();
        var choose = new KitButton("CharterChoose_" + id, ButtonKind.Primary, string.Empty);
        choose.Pressed += () => _host()?.Send(new ChooseCharterCommand(id));
        column.AddChild(title);
        column.AddChild(state);
        column.AddChild(effects);
        column.AddChild(opens);
        column.AddChild(cost);
        column.AddChild(choose);
        column.AddChild(choose.ReasonLine);
        AddChild(panel);
        return new Card(id, panel, title, state, effects, opens, cost, choose);
    }

    private static Label Wrapped()
    {
        Label label = UiTheme.Label(string.Empty, UiTheme.Muted);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    private static void Fill(Card card, CharterCard data, Func<string, string> tr)
    {
        card.Title.Text = tr(LadderText.NameKey(data.Id));
        card.Effects.Text = string.Join(" · ", data.Effects.Select(e => LadderText.EffectLine(tr, e)));
        card.Opens.Text = string.Format(CultureInfo.InvariantCulture, tr("ui.charter.opens"), tr(LadderText.OpensKey(data.Id)));
        (StatusKind kind, string state) = data.State switch
        {
            CharterStanding.InForce => (StatusKind.Good, tr("ui.charter.state.in_force")),
            CharterStanding.Waiting => (StatusKind.Info, string.Format(CultureInfo.InvariantCulture, tr("ui.charter.state.waiting"), data.DaysLeft)),
            CharterStanding.Locked => (StatusKind.Muted, tr("ui.charter.state.locked")),
            _ => (StatusKind.Info, tr("ui.charter.state.open")),
        };
        card.State.Set(kind, state);
        bool choosable = data.State is CharterStanding.Open or CharterStanding.Locked;
        card.Cost.Visible = data.State == CharterStanding.Open;
        card.Cost.Text = data.Price == 0
            ? tr("ui.charter.cost.free")
            : string.Format(CultureInfo.InvariantCulture, tr("ui.charter.cost.change"), data.Price, data.DelayDays);
        card.Choose.Visible = choosable;
        card.Choose.Text = tr(data.Price == 0 ? "ui.charter.choose" : "ui.charter.change");
        if (data.WhyNot is { } why)
        {
            card.Choose.Disable(tr(LadderText.WhyKey("charter", why)));
        }
        else
        {
            card.Choose.Enable();
        }

        // The charter in force or waiting has no button, so its «already chosen» needs no line under it.
        card.Choose.ReasonLine.Visible = choosable && data.WhyNot is not null;
    }
}
