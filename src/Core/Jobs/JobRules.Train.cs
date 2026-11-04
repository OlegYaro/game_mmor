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
/// The soldiers' job <see cref="JobKind.Train"/> (24.10.2026, owner's notes after play: guards did any work before a raid;
/// then "they stand and do nothing", archers stood beside their tower).
/// </summary>
/// <remarks>
/// <para>A resident of a soldier's profession (<see cref="WorkPriorities.IsSoldier"/>: guard, archer) has priority 0 for
/// every other job type, so it takes no ordinary work. What it does depends on its garrison building:</para>
/// <list type="bullet">
/// <item><b>Drill</b> (barracks, outpost): it walks to its drill tile, the k-th free tile of the ring around the building's
/// footprint for the k-th member of the crew (so a squad does not stand on one tile), and trains there cycle after cycle
/// (<see cref="CombatBalanceDef.TrainCycleTicks"/> at base speed, slowed by a food shortage like any work).</item>
/// <item><b>Patrol</b> (barracks only, P-67): of every <see cref="SoldierRulesDef.DrillCycles"/> +
/// <see cref="SoldierRulesDef.PatrolCycles"/> training cycles of the clock (<c>tick / trainCycleTicks</c>, shifted by the
/// soldier's place in the crew, so the crew takes turns) the last <see cref="SoldierRulesDef.PatrolCycles"/> are patrol: the
/// soldier walks from waypoint to waypoint of <see cref="PatrolRoute"/> (points evenly around the territory border, the
/// gates, towers and outposts, clockwise from the north) and stands <see cref="SoldierRulesDef.PatrolStopTicks"/> at each.
/// Every <see cref="SoldierRulesDef.PatrolStopsPerCycle"/>-th stop of a patrol counts as one training cycle, so the
/// skill grows more slowly than at drill. The job's <see cref="ResidentJob.TargetTile"/> is the stop's number in this patrol
/// (−1 at drill or at a post) and its <see cref="ResidentJob.GoalTile"/> the waypoint, the next one follows it on the route:
/// the patrol needs no saved field of its own.</item>
/// <item><b>Post</b> (a tower, a raised structure with a ranged garrison, P-65): the archer walks to the foot of the tower,
/// then stands on it: its position becomes the k-th footprint tile of the tower (the tower is +2 high and cannot be walked up
/// from the ground, so the archer is put there, as into a building), where the tower's range bonus counts
/// (<see cref="ISiegeHooks.RangeBonus"/>). Taken off the tower it is put back at the foot (<see cref="StepOffTower"/>); a
/// demolished tower leaves it on the ground where it stood.</item>
/// </list>
/// <para>Every <see cref="CombatBalanceDef.TrainCyclesPerLevel"/> counted cycles (<see cref="CombatBalanceDef.PostCyclesPerLevel"/>
/// for a shooter at its post) the profession's skill grows by one, up to <see cref="CombatBalanceDef.TrainSkillCap"/>; the
/// cycles are counted in <see cref="Resident.TrainCycles"/> and kept over interruptions (a fight, the alarm, a save).</para>
/// <para>A soldier not assigned to any garrison has nothing to do: it waits at the center like an idle resident (and fights
/// as its profession's unit). The job holds no reservation and no load; it ends when the building is gone, is not standing
/// (under construction or moving), or the soldier left its crew.</para>
/// </remarks>
internal static partial class JobRules
{
    // Rings searched around a patrol point on the border for a tile the soldier can walk to.
    private const int PatrolSnapRings = 6;

    // The stop number of a patrol wraps at this many counted cycles (it stays a small number, below any map's tile count,
    // and the wrap keeps the count exact: a multiple of stopsPerCycle).
    private const int PatrolWrapCycles = 16;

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
        if (job.Kind == JobKind.Haul)
        {
            return SoldierDuty.Haul;
        }

        if (job.Kind == JobKind.Train)
        {
            return job.TargetTile >= 0 ? SoldierDuty.Patrol
                : world.Buildings.TryGet(job.Building, out Building building) && IsTowerPost(sim, building) ? SoldierDuty.Post
                : SoldierDuty.Drill;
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
        return garrison != EntityId.None && TryGetTrainingGround(sim, world, garrison, out Building tower) && IsTowerPost(sim, tower)
            && IsOnFootprint(sim, entity, tower);
    }

