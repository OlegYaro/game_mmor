using Core.Buildings;
using Core.Content;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The development ladder's blocks of <see cref="InspectorPanel"/> (wave 4b-4, ADR 0037): at the player's town hall the charters
/// (<see cref="CharterPicker"/>), at the tavern its rumour and veteran (<see cref="TavernPanel"/>), at the scout lodge the scouts and the
/// camps to send them to (<see cref="ScoutLodgePanel"/>), at the stable the swordsmen who may become riders (<see cref="StablePanel"/>).
/// Each block reads Core and sends one command; none of them decides anything.
/// </summary>
public partial class InspectorPanel
{
    /// <summary>The id of the town hall: the building that holds the charters.</summary>
    public const string TownHallId = "town_hall";

    /// <summary>The charters of the town hall.</summary>
    public CharterPicker Charters { get; private set; } = null!;

    /// <summary>The tavern's rumour and veteran.</summary>
    public TavernPanel Tavern { get; private set; } = null!;

    /// <summary>The scout lodge's scouts and camps.</summary>
    public ScoutLodgePanel Scouts { get; private set; } = null!;

    /// <summary>The stable's riders.</summary>
    public StablePanel Stable { get; private set; } = null!;

    private VBoxContainer BuildLadder()
    {
        var ladder = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Charters = new CharterPicker();
        Tavern = new TavernPanel();
        Scouts = new ScoutLodgePanel();
        Stable = new StablePanel();
        Charters.Bind(() => _host);
        Tavern.Bind(() => _host);
        Scouts.Bind(() => _host);
        Stable.Bind(() => _host);
        ladder.AddChild(Charters);
        ladder.AddChild(Tavern);
        ladder.AddChild(Scouts);
        ladder.AddChild(Stable);
        return ladder;
    }

    private void ShowLadder(Simulation sim, BuildingDef def, Building building, bool own)
    {
        bool finished = own && building.State is BuildingState.Active or BuildingState.Upgrading;
        if (finished && string.Equals(def.Id, TownHallId, StringComparison.Ordinal))
        {
            Charters.Update(sim);
        }
        else
        {
            Charters.Visible = false;
        }

        if (finished)
        {
            Tavern.Update(sim, Selected);
            Scouts.Visible = false;
            Stable.Visible = false;
            if (string.Equals(def.Id, sim.Content.Campaign.Scouting?.Building, StringComparison.Ordinal))
            {
                Scouts.Update(sim, Selected);
            }

            if (string.Equals(def.Id, sim.Content.Combat.Riders?.Building, StringComparison.Ordinal))
            {
                Stable.Update(sim, Selected);
            }

            return;
        }

        Tavern.Visible = false;
        Scouts.Visible = false;
        Stable.Visible = false;
    }
}
