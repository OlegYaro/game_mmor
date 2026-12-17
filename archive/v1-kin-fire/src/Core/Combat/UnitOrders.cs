namespace Core.Combat;

/// <summary>
/// What the player orders the fighters it names (<see cref="Sim.UnitOrderCommand"/>; step 4 wave 4.1: the five orders of command mode in one
/// command — <c>command_move</c>, <c>command_attack</c>, <c>command_hold</c>, <c>command_release</c> and <c>command_follow</c> before). Append
/// only: saves and replays name it by <see cref="UnitOrderNames.Orders"/>.
/// </summary>
public enum UnitOrder : byte
{
    /// <summary>Walk to the tile and hold there, each on its own cell (<see cref="CommandOrders.Move"/>).</summary>
    Move = 0,

    /// <summary>Go for the enemy (<see cref="CommandOrders.Attack"/>).</summary>
    Attack = 1,

    /// <summary>Stand and fight whoever comes (<see cref="CommandOrders.Hold"/>).</summary>
    Hold = 2,

    /// <summary>Drop the order: back to the post and the work (<see cref="CommandOrders.Release"/>).</summary>
    Release = 3,

    /// <summary>Follow the hero (<see cref="CommandOrders.Follow"/>).</summary>
    Follow = 4,

    /// <summary>Step 4, wave 4.5 (Р1): leave the army — a serviceman into the levy's pool, a resident back to work (<see cref="CommandOrders.Disband"/>).</summary>
    Disband = 5,
}

/// <summary>Save names of <see cref="UnitOrder"/> (snake_case, indexed by value, append only).</summary>
public static class UnitOrderNames
{
    /// <summary>Names of <see cref="UnitOrder"/>.</summary>
    public static IReadOnlyList<string> Orders { get; } = ["move", "attack", "hold", "release", "follow", "disband"];
}
