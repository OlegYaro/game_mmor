namespace Core.Pathfinding;

/// <summary>
/// Which path grid a walker uses (ADR 0014 b): the two sides differ only at gates (a side's own gates are passable,
/// the other side's are breach tiles). Until slice C4 both sides share one grid (<see cref="Sim.GameWorld.PathfinderFor"/>).
/// </summary>
public enum PathSide : byte
{
    /// <summary>The player's side (faction 0): the hero, the residents, the player's soldiers.</summary>
    Player = 0,

    /// <summary>The AI factions' side.</summary>
    Ai = 1,
}

/// <summary>The side of a faction.</summary>
public static class PathSides
{
    /// <summary><see cref="PathSide.Player"/> for faction 0, <see cref="PathSide.Ai"/> for every other.</summary>
    public static PathSide Of(int faction) => faction == 0 ? PathSide.Player : PathSide.Ai;
}
