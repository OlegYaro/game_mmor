using Core.Entities;
using Core.Sim;
using Core.Travel;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>
/// The card of a place on the world map (iteration 2, В11, 04_ui_design §B8): a click on the marker of the start, a settlement site, a chest,
/// ruins or a place of power names it, says what the player knows of it (explored, not opened yet, the guard of a place of power) and how
/// far it is from the hero, in tiles and in game time; the travel panel under it holds the actions («В путь», «Камера сюда»). The camps the
/// campaign can march on have their own card (<see cref="TargetCard"/>). It decides nothing: the time is <see cref="TravelRules.Plan"/>.
/// </summary>
public partial class PlaceCard : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "PlaceCard";

    private Label _title = null!;
    private Label _known = null!;
    private Label _distance = null!;

    /// <summary>A card of the map window.</summary>
    public PlaceCard()
        : base(NodeName, PanelKind.Parchment)
    {
    }

    /// <summary>The window the card belongs to.</summary>
    public MapWindow? Window { get; set; }

    /// <summary>The place shown, or null.</summary>
    public MinimapView.MapPlace? Place { get; private set; }

    /// <summary>Every line of the card as shown (smoke tests read it).</summary>
    public string StatusText => string.Join("\n", _title.Text, _known.Text, _distance.Text);

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(TravelPanel.Width, 0);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _title = Line(column, "Title", UiTheme.PaperTitleText);
        column.AddChild(new HSeparator());
        _known = Line(column, "Known", UiTheme.PaperText);
        _distance = Line(column, "Distance", UiTheme.PaperText);
        Visible = false;
    }

    /// <summary>Shows <paramref name="place"/> (null hides the card).</summary>
    public void Show(MinimapView.MapPlace? place)
    {
        Place = place;
        Refresh();
    }

    /// <summary>Recomputes what the card shows from the simulation.</summary>
    public void Refresh()
    {
        if (Place is not { } place || Window?.Simulation is not { World: not null } sim)
        {
            Visible = false;
            return;
        }

        Visible = true;
        _title.Text = Tr(place.LabelKey);
        _known.Text = Tr(place.KnownKey ?? ("ui.map.place.known." + place.Layer.ToString().ToLowerInvariant()));
        _distance.Text = DistanceText(sim, place);
    }

    // «От героя: 40 кл., в пути около 2 ч 10 мин»; the time only while a trip there can start (the travel panel says why not).
    private string DistanceText(Simulation sim, MinimapView.MapPlace place)
    {
        if (sim.World is not { } world || !sim.Positions.TryGet(world.HeroEntity, out Position heroAt))
        {
            return string.Empty;
        }

        int tiles = Math.Max(Math.Abs(heroAt.TileX - place.X), Math.Abs(heroAt.TileY - place.Y));
        TravelPlan plan = TravelRules.Plan(sim, place.X, place.Y, []);
        if (!plan.CanStart)
        {
            return BuildingText.Format(this, "ui.map.place.distance", tiles);
        }

        (long hours, long minutes) = TravelPanel.GameTime(sim, plan.Ticks);
        return BuildingText.Format(this, "ui.map.place.distance_eta", tiles, hours, minutes);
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
