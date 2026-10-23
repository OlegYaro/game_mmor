using Core.Entities;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The player's orders in command mode (FR-WAR-02, FR-WAR-14, <c>docs/research/command-mode.md</c>). Slice C5 carries
/// them out (a cell per fighter in a spiral, skipping foreign and dead ids with an event, at most
/// <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>); in this build every order is turned down with
/// <see cref="CombatEventKind.CommandRejected"/> (<see cref="CombatEvent.NotImplementedYet"/>).
/// </summary>
public static class CommandOrders
{
    /// <summary>Executes <see cref="CommandMoveCommand"/>.</summary>
    internal static void Move(Simulation sim, UnitSelection units, int x, int y) =>
        M4CommandOutcome.NotYet(sim, CommandMoveCommand.KindName, "C5", $"{units.Count} units to {x},{y}");

    /// <summary>Executes <see cref="CommandAttackCommand"/>.</summary>
    internal static void Attack(Simulation sim, UnitSelection units, EntityId target) =>
        M4CommandOutcome.NotYet(sim, CommandAttackCommand.KindName, "C5", $"{units.Count} units at {target}");

    /// <summary>Executes <see cref="CommandHoldCommand"/>.</summary>
    internal static void Hold(Simulation sim, UnitSelection units) =>
        M4CommandOutcome.NotYet(sim, CommandHoldCommand.KindName, "C5", $"{units.Count} units");

    /// <summary>Executes <see cref="CommandReleaseCommand"/>.</summary>
    internal static void Release(Simulation sim, UnitSelection units) =>
        M4CommandOutcome.NotYet(sim, CommandReleaseCommand.KindName, "C5", $"{units.Count} units");

    /// <summary>Executes <see cref="CommandFollowCommand"/>.</summary>
    internal static void Follow(Simulation sim, UnitSelection units) =>
        M4CommandOutcome.NotYet(sim, CommandFollowCommand.KindName, "C5", $"{units.Count} units");
}
