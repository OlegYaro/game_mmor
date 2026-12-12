using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Siege;

namespace Core.Jobs;

/// <summary>
/// The soldiers' job <see cref="JobKind.Service"/> (24.10.2026, owner's notes after play: guards did any work before a raid; then "they
/// stand and do nothing", archers stood beside their tower; concept rework step 4, wave 4.6, CUT-16: the service teaches nothing — the
/// drill cycles, the skill they raised and the patrol are gone, a soldier grows in battles with its regiment's stars, <see cref="Combat.Veterans"/>).
/// </summary>
/// <remarks>
/// <para>A resident of a soldier's profession (<see cref="WorkPriorities.IsSoldier"/>: guard, archer, spearman) has priority 0 for every other
/// job type, so it takes no ordinary work. Without an alarm it serves at its garrison building:</para>
/// <list type="bullet">
/// <item><b>At the barracks</b> (a barracks, an outpost): it walks to its place, the k-th free tile of the ring around the building's footprint
/// for the k-th member of the crew (so a regiment does not stand on one tile), and stands there round after round
/// (<see cref="CombatBalanceDef.ServiceTicks"/> at base speed). The drill the view shows there is only a sight (<c>AmbientLife</c>).</item>
/// <item><b>At its post</b> (a tower, a raised structure with a ranged garrison, P-65): the archer walks to the foot of the tower, then stands
/// on it: its position becomes the k-th footprint tile of the tower (the tower is +2 high and cannot be walked up from the ground, so the
/// archer is put there, as into a building), where the tower's range bonus counts (<see cref="ISiegeHooks.RangeBonus"/>). Taken off the
/// tower it is put back at the foot (<see cref="StepOffTower"/>); a demolished tower leaves it on the ground where it stood.</item>
/// </list>
/// <para>A soldier not assigned to any garrison has nothing to do: it waits at the center like an idle resident (and fights as its
/// profession's unit). The job holds no reservation and no load; it ends when the building is gone, is not standing (under construction
/// or moving), or the soldier left its crew.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>What a soldier does now (<see cref="JobBoard.DutyOf"/>).</summary>
    internal static SoldierDuty DutyOf(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!world.Residents.TryGet(entity, out Resident resident) || !WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)))
        {
            return SoldierDuty.None;
        }

        if (world.CombatOrders.TryGet(entity, out Combat.CombatOrder order) && order.ByPlayer)
        {
            return SoldierDuty.Post;
        }

        if (resident.State == ResidentState.Defending)
        {
            return SoldierDuty.Defend;
        }

        ResidentJob job = world.Jobs.Get(entity);
        if (job.Kind == JobKind.Service)
        {
            return world.Buildings.TryGet(job.Building, out Building building) && IsTowerPost(sim, building) ? SoldierDuty.Post : SoldierDuty.Service;
        }

        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        return garrison != EntityId.None && world.Buildings.TryGet(garrison, out Building at) && IsTowerPost(sim, at) && IsOnFootprint(sim, entity, at)
            ? SoldierDuty.Post
            : SoldierDuty.Idle;
    }

    /// <summary>
    /// True when <paramref name="building"/> keeps its garrison on top (a tower, P-65): its working level is raised
    /// (<see cref="DefenseDef.Raise"/> above 0) and its garrison's unit shoots.
    /// </summary>
    internal static bool IsTowerPost(Simulation sim, Building building) =>
        SiegeHooks.WorkingLevel(sim.Content, building) is { Defense.Raise: > 0, Garrison: { } garrison }
        && sim.Content.UnitOfProfession(garrison.Profession) is { IsRanged: true };

    /// <summary>
    /// Puts <paramref name="entity"/>, when it stands on a tower (a raised tile of the wall layer of kind tower), on the
    /// ground next to that tower: the passable tile of the ring around the tower's footprint nearest to it (squared
    /// distance, ties to the lower index). Nothing happens off a tower, or when no tile around is free.
    /// </summary>
    internal static void StepOffTower(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!sim.Positions.TryGet(entity, out Position p) || !world.Pathfinder.Grid.Contains(p.TileX, p.TileY))
        {
            return;
        }

        WallTile entry = world.Walls.Layer.At(world.Pathfinder.Grid.Index(p.TileX, p.TileY));
        if (entry.Kind != WallTileKind.Tower || !world.Buildings.TryGet(entry.Owner, out Building tower))
        {
            return;
        }

        int foot = FootTile(sim, world, tower, p.TileX, p.TileY);
        if (foot < 0)
        {
            return;
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        world.Movers.Get(entity) = Mover.Idle;
        sim.Positions.Get(entity) = Simulation.TileCenter(grid.XOf(foot), grid.YOf(foot));
        Log(sim, LogLevel.Info, $"{entity} comes down from tower {entry.Owner}");
    }

    /// <summary>True when <paramref name="entity"/> is in the crew of a standing tower and stands on that tower (its own post).</summary>
    internal static bool IsOnOwnTower(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        return garrison != EntityId.None && TryGetGarrisonGround(sim, world, garrison, out Building tower) && IsTowerPost(sim, tower)
            && IsOnFootprint(sim, entity, tower);
    }

    /// <summary>
    /// The alarm's post of an archer of a tower's crew (P-65): the tile of the tower it stands on, or else it is put on its
    /// post tile of the tower at once (as on arriving there); -1 for anybody else or a tower that is not standing.
    /// </summary>
    internal static int TakeTowerPost(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        if (garrison == EntityId.None || !TryGetGarrisonGround(sim, world, garrison, out Building tower) || !IsTowerPost(sim, tower))
        {
            return -1;
        }

        if (IsOnFootprint(sim, entity, tower))
        {
            return TileOf(sim, world, entity);
        }

        int post = PostTile(sim, world, tower, CrewIndex(world, garrison, entity));
        PassabilityGrid grid = world.Pathfinder.Grid;
        world.Movers.Get(entity) = Mover.Idle;
        sim.Positions.Get(entity) = Simulation.TileCenter(grid.XOf(post), grid.YOf(post));
        Log(sim, LogLevel.Info, $"{entity} takes its post on tower {garrison} for the alarm");
        return post;
    }

    // A soldier of a garrison crew: a tower archer goes to its post, anybody else to its place next to the building.
    private static bool TryStartService(Simulation sim, GameWorld world, EntityId entity, Spot at, ref ResidentJob job)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        if (garrison == EntityId.None || !TryGetGarrisonGround(sim, world, garrison, out Building building))
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, garrison);
        if (world.Reservations.IsBanned(entity, target, sim.Tick))
        {
            return false;
        }

        if (IsTowerPost(sim, building) && IsOnFootprint(sim, entity, building))
        {
            // Already on its tower (back from the alarm or a fight): the post goes on where it stands.
            int tile = TileOf(sim, world, entity);
            job = job with { Kind = JobKind.Service, Phase = JobPhase.Working, Building = garrison, TargetTile = -1, Storage = EntityId.None, GoalTile = tile,
                WorkLeft = sim.Content.Combat.ServiceTicks * JobBoard.BaseSpeedPermille };
            return true;
        }

        int goal = ServiceTile(sim, world, entity, garrison, building, at.Component);
        if (goal < 0 || !AgentMovement.TryPlan(sim, world, entity, goal, 0, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = JobKind.Service, Phase = JobPhase.ToTarget, Building = garrison, TargetTile = -1, Storage = EntityId.None, GoalTile = goal, WorkLeft = 0 };
        return true;
    }

    // Arrived: a tower archer is put on its post on the tower, anybody else begins its round at its place.
    private static void ArriveService(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        Building building = world.Buildings.Get(job.Building);
        if (IsTowerPost(sim, building))
        {
            int post = PostTile(sim, world, building, CrewIndex(world, job.Building, entity));
            PassabilityGrid grid = world.Pathfinder.Grid;
            world.Movers.Get(entity) = Mover.Idle;
            sim.Positions.Get(entity) = Simulation.TileCenter(grid.XOf(post), grid.YOf(post));
            job = job with { GoalTile = post };
            Log(sim, LogLevel.Info, $"{entity} takes its post on tower {job.Building}");
        }

        // A job saved by an older build on its patrol (a waypoint's number) serves where it stands from now on.
        job = job with { Phase = JobPhase.Working, TargetTile = -1, WorkLeft = sim.Content.Combat.ServiceTicks * JobBoard.BaseSpeedPermille };
    }

    // A round of the service is over: the next one begins where it stands. The service teaches nothing (CUT-16).
    private static void FinishServiceRound(Simulation sim, ref ResidentJob job) =>
        job = job with { TargetTile = -1, WorkLeft = sim.Content.Combat.ServiceTicks * JobBoard.BaseSpeedPermille };

    // The ground tile (not raised) of the ring around `tower` nearest to (x, y) (squared distance, ties to the lower index); -1 for none.
    private static int FootTile(Simulation sim, GameWorld world, Building tower, int x, int y)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, tower), tower.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        WallLayer layer = world.Walls.Layer;
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int ty = tower.Y - 1; ty <= tower.Y + height; ty++)
        {
            for (int tx = tower.X - 1; tx <= tower.X + width; tx++)
            {
                bool ring = tx == tower.X - 1 || tx == tower.X + width || ty == tower.Y - 1 || ty == tower.Y + height;
                long dx = tx - x;
                long dy = ty - y;
                long distance = (dx * dx) + (dy * dy);
                if (ring && distance < bestDistance && grid.Contains(tx, ty) && grid.IsPassable(tx, ty) && layer.RaiseAt(tx, ty) == 0)
                {
                    (best, bestDistance) = (grid.Index(tx, ty), distance);
                }
            }
        }

        return best;
    }

    // The k-th tile of the tower's footprint (row by row; more archers than tiles share them in turn).
    private static int PostTile(Simulation sim, GameWorld world, Building tower, int k)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, tower), tower.Rotation);
        int n = k % (width * height);
        return ((tower.Y + (n / width)) * world.Size) + tower.X + (n % width);
    }

    // True when `entity` stands on the footprint of `building`.
    private static bool IsOnFootprint(Simulation sim, EntityId entity, Building building)
    {
        if (!sim.Positions.TryGet(entity, out Position p))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        return p.TileX >= building.X && p.TileX < building.X + width && p.TileY >= building.Y && p.TileY < building.Y + height;
    }

    // The place of `entity` in the crew of `garrison` (0 when it is not in it).
    private static int CrewIndex(GameWorld world, EntityId garrison, EntityId entity)
    {
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, garrison);
        for (int k = 0; k < crew.Count; k++)
        {
            if (crew[k] == entity)
            {
                return k;
            }
        }

        return 0;
    }

    private static int TileOf(Simulation sim, GameWorld world, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        return world.Pathfinder.Grid.Index(p.TileX, p.TileY);
    }

    // A garrison building of the player's settlement that stands (active, or upgrading with its old level).
    private static bool TryGetGarrisonGround(Simulation sim, GameWorld world, EntityId entity, out Building building) =>
        world.Buildings.TryGet(entity, out building) && building.Settlement == Building.PlayerSettlement
        && building.State is BuildingState.Active or BuildingState.Upgrading && WorkCrews.TryGetGarrison(sim.Content, building, out _, out _);

    // True while the service of `entity` may go on: the building is a garrison ground and the soldier is in its crew.
    private static bool IsServiceValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job) =>
        TryGetGarrisonGround(sim, world, job.Building, out _) && world.Crews.TryGet(job.Building, out WorkCrew crew) && crew.Contains(entity);

    // The shape of a saved service: walking or working, no load, at a garrison ground (a waypoint's number of an older build's patrol is
    // still read: the service goes on where the soldier stands).
    private static bool IsServiceShapeValid(Simulation sim, GameWorld world, ResidentJob job, Resident resident) =>
        job.Phase is JobPhase.ToTarget or JobPhase.Working && job.TargetTile >= -1 && job.TargetTile < world.Size * world.Size && job.CarryCount == 0
        && TryGetGarrisonGround(sim, world, job.Building, out _) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession));

    // The k-th member's tile of the ring around the footprint (passable, in the soldier's connectivity component), row by row;
    // with more members than such tiles they share them in turn. -1 when the ring has none.
    private static int ServiceTile(Simulation sim, GameWorld world, EntityId entity, EntityId garrison, Building building, int component)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        var tiles = new List<int>();
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                if (ring && grid.Contains(x, y) && grid.IsPassable(x, y) && world.Pathfinder.Connectivity.GetComponent(grid.Index(x, y)) == component)
                {
                    tiles.Add(grid.Index(x, y));
                }
            }
        }

        if (tiles.Count == 0)
        {
            return -1;
        }

        return tiles[CrewIndex(world, garrison, entity) % tiles.Count];
    }
}
