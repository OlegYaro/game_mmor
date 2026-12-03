using Core.Buildings;
using Core.Content;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The development ladder's block of <see cref="InspectorPanel"/> (wave 4b-4, ADR 0037): at the scout lodge the scouts and the camps
/// to send them to (<see cref="ScoutLodgePanel"/>). It reads Core and sends one command; it decides nothing.
/// </summary>
public partial class InspectorPanel
{
    /// <summary>The scout lodge's scouts and camps.</summary>
    public ScoutLodgePanel Scouts { get; private set; } = null!;

    private VBoxContainer BuildLadder()
    {
        var ladder = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Scouts = new ScoutLodgePanel();
        Scouts.Bind(() => _host);
        ladder.AddChild(Scouts);
        return ladder;
    }

    private void ShowLadder(Simulation sim, BuildingDef def, Building building, bool own)
    {
        Scouts.Visible = false;
        if (own && (building.State is BuildingState.Active or BuildingState.Upgrading)
            && string.Equals(def.Id, sim.Content.Campaign.Scouting?.Building, StringComparison.Ordinal))
        {
            Scouts.Update(sim, Selected);
        }
    }
}