    /// <summary>
    /// The alarm's post of an archer of a tower's crew (P-65): the tile of the tower it stands on, or else it is put on its
    /// post tile of the tower at once (as on arriving there); -1 for anybody else or a tower that is not standing.
    /// </summary>
    internal static int TakeTowerPost(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        if (garrison == EntityId.None || !TryGetTrainingGround(sim, world, garrison, out Building tower) || !IsTowerPost(sim, tower))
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

    // A soldier of a garrison crew: a tower archer goes to its post, a barracks soldier on patrol to its first waypoint,
    // anybody else to its drill tile next to the building.
    private static bool TryStartTrain(Simulation sim, GameWorld world, EntityId entity, Spot at, ref ResidentJob job)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        if (garrison == EntityId.None || !TryGetTrainingGround(sim, world, garrison, out Building building))
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, garrison);
        if (world.Reservations.IsBanned(entity, target, sim.Tick))
        {
            return false;
        }

        int k = CrewIndex(world, garrison, entity);
        if (IsTowerPost(sim, building) && IsOnFootprint(sim, entity, building))
        {
            // Already on its tower (back from the alarm or a fight): the post goes on where it stands.
            int tile = TileOf(sim, world, entity);
            job = job with { Kind = JobKind.Train, Phase = JobPhase.Working, Building = garrison, TargetTile = -1, Storage = EntityId.None, GoalTile = tile,
                WorkLeft = sim.Content.Combat.TrainCycleTicks * JobBoard.BaseSpeedPermille };
            return true;
        }

        if (PatrolsNow(sim, building, k) && TryPatrol(sim, world, entity, garrison, -1, 0, at.Component, k, ref job))
        {
            return true;
        }

        int goal = DrillTile(sim, world, entity, garrison, building, at.Component);
        if (goal < 0 || !AgentMovement.TryPlan(sim, world, entity, goal, 0, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = JobKind.Train, Phase = JobPhase.ToTarget, Building = garrison, TargetTile = -1, Storage = EntityId.None, GoalTile = goal, WorkLeft = 0 };
        return true;
    }

    // Arrived: a tower archer is put on its post on the tower, a patrol stands at its waypoint, a drill begins its cycle.
    private static void ArriveTrain(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        if (job.TargetTile >= 0)
        {
            job = job with { Phase = JobPhase.Working, WorkLeft = balance.SoldierRules.PatrolStopTicks * JobBoard.BaseSpeedPermille };
            return;
        }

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

        job = job with { Phase = JobPhase.Working, WorkLeft = balance.TrainCycleTicks * JobBoard.BaseSpeedPermille };
    }

    // A training cycle or a patrol stop is done: the cycle counts towards the next skill level (below the cap), then the
    // next cycle, the next waypoint, or the turn from drill to patrol and back.
    private static void FinishTrainCycle(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        SoldierRulesDef rules = balance.SoldierRules;
        Building building = world.Buildings.Get(job.Building);
        int k = CrewIndex(world, job.Building, entity);
        int component = ComponentOf(sim, world, entity);
        if (job.TargetTile >= 0)
        {
            int stops = job.TargetTile + 1;
            if (stops % rules.PatrolStopsPerCycle == 0)
            {
                CountTrainCycle(sim, world, entity, atPost: false);
            }

            if (PatrolsNow(sim, building, k)
                && TryPatrol(sim, world, entity, job.Building, job.GoalTile, stops % (rules.PatrolStopsPerCycle * PatrolWrapCycles), component, k, ref job))
            {
                return;
            }

            int drill = DrillTile(sim, world, entity, job.Building, building, component);
            if (drill >= 0 && AgentMovement.TryPlan(sim, world, entity, drill, 0, sprint: false, out Mover back))
            {
                world.Movers.Get(entity) = back;
                job = job with { Phase = JobPhase.ToTarget, TargetTile = -1, GoalTile = drill, WorkLeft = 0 };
                return;
            }

            End(sim, world, entity, ref job, "the patrol is over and its drill tile cannot be reached");
            return;
        }

        bool tower = IsTowerPost(sim, building);
        CountTrainCycle(sim, world, entity, atPost: tower);
        if (!tower && PatrolsNow(sim, building, k)
            && TryPatrol(sim, world, entity, job.Building, -1, 0, component, k, ref job))
        {
            return;
        }

        job = job with { WorkLeft = balance.TrainCycleTicks * JobBoard.BaseSpeedPermille };
    }

