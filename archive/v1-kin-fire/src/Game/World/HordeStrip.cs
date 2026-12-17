using Core.Factions;
using Core.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>
/// The Great Horde's strip on the world map (wave 4b-4, 05_progression §4.4, ADR 0037): from the day a chief declares it until it is beaten
/// off or gone, one alert block over the map — the stage (the camps gather, it marches), how many days are left to its march, the readiness
/// as a bar, which camps join and how many raid points they send, and, once it marches, how many fighters it brought. It reads
/// <see cref="HordeRules"/> through <see cref="LadderText.Horde"/> and decides nothing; it hides while there is no Horde to show.
/// </summary>
public partial class HordeStrip : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "HordeStrip";

    private const double RefreshSeconds = 0.5;

    private StatusLine _stage = null!;
    private Bar _readiness = null!;
    private double _since;

    /// <summary>A strip of the map window.</summary>
    public HordeStrip()
        : base(NodeName, PanelKind.Alert)
    {
    }

    /// <summary>The simulation the strip reads (the map window sets it); null shows nothing.</summary>
    public Func<Simulation?>? Source { get; set; }

    /// <summary>The line of the strip as shown (smoke tests and shots read it); empty while it is hidden.</summary>
    public string Text => Visible ? _stage.Text : string.Empty;

    /// <summary>The readiness bar, 0..1000.</summary>
    public Bar Readiness => _readiness;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _stage = new StatusLine("HordeStage", wrap: true);
        column.AddChild(_stage);
        _readiness = new Bar("HordeReadiness", BarKind.Warn);
        column.AddChild(_readiness);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since >= RefreshSeconds)
        {
            Refresh();
        }
    }

    /// <summary>Reads the Horde now and shows or hides the strip.</summary>
    public void Refresh()
    {
        _since = 0;
        Simulation? sim = Source?.Invoke();
        if (sim is null)
        {
            Visible = false;
            return;
        }

        HordeStripInfo info = LadderText.Horde(sim);
        Visible = info.Visible;
        if (!Visible)
        {
            return;
        }

        Func<string, string> tr = key => Tr(key);
        _stage.Set(info.Stage == HordeStage.Marching ? StatusKind.Bad : StatusKind.Warn, LadderText.HordeLine(tr, info));
        _readiness.Visible = info.Stage == HordeStage.Declared;
        _readiness.Set(info.ReadinessPermille, 1000);
    }
}
