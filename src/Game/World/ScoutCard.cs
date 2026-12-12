using System.Globalization;
using Core.Entities;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>
/// The card of a scout on a track (concept rework step 3b, wave 3б.6, «Вернуть» of A2-05): a click on his token on the world map names him,
/// says what he does and when he is back (<see cref="TrackText.ModeLine"/>, <see cref="TrackText.HoursLeft"/>), and offers «Вернуть» — he walks home with what he has read
/// (<see cref="ScoutOrderCommand"/>). It decides nothing: the refusal is Core's (<see cref="Scouting.WhyNotRecall"/>).
/// </summary>
public partial class ScoutCard : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "ScoutCard";

    private Label _title = null!;
    private Label _line = null!;

    /// <summary>A card of the map window.</summary>
    public ScoutCard()
        : base(NodeName, PanelKind.Parchment)
    {
    }

    /// <summary>The window the card belongs to.</summary>
    public MapWindow? Window { get; set; }

    /// <summary>The scout shown, or <see cref="EntityId.None"/>.</summary>
    public EntityId Scout { get; private set; } = EntityId.None;

    /// <summary>«Вернуть».</summary>
    public KitButton RecallButton { get; private set; } = null!;

    /// <summary>Every line of the card as shown (smoke tests read it).</summary>
    public string StatusText => string.Join("\n", _title.Text, _line.Text);

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(TravelPanel.Width, 0);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _title = Line(column, "Title", UiTheme.PaperTitleText);
        column.AddChild(new HSeparator());
        _line = Line(column, "Line", UiTheme.PaperText);
        RecallButton = new KitButton("ScoutRecall", ButtonKind.Secondary, "ui.scout_card.recall") { TooltipText = "ui.scout_card.recall.tip" };
        RecallButton.Pressed += Recall;
        column.AddChild(RecallButton);
        RecallButton.ReasonLine.ThemeTypeVariation = UiTheme.PaperText;
        RecallButton.ReasonLine.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(RecallButton.ReasonLine);
        Visible = false;
    }

    /// <summary>Shows <paramref name="scout"/> (<see cref="EntityId.None"/> hides the card).</summary>
    public void Show(EntityId scout)
    {
        Scout = scout;
        Refresh();
    }

    /// <summary>Recomputes what the card shows from the simulation; hides it once the scout is home.</summary>
    public void Refresh()
    {
        if (Scout == EntityId.None || Window?.Simulation is not { World: not null } sim || TrackText.TripOfScout(sim, Scout) is not { } trip)
        {
            Visible = false;
            return;
        }

        Visible = true;
        _title.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.scout_card.title"), LadderText.ResidentName(sim, Scout));
        _line.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.scout_card.line"), TrackText.ModeLine(key => Tr(key), sim, trip), TrackText.HoursLeft(sim, trip));
        if (TrackText.RecallRefusal(sim, Scout, key => Tr(key)) is { } why)
        {
            RecallButton.Disable(why);
        }
        else
        {
            RecallButton.Enable();
            RecallButton.TooltipText = "ui.scout_card.recall.tip";
        }

        RecallButton.ReasonLine.Visible = RecallButton.Disabled;
    }

    /// <summary>«Вернуть»: the scout turns home with what he has read; nothing while it is refused.</summary>
    public void Recall()
    {
        if (Window?.Simulation is { } sim && Scout != EntityId.None && Scouting.WhyNotRecall(sim, Scout) is null)
        {
            Window.Send(new ScoutOrderCommand(Scout, ScoutOrder.Recall));
        }
    }

    private static Label Line(VBoxContainer column, string name, string variation)
    {
        Label label = UiTheme.Label(string.Empty, variation);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(label);
        return label;
    }
}
