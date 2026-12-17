using Core.Entities;
using Core.Heroes;

namespace Core.Sim;

/// <summary>
/// The pace of a walker on its next movement tick: a straight step costs <see cref="StepTicks"/> walking ticks
/// (<see cref="Mover.StepCost"/>) and the walker adds <see cref="Rate"/> progress units per tick
/// (<see cref="Mover.ProgressPerTick"/> walking, more when sprinting). Trail and road speed-ups are not included.
/// </summary>
/// <param name="StepTicks">Walking ticks of a straight step.</param>
/// <param name="Rate">Progress units per tick.</param>
public readonly record struct WalkPace(int StepTicks, int Rate);

/// <summary>
/// Read-only look one movement tick ahead for presentation (ADR 0010): the renderer moves a creature towards where it will
/// be on the next tick instead of trailing a tick behind. Nothing here changes the simulation.
/// </summary>
public static class WalkPreview
{
    /// <summary>
    /// Where <paramref name="entity"/> will stand after the next movement tick if its path does not change: the exact step
    /// arithmetic of the movement system. False when there is no world or the entity is not walking.
    /// </summary>
    public static bool TryNextPosition(Simulation sim, EntityId entity, out Position next)
    {
        ArgumentNullException.ThrowIfNull(sim);
        next = default;
        return sim.World is { } world && AgentMovement.PreviewNextPosition(sim, world, entity, out next);
    }

    /// <summary>The pace <paramref name="entity"/> walks at on the next tick; false when there is no world or it is not walking.</summary>
    public static bool TryGetPace(Simulation sim, EntityId entity, out WalkPace pace)
    {
        ArgumentNullException.ThrowIfNull(sim);
        pace = default;
        if (sim.World is not { } world || !AgentMovement.TryGetPace(sim, world, entity, out int stepTicks, out int rate))
        {
            return false;
        }

        pace = new WalkPace(stepTicks, rate);
        return true;
    }
}
