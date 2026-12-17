using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Sim;
using Core.WorldGen;

namespace Core.Jobs;

/// <summary>
/// Step 3a «Ставь прямо на лес» (A1-16): the clearing work. A tree, a rock or a berry bush under a site waiting to start or marked by a
/// clearing order (<see cref="Clearing"/>) is gathered like any node, but before the trade's other nodes and whatever the stock limit
/// says.
/// </summary>
internal static partial class JobRules
{
    /// <summary>
    /// The clearing job for a resident at <paramref name="at"/>: of the nodes of <paramref name="kind"/>'s resource
    /// (<see cref="JobKind.None"/>: any clearable node, the hands work) that are to be cleared, not reserved, not banned for it and not
    /// watched by a hostile fighter, the nodes under the waiting sites first (worked from the site's edge, its footprint is occupied),
    /// then the marked tiles (worked from a tile next to them); the nearest by its walk's goal, ties to the lower tile index. A node
    /// bigger than <see cref="Content.ConstructionBalanceDef.ClearingYieldMax"/> is cut down to it when the job starts (the rest is gone).
    /// False when there is none, no storage takes what it gives, or the walk cannot be planned (the node is banned then).
    /// </summary>
    private static bool TryStartClear(Simulation sim, GameWorld world, EntityId entity, JobKind kind, Spot at, ref ResidentJob job)
    {
        if (world.BlueprintList.Count == 0 && world.ClearOrderList.Count == 0)
        {
            return false;
        }

        var danger = new JobDanger(sim, world, 0, 0, world.Size - 1, world.Size - 1);
        (int Group, int Distance, int Tile) best = (int.MaxValue, int.MaxValue, int.MaxValue);
        int bestGoal = -1;
        foreach (Blueprint blueprint in world.BlueprintList)
        {
            Building site = world.Buildings.Get(blueprint.Building);
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, site), site.Rotation);
            int goal = -2;
            for (int ty = site.Y; ty < site.Y + height && goal != -1; ty++)
            {
                for (int tx = site.X; tx < site.X + width; tx++)
                {
                    if (!IsClearTarget(sim, world, entity, kind, tx, ty, ref danger))
                    {
                        continue;
                    }

                    // The site's edge tile next to the resident's ground (once per site): -1 when nobody of its ground reaches the site.
                    goal = goal == -2 ? JobSearch.ApproachTile(sim.Content, world, site, at.X, at.Y, at.Component) : goal;
                    if (goal < 0)
                    {
                        break;
                    }

                    (int, int, int) key = (0, at.DistanceTo(world, goal), (ty * world.Size) + tx);
                    if (key.CompareTo(best) < 0)
                    {
                        (best, bestGoal) = (key, goal);
                    }
                }
            }
        }

        foreach (int tile in world.ClearOrderList)
        {
            int tx = tile % world.Size;
            int ty = tile / world.Size;
            (int, int, int) key = (1, at.DistanceTo(world, tile), tile);
            if (key.CompareTo(best) < 0 && JobSearch.CanApproach(world.Pathfinder, at.Component, tx, ty) && IsClearTarget(sim, world, entity, kind, tx, ty, ref danger))
            {
                (best, bestGoal) = (key, tile);
            }
        }

        if (bestGoal < 0)
        {
            return false;
        }

        int x = best.Tile % world.Size;
        int y = best.Tile / world.Size;
        JobKind gather = JobKinds.GatherJobFor(world.Tiles.GetEffectiveResource(x, y));
        DefId item = ItemId(sim.Content, GatherDefOf(sim, gather).Item);
        if (Storages.FindNearest(sim, at.X, at.Y, item, entity, DeliveryScope(sim, world, entity, world.Residents.Get(entity), item), out _) == EntityId.None)
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfTile(best.Tile);
        if (!AgentMovement.TryPlan(sim, world, entity, bestGoal, WorkRange, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        if (!world.Reservations.TryReserveAll(entity, [new ReservationRequest(target, default, 1, 1)]))
        {
            return false;
        }

        int amount = world.Tiles.GetEffectiveAmount(x, y);
        int most = sim.Content.Construction.ClearingYieldMax;
        if (amount > most)
        {
            world.Tiles.TakeResource(x, y, amount - most);
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = gather, Phase = JobPhase.ToTarget, Building = EntityId.None, TargetTile = best.Tile, Storage = EntityId.None, GoalTile = bestGoal, WorkLeft = 0 };
        return true;
    }

    // A node on (x, y) the resident may take for clearing: a clearable node of the kind's resource (any for JobKind.None) that is to be
    // cleared, not reserved, not banned for the resident and not watched.
    private static bool IsClearTarget(Simulation sim, GameWorld world, EntityId entity, JobKind kind, int x, int y, ref JobDanger danger)
    {
        ResourceKind node = world.Tiles.GetEffectiveResource(x, y);
        if (!Clearing.IsClearable(node) || (kind != JobKind.None && JobKinds.ResourceOf(kind) != node) || world.Tiles.GetEffectiveAmount(x, y) <= 0)
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfTile((y * world.Size) + x);
        return !world.Reservations.IsReserved(target) && !world.Reservations.IsBanned(entity, target, sim.Tick) && !danger.Watches(x, y);
    }
}
