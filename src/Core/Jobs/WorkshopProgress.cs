using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>Progress of the workshop cycle that is closest to its end (M3b, FR-ECO-02).</summary>
/// <param name="Permille">Part of the cycle done, 0 to 1000.</param>
/// <param name="TicksLeft">Ticks until the cycle ends at the worker's current speed (at least 1).</param>
public readonly record struct CycleProgress(int Permille, int TicksLeft);

/// <summary>
/// Read-only query for the UI: how far the production of a workshop has got. Derived from the residents' job timers
/// (<see cref="ResidentJob.WorkLeft"/>), so it holds no state of its own.
/// </summary>
public static class WorkshopProgress
{
    private const int Permille = 1000;

    /// <summary>
    /// Progress of the running cycle of <paramref name="workshop"/> (the worker closest to finishing when several work),
    /// or null when nobody runs a cycle there now.
    /// </summary>
    public static CycleProgress? Of(Simulation sim, EntityId workshop)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Workshops.TryGet(workshop, out Workshop shop) || !world.Buildings.TryGet(workshop, out Building building))
        {
            return null;
        }

        RecipeDef recipe = sim.Content.Get<RecipeDef>(shop.Recipe);
        long total = (long)recipe.CycleTicks * JobBoard.BaseSpeedPermille;
        CycleProgress? best = null;
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            ResidentJob job = jobs[i];
            if (job is not { Kind: JobKind.Craft, Phase: JobPhase.Working } || job.Building != workshop || !world.Residents.TryGet(owners[i], out Resident resident))
            {
                continue;
            }

            long left = Math.Clamp(job.WorkLeft, 0, total);
            int speed = JobRules.CraftSpeedPermille(sim, resident, building, recipe);
            var candidate = new CycleProgress(
                (int)((total - left) * Permille / total),
                (int)Math.Max(1, (left + speed - 1) / speed));
            if (best is not { } current || candidate.TicksLeft < current.TicksLeft)
            {
                best = candidate;
            }
        }

        return best;
    }
}
