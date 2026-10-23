using Core.Entities;
using Core.Sim;

namespace Core.Jobs;

/// <summary>What the fight (slice C2, ADR 0014) asks of the job board.</summary>
internal static partial class JobRules
{
    /// <summary>
    /// A resident fights (a soldier engaged an enemy, or it carries out an order): a running job ends in this tick (its
    /// reservations go, a load stays with the resident, an assignment to a building stays), and the resident looks for
    /// work again no earlier than <paramref name="resumeTick"/>. The combat system calls it in every tick of the fight,
    /// so the job board leaves the resident to the fight until it is over.
    /// </summary>
    public static void HoldForCombat(Simulation sim, GameWorld world, EntityId resident, long resumeTick)
    {
        if (!world.Jobs.Has(resident))
        {
            return;
        }

        ref ResidentJob job = ref world.Jobs.Get(resident);
        if (job.Kind != JobKind.None)
        {
            End(sim, world, resident, ref job, "it fights");
        }

        if (job.NextThinkTick < resumeTick)
        {
            job = job with { NextThinkTick = resumeTick, IdleLooks = 0 };
        }
    }
}
