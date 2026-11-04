using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Sim;
using Core.Siege;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "Siege" block of <see cref="InspectorPanel"/> (wave 5b-1, ADR 0028): at the player's barracks the siege engines it builds
/// (<see cref="BuildEngineCommand"/>: what one costs, how long, how many stand) and the one on order; at the player's gate its
/// cauldron of boiling oil (<see cref="FitCauldronCommand"/>: the cost, fitting, ready, what a pour costs). Read from Core; the
/// button only sends the command, and a refusal says its reason before the press.
/// </summary>
public partial class InspectorPanel
{
    private VBoxContainer _siege = null!;
    private Label _siegeInfo = null!;
    private Action? _siegeAction;

    /// <summary>The siege block's button (build a ram, fit a cauldron); hidden for other buildings.</summary>
    public Button SiegeButton { get; private set; } = null!;

    /// <summary>The siege block's text (what the button does or why it cannot).</summary>
    public string SiegeText => _siege.Visible ? _siegeInfo.Text : string.Empty;

    private VBoxContainer BuildSiege()
    {
        _siege = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _siege.AddThemeConstantOverride("separation", 4);
        _siege.AddChild(new HSeparator());
        _siege.AddChild(UiTheme.Label("ui.inspector.siege", UiTheme.Muted));
        _siegeInfo = Wrapped(small: true);
        _siege.AddChild(_siegeInfo);
        SiegeButton = WorkButton(string.Empty, () => _siegeAction?.Invoke(), 0);
        SiegeButton.ThemeTypeVariation = UiTheme.AccentButton;
        _siege.AddChild(SiegeButton);
        return _siege;
    }

    private void ShowSiege(Simulation sim, GameWorld world, BuildingDef def, Building building, bool own)
    {
        _siegeAction = null;
        bool finished = building.State is BuildingState.Active or BuildingState.Upgrading;
        IReadOnlyList<EngineDef> engines = own && finished ? SiegeWorks.EnginesOf(sim, Selected) : [];
        bool gate = own && finished && def.Levels[Math.Clamp(building.Level - 1, 0, def.Levels.Count - 1)].Defense?.Kind == "gate" && sim.Content.Siege.Oil is not null;
        _siege.Visible = engines.Count > 0 || gate;
        if (engines.Count > 0)
        {
            ShowEngine(sim, world, engines[0]);
        }
        else if (gate)
        {
            ShowCauldron(sim, world);
        }
    }

    private void ShowEngine(Simulation sim, GameWorld world, EngineDef engine)
    {
        ContentCatalog content = sim.Content;
        string unitName = Tr("unit." + engine.Unit + ".name");
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        string cost = BuildingText.FormatItems(this, content, engine.Cost);
        content.TryGetId(engine.Unit, out DefId unit);
        int have = SiegeWorks.CountEngines(sim, unit);
        string text;
        if (SiegeWorks.TryGetOrder(world, Selected, out EngineOrder order))
        {
            long hours = Math.Max(0, (order.ReadyTick - sim.Tick + ticksPerHour - 1) / ticksPerHour);
            text = BuildingText.Format(this, "ui.inspector.siege.engine_building", unitName, hours);
        }
        else
        {
            string? why = SiegeWorks.WhyNotBuild(sim, Selected, engine.Unit);
            text = BuildingText.Format(this, "ui.inspector.siege.engine", unitName, cost, Math.Max(1, (engine.BuildTicks + ticksPerHour - 1) / ticksPerHour), have, engine.MaxCount)
                + (why is null ? string.Empty : "\n" + Tr("ui.command.reason." + why));
            _siegeAction = () => _host?.Send(new BuildEngineCommand(Selected, engine.Unit));
        }

        SetText(_siegeInfo, text);
        SiegeButton.Visible = true;
        SiegeButton.Text = BuildingText.Format(this, "ui.inspector.siege.build", unitName);
        SiegeButton.Disabled = _siegeAction is null || SiegeWorks.WhyNotBuild(sim, Selected, engine.Unit) is not null;
    }

    private void ShowCauldron(Simulation sim, GameWorld world)
    {
        OilDef oil = sim.Content.Siege.Oil!;
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        string pour = BuildingText.FormatItems(this, sim.Content, oil.PourCost);
        string text;
        if (SiegeWorks.TryGetCauldron(world, Selected, out CauldronRecord cauldron))
        {
            long hours = Math.Max(0, (cauldron.ReadyTick - sim.Tick + ticksPerHour - 1) / ticksPerHour);
            text = sim.Tick >= cauldron.ReadyTick
                ? BuildingText.Format(this, "ui.inspector.siege.cauldron_ready", pour, oil.CrewRadiusTiles)
                : BuildingText.Format(this, "ui.inspector.siege.cauldron_fitting", hours);
            SiegeButton.Visible = false;
        }
        else
        {
            string? why = SiegeWorks.WhyNotFit(sim, Selected);
            text = BuildingText.Format(this, "ui.inspector.siege.cauldron", BuildingText.FormatItems(this, sim.Content, oil.FitCost), pour)
                + (why is null ? string.Empty : "\n" + Tr("ui.command.reason." + why));
            SiegeButton.Visible = true;
            SiegeButton.Text = Tr("ui.inspector.siege.fit");
            SiegeButton.Disabled = why is not null;
            _siegeAction = () => _host?.Send(new FitCauldronCommand(Selected));
        }

        SetText(_siegeInfo, text);
    }
}
