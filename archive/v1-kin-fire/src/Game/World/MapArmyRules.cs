using Core.Fog;
using Core.Sim;
using Core.Travel;

namespace Game.World;

/// <summary>
/// Which armies the world map shows (step 4, wave 4.9, A3-17, UX-28): the player's own always (the hero's travel, the campaign's trip), a
/// column of the enemy only on a tile the player sees now — the sight of the hero, the watchtowers and the outposts (<see cref="FogState.Visible"/>).
/// No Godot.
/// </summary>
public static class MapArmyRules
{
    /// <summary>The armies <see cref="MapArmies.Of"/> reads that the map draws: the player's, and the columns on visible tiles.</summary>
    public static List<MapArmy> Seen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var shown = new List<MapArmy>();
        if (sim.World is not { } world)
        {
            return shown;
        }

        int size = world.Size;
        foreach (MapArmy army in MapArmies.Of(sim))
        {
            if (army.Kind != MapArmyKind.Enemy || (army.Tile >= 0 && world.Fog.GetState(army.Tile % size, army.Tile / size) == FogState.Visible))
            {
                shown.Add(army);
            }
        }

        return shown;
    }
}
