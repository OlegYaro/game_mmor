using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The tavern's two offers (wave 4b-4, 05_progression §3.1–3.2, ADR 0037): in the inspector of a finished tavern of the player a rumour of
/// ruins and a veteran, each with its price in gold, how often it may be bought (the rest, <c>once in N days</c>) and, while it rests or
/// cannot be done, the reason (Core's <see cref="TavernRules.WhyNotRumour"/> and <see cref="TavernRules.WhyNotVeteran"/>). The buttons send
/// <see cref="BuyRumourCommand"/> and <see cref="HireVeteranCommand"/>; the panel decides nothing.
/// </summary>
public partial class TavernPanel : VBoxContainer
{
    /// <summary>Node name under the inspector.</summary>
    public const string NodeName = "TavernPanel";

    private Func<SimulationHost?> _host = () => null;
    private EntityId _tavern;
    private Label _rumour = null!;
    private Label _veteran = null!;

    /// <summary>«Купить слух».</summary>
    public KitButton RumourButton { get; private set; } = null!;

    /// <summary>«Нанять ветерана».</summary>
    public KitButton VeteranButton { get; private set; } = null!;

    /// <summary>Every line of the panel as shown (smoke tests and shots read it).</summary>
    public string Text => string.Join("\n", _rumour.Text, RumourButton.Reason, _veteran.Text, VeteranButton.Reason);

    /// <summary>Connects the panel to the host the commands go to.</summary>
    public void Bind(Func<SimulationHost?> host) => _host = host;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.TightColumn;
        Visible = false;
        AddChild(new HSeparator());
        AddChild(UiTheme.Label("ui.tavern.title", UiTheme.Muted));
        _rumour = Wrapped();
        RumourButton = new KitButton("TavernRumour", ButtonKind.Primary, "ui.tavern.rumour");
        RumourButton.Pressed += () => _host()?.Send(new BuyRumourCommand(_tavern));
        _veteran = Wrapped();
        VeteranButton = new KitButton("TavernVeteran", ButtonKind.Primary, "ui.tavern.veteran");
        VeteranButton.Pressed += () => _host()?.Send(new HireVeteranCommand(_tavern));
        AddChild(_rumour);
        AddChild(RumourButton);
        AddChild(RumourButton.ReasonLine);
        AddChild(_veteran);
        AddChild(VeteranButton);
        AddChild(VeteranButton.ReasonLine);
    }

    /// <summary>Shows the offers of <paramref name="tavern"/> now; the panel hides for a building that is no finished tavern of the player.</summary>
    public void Update(Simulation sim, EntityId tavern)
    {
        _tavern = tavern;
        TavernDef? offers = TavernRules.OffersOf(sim, tavern);
        Visible = offers is not null;
        if (offers is null)
        {
            return;
        }

        Func<string, string> tr = key => Tr(key);
        _rumour.Text = LadderText.RumourLine(tr, sim, offers);
        _veteran.Text = LadderText.VeteranLine(tr, sim, tavern, offers);
        Set(RumourButton, TavernRules.WhyNotRumour(sim, tavern), tr);
        Set(VeteranButton, TavernRules.WhyNotVeteran(sim, tavern), tr);
    }

    private static void Set(KitButton button, string? why, Func<string, string> tr)
    {
        if (why is null)
        {
            button.Enable();
        }
        else
        {
            button.Disable(tr(LadderText.WhyKey("tavern", why)));
        }
    }

    private static Label Wrapped()
    {
        Label label = UiTheme.Label(string.Empty, UiTheme.Muted);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }
}
