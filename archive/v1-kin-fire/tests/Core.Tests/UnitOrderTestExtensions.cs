using Core.Sim;

namespace Core.Tests;

/// <summary>
/// Step 4 wave 4.1: the tests' short way to order a move by column and row now that <see cref="UnitOrderCommand"/> takes a tile index
/// (row × map size + column) in place of <c>command_move</c>'s X and Y.
/// </summary>
internal static class UnitOrderTestExtensions
{
    /// <summary>Enqueues <see cref="UnitOrderCommand.Move"/> of <paramref name="units"/> to (<paramref name="x"/>, <paramref name="y"/>) on the map of <paramref name="sim"/>.</summary>
    public static void EnqueueMove(this Simulation sim, UnitSelection units, int x, int y) => sim.Enqueue(MoveOf(sim, units, x, y));

    /// <summary><see cref="UnitOrderCommand.Move"/> of <paramref name="units"/> to (<paramref name="x"/>, <paramref name="y"/>) on the map of <paramref name="sim"/>.</summary>
    public static UnitOrderCommand MoveOf(Simulation sim, UnitSelection units, int x, int y) => UnitOrderCommand.Move(units, (y * sim.World!.Size) + x);
}
