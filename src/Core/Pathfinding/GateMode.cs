namespace Core.Pathfinding;

/// <summary>
/// How a path search treats the whole gates of the other side (iteration 2, Б5, 03_combat_design §7.3, ADR 0033).
/// </summary>
public enum GateMode : byte
{
    /// <summary>As before: such a gate is a breach tile with its price; the walker stops in front of it and strikes it.</summary>
    Open = 0,

    /// <summary>
    /// The gate is shut: the way goes around it, over a ladder, the stairs or a jump down, or there is none. Everyone of an
    /// assault but the role «gate» walks so (the carrier does not leave its ladder for the gate, a retreat does not hang at it).
    /// </summary>
    Closed = 1,
}