    /// <summary>
    /// A soldier at a post the player gave (a <see cref="Combat.CombatOrder.ByPlayer"/> hold, 25.10.2026): it does not drill,
    /// but every <see cref="CombatBalanceDef.TrainCycleTicks"/> since the order count as one cycle at the post's rate
    /// (<see cref="CombatBalanceDef.PostCyclesPerLevel"/>). Called by the combat system for every such fighter; nothing for
    /// anybody who is no soldier, on any other tick, or on the tick of the order itself.
    /// </summary>
    internal static void CountPostCycle(Simulation sim, GameWorld world, EntityId entity, long issuedTick)
    {
        long held = sim.Tick - issuedTick;
        if (held <= 0 || held % sim.Content.Combat.TrainCycleTicks != 0 || !world.Residents.TryGet(entity, out Resident resident)
            || !WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)))
        {
            return;
        }

        CountTrainCycle(sim, world, entity, atPost: true);
    }

    // One counted cycle: the profession's skill grows every few of them (fewer at drill and patrol, more at a post: on a
    // tower or where the player put it), up to the cap.
    private static void CountTrainCycle(Simulation sim, GameWorld world, EntityId entity, bool atPost)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        ref Resident resident = ref world.Residents.Get(entity);
        ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);
        int skill = SkillIndex(profession.Skill); // the data's skill pattern makes it known
        int level = skill < 0 ? SkillSet.MaxLevel : resident.Skills.Get(skill);
        if (level >= Math.Min(balance.TrainSkillCap, SkillSet.MaxLevel))
        {
            return;
        }

        int cycles = resident.TrainCycles + 1 + Math.Max(0, Heroes.ChiefRules.Effect(sim, TalentEffects.TrainCycles)); // wave 5a: drill
        int perLevel = atPost ? balance.PostCyclesPerLevel : balance.TrainCyclesPerLevel;
        if (cycles >= perLevel)
        {
            resident = resident with { Skills = resident.Skills.With(skill, level + 1), TrainCycles = 0 };
            Log(sim, LogLevel.Info, $"{entity} trained {profession.Skill} up to {level + 1}");
        }
        else
        {
            resident = resident with { TrainCycles = cycles };
        }
    }

    // True when the k-th soldier of `building`'s crew patrols now: a barracks (no outpost, no tower; its guards and its
    // archers alike, 25.10.2026) and the patrol part of its turn on the clock of training cycles.
    private static bool PatrolsNow(Simulation sim, Building building, int k)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        SoldierRulesDef rules = balance.SoldierRules;
        if (rules.PatrolCycles == 0 || IsTowerPost(sim, building) || Outposts.IsOutpost(Construction.DefOf(sim.Content, building))
            || !WorkCrews.TryGetGarrison(sim.Content, building, out _, out _))
        {
            return false;
        }

        long turn = rules.DrillCycles + rules.PatrolCycles;
        return ((sim.Tick / balance.TrainCycleTicks) + k) % turn >= rules.DrillCycles;
    }

    // Starts (`after` = -1: at the waypoint NearestStop picks) or goes on with (`after`: the waypoint it stood at) the patrol
    // of soldier k as its stop number `ordinal`; false when there is no route or no waypoint can be reached.
    private static bool TryPatrol(Simulation sim, GameWorld world, EntityId entity, EntityId garrison, int after, int ordinal, int component, int k,
        ref ResidentJob job)
    {
        if (component == ConnectivityMap.NoComponent)
        {
            return false;
        }

        IReadOnlyList<int> route = PatrolRoute(sim, world, component);
        int next = -1;
        for (int i = 0; after >= 0 && i < route.Count && next < 0; i++)
        {
            next = route[i] == after ? i + 1 : -1;
        }

        return route.Count > 0 && TryPatrolTo(sim, world, entity, garrison, route, next >= 0 ? next : NearestStop(sim, entity, world, route, k), ordinal, ref job);
    }

    // Walks to waypoint `stop` (modulo the route), or the next ones when it stands there already or cannot get there (a few
    // tries), as the patrol's stop number `ordinal`; false when none of them can be reached.
    private static bool TryPatrolTo(Simulation sim, GameWorld world, EntityId entity, EntityId garrison, IReadOnlyList<int> route, int stop, int ordinal,
        ref ResidentJob job)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        Position p = sim.Positions.Get(entity);
        for (int tries = 0; tries < Math.Min(route.Count, 3); tries++)
        {
            int index = (stop + tries) % route.Count;
            int goal = route[index];
            if (AgentMovement.Distance(p.TileX, p.TileY, grid.XOf(goal), grid.YOf(goal)) <= WorkRange
                || !AgentMovement.TryPlan(sim, world, entity, goal, 0, sprint: false, out Mover mover))
            {
                continue;
            }

            world.Movers.Get(entity) = mover;
            job = job with { Kind = JobKind.Train, Phase = JobPhase.ToTarget, Building = garrison, TargetTile = ordinal, Storage = EntityId.None, GoalTile = goal, WorkLeft = 0 };
            return true;
        }

        return false;
    }

    // The waypoint a soldier starts its patrol at: the one nearest to it (Chebyshev, ties to the lower index), shifted by
    // its place in the crew so the soldiers of one turn spread over the route.
    private static int NearestStop(Simulation sim, EntityId entity, GameWorld world, IReadOnlyList<int> route, int k)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        Position p = sim.Positions.Get(entity);
        int best = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < route.Count; i++)
        {
            int distance = AgentMovement.Distance(p.TileX, p.TileY, grid.XOf(route[i]), grid.YOf(route[i]));
            if (distance < bestDistance)
            {
                (best, bestDistance) = (i, distance);
            }
        }

        return (best + k) % route.Count;
    }

    /// <summary>
    /// The patrol route of the player's settlement for soldiers of connectivity <paramref name="component"/> (P-67):
    /// <see cref="SoldierRulesDef.PatrolBorderPoints"/> points evenly around the circle <see cref="SoldierRulesDef.PatrolInsetTiles"/>
    /// inside the territory border (pulled onto the map at its edge, then moved to the nearest tile the soldier can walk to,
    /// ring by ring, row by row), and
    /// for every standing gate, tower and outpost of the player the tile of the ring around it nearest to the center that
    /// the soldier can walk to; ordered clockwise from the north around the center (ties to the lower tile), without
    /// repeats. Empty without a center. Integers only: the border circle is the midpoint circle.
    /// </summary>
    internal static IReadOnlyList<int> PatrolRoute(Simulation sim, GameWorld world, int component)
    {
        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return [];
        }

        SoldierRulesDef rules = sim.Content.Combat.SoldierRules;
        PassabilityGrid grid = world.Pathfinder.Grid;
        int cx = territory.CenterX;
        int cy = territory.CenterY;
        var points = new List<(long Angle, int Tile)>();
        if (WallRoute(sim, world, component, cx, cy, rules.PatrolBorderPoints) is { Count: > 0 } walls)
        {
            return walls;
        }

        int radius = Math.Max(1, territory.Radius - rules.PatrolInsetTiles);
        List<(int X, int Y)> circle = Circle(radius);
        for (int i = 0; i < rules.PatrolBorderPoints && circle.Count > 0; i++)
        {
            // A point beyond the map's edge (a small map, a settlement near the edge) is pulled onto it.
            (int dx, int dy) = circle[(int)((long)i * circle.Count / rules.PatrolBorderPoints)];
            int tile = Snap(world, Math.Clamp(cx + dx, 0, grid.Size - 1), Math.Clamp(cy + dy, 0, grid.Size - 1), component);
            if (tile >= 0)
            {
                points.Add((Angle(grid.XOf(tile) - cx, grid.YOf(tile) - cy), tile));
            }
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement || building.State is not (BuildingState.Active or BuildingState.Upgrading))
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, building);
            bool waypoint = Outposts.IsOutpost(def) || SiegeHooks.WorkingLevel(sim.Content, building)?.Defense?.Kind is "gate" or "tower";
            int tile = waypoint ? InnerRingTile(sim, world, building, cx, cy, component) : -1;
            if (tile >= 0)
            {
                points.Add((Angle(grid.XOf(tile) - cx, grid.YOf(tile) - cy), tile));
            }
        }

        points.Sort((a, b) => a.Angle != b.Angle ? a.Angle.CompareTo(b.Angle) : a.Tile.CompareTo(b.Tile));
        var route = new List<int>(points.Count);
        foreach ((_, int tile) in points)
        {
            if (!route.Contains(tile))
            {
                route.Add(tile);
            }
        }

        return route;
    }

    // 25.10.2026 (owner's decision «солдаты ходят по стенам»): with wall or tower tops of the player the soldier can walk to
    // (SiegeHooks.DefenderPosts: up the stairs, in its connectivity component), the patrol walks along them instead of the
    // ground: `points` tops evenly spaced along them clockwise from the north around the center, plus one top of every tower
    // (its first clockwise), without repeats, clockwise. Empty without such tops.
    private static List<int> WallRoute(Simulation sim, GameWorld world, int component, int cx, int cy, int points)
    {
        IReadOnlyList<int> tops = world.SiegeHooks.DefenderPosts(sim, Building.PlayerSettlement, Raids.CompassDirection.North);
        int size = world.Size;
        var walkable = new List<(long Angle, int Tile)>();
        foreach (int tile in tops)
        {
            if (world.Pathfinder.Connectivity.GetComponent(tile) == component)
            {
                walkable.Add((Angle((tile % size) - cx, (tile / size) - cy), tile));
            }
        }

        if (walkable.Count == 0)
        {
            return [];
        }

        walkable.Sort((a, b) => a.Angle != b.Angle ? a.Angle.CompareTo(b.Angle) : a.Tile.CompareTo(b.Tile));
        var chosen = new HashSet<int>();
        int n = Math.Max(1, Math.Min(points, walkable.Count));
        for (int i = 0; i < n; i++)
        {
            chosen.Add(walkable[(int)((long)i * walkable.Count / n)].Tile);
        }

        var towers = new HashSet<EntityId>();
        WallLayer layer = world.Walls.Layer;
        foreach ((_, int tile) in walkable)
        {
            WallTile entry = layer.At(tile);
            if (entry.Kind == WallTileKind.Tower && towers.Add(entry.Owner))
            {
                chosen.Add(tile);
            }
        }

        return [.. walkable.Where(w => chosen.Contains(w.Tile)).Select(w => w.Tile)];
    }

    // The tiles of the midpoint circle of `radius` around (0, 0), clockwise from the north (ties to the lower offset). A pure
    // function of the radius, so it is kept once computed (a cache of geometry, not state).
    private static List<(int X, int Y)> Circle(int radius)
    {
        lock (_circles)
        {
            if (_circles.TryGetValue(radius, out List<(int X, int Y)>? known))
            {
                return known;
            }
        }

        List<(int X, int Y)> circle = BuildCircle(radius);
        lock (_circles)
        {
            _circles[radius] = circle;
        }

        return circle;
    }

    private static readonly Dictionary<int, List<(int X, int Y)>> _circles = [];

    private static List<(int X, int Y)> BuildCircle(int radius)
    {
        var tiles = new HashSet<(int X, int Y)>();
        int x = radius;
        int y = 0;
        int error = 1 - radius;
        while (x >= y)
        {
            foreach ((int px, int py) in new[] { (x, y), (y, x), (-y, x), (-x, y), (-x, -y), (-y, -x), (y, -x), (x, -y) })
            {
                tiles.Add((px, py));
            }

            y++;
            if (error < 0)
            {
                error += (2 * y) + 1;
            }
            else
            {
                x--;
                error += (2 * (y - x)) + 1;
            }
        }

        var ordered = tiles.ToList();
        ordered.Sort((a, b) =>
        {
            long da = Angle(a.X, a.Y);
            long db = Angle(b.X, b.Y);
            return da != db ? da.CompareTo(db) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X);
        });
        return ordered;
    }

    // A pseudo-angle of (dx, dy) clockwise from the north (dy < 0), 0 to 4 000 000: the "diamond angle", integers only.
    private static long Angle(long dx, long dy)
    {
        const long Quarter = 1_000_000;
        long sum = Math.Abs(dx) + Math.Abs(dy);
        if (sum == 0)
        {
            return 0;
        }

        if (dx >= 0 && dy < 0)
        {
            return dx * Quarter / sum;
        }

        if (dx > 0)
        {
            return Quarter + (dy * Quarter / sum);
        }

        return dy > 0 ? (2 * Quarter) + (-dx * Quarter / sum) : (3 * Quarter) + (-dy * Quarter / sum);
    }

    // The nearest tile to (x, y) the soldier can walk to (passable, in `component`), ring by ring, row by row; -1 for none.
    private static int Snap(GameWorld world, int x, int y, int component)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        for (int ring = 0; ring <= PatrolSnapRings; ring++)
        {
            for (int ty = y - ring; ty <= y + ring; ty++)
            {
                for (int tx = x - ring; tx <= x + ring; tx++)
                {
                    if (AgentMovement.Distance(tx, ty, x, y) == ring && grid.Contains(tx, ty) && grid.IsPassable(tx, ty)
                        && world.Pathfinder.Connectivity.GetComponent(grid.Index(tx, ty)) == component)
                    {
                        return grid.Index(tx, ty);
                    }
                }
            }
        }

        return -1;
    }

    // The tile of the ring around `building` nearest to (cx, cy) that the soldier can walk to (squared distance, ties to the
    // lower index); -1 for none.
    private static int InnerRingTile(Simulation sim, GameWorld world, Building building, int cx, int cy, int component)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                long dx = x - cx;
                long dy = y - cy;
                long distance = (dx * dx) + (dy * dy);
                if (ring && distance < bestDistance && grid.Contains(x, y) && grid.IsPassable(x, y)
                    && world.Pathfinder.Connectivity.GetComponent(grid.Index(x, y)) == component)
                {
                    (best, bestDistance) = (grid.Index(x, y), distance);
                }
            }
        }

        return best;
    }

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

    // The connectivity component of the tile `entity` stands on (NoComponent off the grid).
    private static int ComponentOf(Simulation sim, GameWorld world, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        PassabilityGrid grid = world.Pathfinder.Grid;
        return grid.Contains(p.TileX, p.TileY) ? world.Pathfinder.Connectivity.GetComponent(grid.Index(p.TileX, p.TileY)) : ConnectivityMap.NoComponent;
    }

    // A garrison building of the player's settlement that stands (active, or upgrading with its old level).
    private static bool TryGetTrainingGround(Simulation sim, GameWorld world, EntityId entity, out Building building) =>
        world.Buildings.TryGet(entity, out building) && building.Settlement == Building.PlayerSettlement
        && building.State is BuildingState.Active or BuildingState.Upgrading && WorkCrews.TryGetGarrison(sim.Content, building, out _, out _);

    // True while the training job of `entity` may go on: the building is a training ground and the soldier is in its crew.
    private static bool IsTrainingValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job) =>
        TryGetTrainingGround(sim, world, job.Building, out _) && world.Crews.TryGet(job.Building, out WorkCrew crew) && crew.Contains(entity);

    // The shape of a saved training job: walking or working, no load, a drill/post (-1) or a waypoint index, at a training ground.
    private static bool IsTrainShapeValid(Simulation sim, GameWorld world, ResidentJob job, Resident resident) =>
        job.Phase is JobPhase.ToTarget or JobPhase.Working && job.TargetTile >= -1 && job.TargetTile < world.Size * world.Size && job.CarryCount == 0
        && TryGetTrainingGround(sim, world, job.Building, out _) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession));

    // The k-th member's tile of the ring around the footprint (passable, in the soldier's connectivity component), row by row;
    // with more members than such tiles they share them in turn. -1 when the ring has none.
    private static int DrillTile(Simulation sim, GameWorld world, EntityId entity, EntityId garrison, Building building, int component)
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
