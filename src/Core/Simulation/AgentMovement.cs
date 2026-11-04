using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;

namespace Core.Sim;

/// <summary>How one tick of walking ended for an agent (<see cref="AgentMovement.Advance"/>).</summary>
internal enum WalkOutcome : byte
{
    /// <summary>Still on the way (or idle: nothing to do).</summary>
    Walking = 0,

    /// <summary>Reached the goal (or got within range of it); the mover is idle now.</summary>
    Arrived = 1,

    /// <summary>The way is blocked and no new path leaves the current tile; the mover is idle now.</summary>
    Blocked = 2,
}

/// <summary>
/// Walking shared by every agent with a <see cref="Mover"/> (the hero, residents; ADR 0003, ADR 0009): planning a path,
/// one tick along it, replanning in front of a blocked tile and at the end of a partial path, and the wider search
/// after a stall. Stateless: the walking state is the <see cref="Mover"/>, the agent's position its <see cref="Position"/>.
/// </summary>
/// <remarks>
/// <para>Paths are planned synchronously with a node limit (<see cref="NodeLimit"/>), so no search queue has to be
/// saved: the planned path is part of the <see cref="Mover"/>, which is in the hash and the save. A search that runs out
/// of nodes gives a partial path; at its end the walker plans again from where it stands. A search that stalls (the
/// partial path is the start alone) runs once more over the whole map (<see cref="FindPath"/>).</para>
/// <para>Speed: a step costs <c>stepTicks × 1000</c> progress units straight and ×1.4 diagonal (<see cref="Mover.StepCost"/>),
/// times the trail or road permille of the tile stepped onto (<see cref="StepCost"/>); walking adds
/// <see cref="Mover.ProgressPerTick"/> per tick, sprinting more. The agent's rules pick the step ticks and the rate and
/// react to the <see cref="WalkOutcome"/>.</para>
/// <para>Trampling (FR-WORLD-15): every finished step onto a tile raises that tile's walk counter (<see cref="Tiles.TileChanges"/>).</para>
/// </remarks>
internal static class AgentMovement
{
    /// <summary>
    /// Node limit of one path search: the per-request default of the path queue (ADR 0003), an engine budget that keeps
    /// a tick within NFR-02 rather than a balance number.
    /// </summary>
    public static int NodeLimit { get; } = new PathfinderConfig().MaxNodesPerRequest;

    /// <summary>Chebyshev distance in tiles (diagonal steps are allowed, so it is the step count on open ground).</summary>
    public static int Distance(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));

    /// <summary>
    /// Movement system body: every walker advances along its path, in ascending entity order. The hero's rules handle
    /// heroes (sprint, stamina), the residents' rules residents; any other walker walks at the hero's step pace.
    /// </summary>
    public static void Update(Simulation sim)
    {
        GameWorld? world = sim.World;
        if (world is null)
        {
            return;
        }

        HeroBalanceDef heroBalance = sim.Content.Hero;
        ReadOnlySpan<EntityId> owners = world.Movers.Entities;
        Span<Mover> movers = world.Movers.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            if (world.Heroes.Has(entity))
            {
                HeroRules.Walk(sim, world, heroBalance, entity, ref movers[i]);
            }
            else if (world.Residents.Has(entity))
            {
                Residents.ResidentRules.Walk(sim, world, entity, ref movers[i]);
            }
            else if (movers[i].IsMoving && sim.Positions.Has(entity))
            {
                int stepTicks = StepTicksOf(sim, world, entity, heroBalance.StepTicks);
                int rate = Mover.ProgressPerTick;
                ApplyFollowPace(sim, world, entity, ref stepTicks, ref rate);
                Advance(sim, world, entity, ref movers[i], stepTicks, rate, HeroRules.LogCategory);
            }
        }
    }

    /// <summary>
    /// Plans a fresh path for <paramref name="entity"/> to <paramref name="goal"/> (<paramref name="range"/> 0: the tile
    /// itself; otherwise until within that Chebyshev distance). Mid-step, the walker first finishes its step: the new path
    /// starts at the step's end and the current step is kept in front of it.
    /// </summary>
    /// <returns>
    /// False when the goal cannot be reached (or the agent is off the map); true otherwise, with
    /// <paramref name="planned"/> idle when the agent already stands at the goal or within range.
    /// </returns>
    public static bool TryPlan(Simulation sim, GameWorld world, EntityId entity, int goal, int range, bool sprint, out Mover planned)
    {
        PathSide side = SideOf(world, entity);
        PassabilityGrid grid = world.PathfinderFor(side).Grid;
        Mover current = world.Movers.Get(entity);
        if (current.StepProgress > 0 && current.NextTile >= 0)
        {
            if (!TryFindPath(world, side, current.NextTile, goal, range, out List<int> path))
            {
                planned = Mover.Idle;
                return false;
            }

            planned = new Mover(goal, range, [current.CurrentTile, .. path], 0, current.StepProgress, sprint);
            return true;
        }

        Position position = sim.Positions.Get(entity);
        if (!grid.Contains(position.TileX, position.TileY))
        {
            planned = Mover.Idle;
            return false;
        }

        return TryPlanFrom(world, side, grid.Index(position.TileX, position.TileY), goal, range, sprint, out planned);
    }

    /// <summary>
    /// Plans a path from tile <paramref name="start"/> for an agent standing there (not mid-step), as
    /// <see cref="TryPlan"/>: false when unreachable; true with an idle <paramref name="planned"/> when already there.
    /// </summary>
    public static bool TryPlanFrom(GameWorld world, int start, int goal, int range, bool sprint, out Mover planned) =>
        TryPlanFrom(world, PathSide.Player, start, goal, range, sprint, out planned);

    /// <summary>As <see cref="TryPlanFrom(GameWorld, int, int, int, bool, out Mover)"/> on the path search of <paramref name="side"/> (ADR 0014 b).</summary>
    public static bool TryPlanFrom(GameWorld world, PathSide side, int start, int goal, int range, bool sprint, out Mover planned)
    {
        PassabilityGrid grid = world.PathfinderFor(side).Grid;
        if (range > 0 && Distance(grid.XOf(start), grid.YOf(start), grid.XOf(goal), grid.YOf(goal)) <= range)
        {
            planned = Mover.Idle;
            return true; // already close enough
        }

        if (!TryFindPath(world, side, start, goal, range, out List<int> path))
        {
            planned = Mover.Idle;
            return false;
        }

        planned = path.Count > 1 ? new Mover(goal, range, [.. path], 0, 0, sprint) : Mover.Idle;
        return true;
    }

    /// <summary>
    /// Moves one walker by <paramref name="rate"/> progress units along its path (see <see cref="Mover"/> for the units),
    /// a step costing <paramref name="stepTicks"/> walking ticks straight. Updates the position every tick; on arrival or
    /// when blocked the mover becomes idle on the centre of its tile.
    /// </summary>
    /// <param name="logCategory">Log category of the agent's rules, for the "blocked" message.</param>
    public static WalkOutcome Advance(Simulation sim, GameWorld world, EntityId entity, ref Mover mover, int stepTicks, int rate, string logCategory)
    {
        PathSide side = SideOf(world, entity);
        PassabilityGrid grid = world.PathfinderFor(side).Grid;
        IReadOnlyList<int> path = mover.Path;
        var walk = new StepWalk(mover.StepIndex, mover.StepProgress + rate, mover.StepProgress == 0);
        while (true)
        {
            switch (NextStep(world, side, path, mover, stepTicks, ref walk, out int cost))
            {
                case StepState.Finished:
                    int to = path[walk.Index];
                    world.Tiles.Trample(grid.XOf(to), grid.YOf(to));
                    continue;
                case StepState.Inside:
                    mover = mover with { Path = path, StepIndex = walk.Index, StepProgress = walk.Progress };
                    sim.Positions.Get(entity) = Lerp(grid, path[walk.Index], path[walk.Index + 1], walk.Progress, cost);
                    return WalkOutcome.Walking;
                case StepState.Blocked:
                    int from = path[walk.Index];
                    if (!TryReplan(world, side, from, mover, out path))
                    {
                        return Halt(sim, entity, ref mover, from, logCategory);
                    }

                    walk = walk with { Index = 0 };
                    continue;
                case StepState.Gate:
                    // A whole gate of the other side is next: stand in front of it (the fight strikes it, slice C4) and keep the way.
                    int waiting = path[walk.Index];
                    mover = mover with { Path = path, StepIndex = walk.Index, StepProgress = 0 };
                    sim.Positions.Get(entity) = Center(grid, waiting);
                    return WalkOutcome.Walking;
            }

            break;
        }

        // End of the path (or within range of the goal): leftover progress is dropped.
        int tile = path[walk.Index];
        sim.Positions.Get(entity) = Center(grid, tile);
        if (InRange(grid, tile, mover) || (mover.GoalRange == 0 && tile == mover.Goal))
        {
            mover = Mover.Idle;
            return WalkOutcome.Arrived;
        }

        // A partial path ran out before the goal: plan again from here.
        if (TryReplan(world, side, tile, mover, out IReadOnlyList<int> next))
        {
            mover = mover with { Path = next, StepIndex = 0, StepProgress = 0 };
            return WalkOutcome.Walking;
        }

        return Halt(sim, entity, ref mover, tile, logCategory);
    }

    /// <summary>
    /// Where <paramref name="entity"/> will stand after the next movement tick if nothing changes its path: the same step
    /// arithmetic as <see cref="Advance"/> (<see cref="NextStep"/>) at the agent's pace (<see cref="TryGetPace"/>), without
    /// changing any state. Where the real tick would plan again (a blocked step, the end of a partial path) the preview
    /// stops on the tile centre that planning starts from. False when the entity is not walking.
    /// </summary>
    /// <remarks>
    /// Trampling during the tick cannot change the cost of a later step of the same tick (a path never steps onto a tile
    /// twice in a row), so the preview matches the real tick wherever no new path is planned.
    /// </remarks>
    public static bool PreviewNextPosition(Simulation sim, GameWorld world, EntityId entity, out Position next)
    {
        next = default;
        if (!TryGetPace(sim, world, entity, out int stepTicks, out int rate))
        {
            return false;
        }

        PathSide side = SideOf(world, entity);
        PassabilityGrid grid = world.PathfinderFor(side).Grid;
        Mover mover = world.Movers.Get(entity);
        IReadOnlyList<int> path = mover.Path;
        var walk = new StepWalk(mover.StepIndex, mover.StepProgress + rate, mover.StepProgress == 0);
        StepState state;
        int cost;
        do
        {
            state = NextStep(world, side, path, mover, stepTicks, ref walk, out cost);
        }
        while (state == StepState.Finished);

        next = state == StepState.Inside
            ? Lerp(grid, path[walk.Index], path[walk.Index + 1], walk.Progress, cost)
            : Center(grid, path[walk.Index]);
        return true;
    }

    /// <summary>
    /// The walking pace the movement system gives <paramref name="entity"/> on its next tick: the step ticks of a straight
    /// step and the progress units per tick (the hero sprints while ordered to and it has stamina; residents walk at
    /// <see cref="EconomyBalanceDef.ResidentStepTicks"/>; any other walker at its unit's or the hero's step pace; a fighter told to
    /// follow the hero at least at <see cref="ApplyFollowPace"/>). False when it is not walking.
    /// </summary>
    public static bool TryGetPace(Simulation sim, GameWorld world, EntityId entity, out int stepTicks, out int rate)
    {
        HeroBalanceDef heroBalance = sim.Content.Hero;
        stepTicks = heroBalance.StepTicks;
        rate = Mover.ProgressPerTick;
        if (!world.Movers.TryGet(entity, out Mover mover) || !mover.IsMoving || !sim.Positions.Has(entity))
        {
            return false;
        }

        if (world.Heroes.TryGet(entity, out Hero hero))
        {
            rate = HeroRules.WalkRate(sim, heroBalance, hero, mover);
        }
        else
        {
            stepTicks = world.Residents.Has(entity) ? sim.Content.Economy.ResidentStepTicks : StepTicksOf(sim, world, entity, stepTicks);
            ApplyFollowPace(sim, world, entity, ref stepTicks, ref rate);
        }

        return true;
    }

    /// <summary>
    /// The pace of a fighter told to follow the hero (<see cref="Combat.CombatOrderKind.Follow"/>, 27.10.2026): at least the
    /// hero's sprint (<see cref="HeroBalanceDef.StepTicks"/> at <see cref="HeroBalanceDef.SprintPermille"/>) times
    /// <see cref="CombatBalanceDef.FollowSpeedPermille"/>, so the squad keeps up with a sprinting hero; a fighter whose own
    /// pace (<paramref name="stepTicks"/>, <paramref name="rate"/>) is faster keeps it. Anyone else is left as it is.
    /// </summary>
    public static void ApplyFollowPace(Simulation sim, GameWorld world, EntityId entity, ref int stepTicks, ref int rate)
    {
        if (!world.CombatOrders.TryGet(entity, out Combat.CombatOrder order) || order.Kind != Combat.CombatOrderKind.Follow || world.Heroes.Has(entity)
            || (world.Combatants.TryGet(entity, out Combat.Combatant c) && sim.Content.Get(c.Unit) is UnitDef { Engine: not null }))
        {
            return; // wave 5b-1: a siege engine keeps its own slow pace behind the squad
        }

        HeroBalanceDef hero = sim.Content.Hero;
        int heroRate = Math.Max(Mover.ProgressPerTick, hero.SprintPermille);
        int followRate = (int)((long)heroRate * sim.Content.Combat.FollowSpeedPermille / 1000);

        // Speed is rate / stepTicks: compare the two crosswise in integers.
        if ((long)followRate * stepTicks > (long)rate * hero.StepTicks)
        {
            stepTicks = hero.StepTicks;
            rate = followRate;
        }
    }

    /// <summary>
    /// The side whose path search <paramref name="entity"/> walks with (ADR 0014 b): <see cref="PathSide.Ai"/> for a fighter
    /// of an AI faction, <see cref="PathSide.Player"/> for everyone else (the hero, the residents, markers).
    /// </summary>
    public static PathSide SideOf(GameWorld world, EntityId entity) =>
        world.Combatants.TryGet(entity, out Combat.Combatant combatant) ? PathSides.Of(combatant.Faction) : PathSide.Player;

    /// <summary>
    /// The straight step ticks of a walker that is neither the hero nor a resident: its unit's <see cref="UnitDef.StepTicks"/>
    /// for a fighter (ADR 0014), <paramref name="fallback"/> (the hero's pace) for anything else.
    /// </summary>
    public static int StepTicksOf(Simulation sim, GameWorld world, EntityId entity, int fallback) =>
        world.Combatants.TryGet(entity, out Combat.Combatant combatant) && sim.Content.Get(combatant.Unit) is UnitDef unit ? unit.StepTicks : fallback;

    /// <summary>
    /// The path search: to the goal tile itself (<paramref name="range"/> 0) or next to it, first with
    /// <see cref="NodeLimit"/>. When that search stalls, a partial path that is only the start, it runs once more
    /// with <see cref="StallNodeLimit"/>.
    /// </summary>
    /// <remarks>
    /// A partial result comes only after the connectivity check passed (the goal, or for an approach a tile next to
    /// it, is in the start's component), so the goal is known to be reachable. A limited search ends on the explored
    /// tile closest to the goal by the heuristic, often a cliff edge or a shore next to the goal; walking there and
    /// searching again from it explores the same pocket and returns that tile alone. Without the wider search the order
    /// was rejected as unreachable or the walker stopped. The heuristic value of a partial path's end strictly decreases
    /// from one partial search to the next, so a walker following partial paths never cycles: it arrives or stalls, and a
    /// stall is where the wider search runs. A* clears every node record it touches, so the result does not depend on
    /// earlier searches (NFR-04).
    /// </remarks>
    public static PathResult FindPath(Pathfinder pathfinder, int start, int goal, int range, List<int> path)
    {
        PathResult result = Search(pathfinder, start, goal, range, path, NodeLimit);
        if (result.Status == PathStatus.Partial && result.Length <= 1)
        {
            result = Search(pathfinder, start, goal, range, path, StallNodeLimit(pathfinder.Grid));
        }

        return result;
    }

    /// <summary>
    /// Node limit of the search after a stall: the whole map, capped at <see cref="PathfinderConfig.MaxNodeLimit"/>
    /// (which keeps path costs within <see cref="int"/>). A* stops at the goal, so the search costs only the nodes the
    /// detour needs: on generated 1024² and 2048² maps a median of 35 000–55 000 nodes (3–5 ms in Release) and at most
    /// about 300 000 (under 40 ms), up to a million for a detour across a 2048² map (50–90 ms, ADR 0003).
    /// </summary>
    public static int StallNodeLimit(PassabilityGrid grid) => Math.Min(grid.TileCount, PathfinderConfig.MaxNodeLimit);

    /// <summary>
    /// Progress units of the step from tile <paramref name="from"/> to its neighbour <paramref name="to"/>:
    /// <see cref="Mover.StepCost"/> times the trail or road permille of <paramref name="to"/> / 1000 (FR-WORLD-15;
    /// the same tile that sets the path cost), at least 1; onto the foot of an assault ladder times
    /// <see cref="SiegeBalanceDef.ClimbStepPermille"/> (climbing is slow, slice C4).
    /// </summary>
    public static int StepCost(GameWorld world, int stepTicks, int from, int to)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        int x = grid.XOf(to);
        int y = grid.YOf(to);
        int cost = Mover.StepCost(stepTicks, grid.XOf(from) != x && grid.YOf(from) != y);
        int permille = world.Tiles.GetStepPermille(x, y);
        cost = permille == Tiles.WalkLayer.PermilleBase ? cost : Math.Max(1, (int)((long)cost * permille / Tiles.WalkLayer.PermilleBase));
        Siege.WallLayer layer = world.Walls.Layer;
        return layer.LadderTiles != 0 && layer.LadderAt(to) != EntityId.None && world.Walls.ClimbStepPermille is int climb
            ? (int)Math.Min(int.MaxValue, (long)cost * climb / 1000)
            : cost;
    }

    /// <summary>True when <paramref name="mover"/> is a valid saved walking state on a map of <paramref name="size"/>².</summary>
    public static bool IsValidMover(Mover mover, int size)
    {
        int maxTile = size * size;
        IReadOnlyList<int> path = mover.Path;
        if (path.Count == 0)
        {
            return mover == Mover.Idle;
        }

        if (path.Count < 2 || mover.Goal < 0 || mover.Goal >= maxTile || mover.GoalRange < 0 || mover.StepIndex < 0
            || mover.StepIndex >= path.Count - 1 || mover.StepProgress < 0)
        {
            return false;
        }

        for (int i = 0; i < path.Count; i++)
        {
            if (path[i] < 0 || path[i] >= maxTile
                || (i > 0 && Distance(path[i] % size, path[i] / size, path[i - 1] % size, path[i - 1] / size) != 1))
            {
                return false;
            }
        }

        return true;
    }

    // One iteration of the walk along `path` (pure: reads the grid and the step costs only). At a step boundary the walker
    // stops when it is in range of the goal (End), or cannot take the step (Blocked), or the step enters a whole gate of the
    // other side (Gate: it waits there, ADR 0014 b); otherwise the step costs `cost`
    // units and is either finished (Finished: the progress pays for it, `walk` moves to the next tile) or still under way
    // (Inside). Past the last tile it is End.
    private static StepState NextStep(GameWorld world, PathSide side, IReadOnlyList<int> path, in Mover mover, int stepTicks, ref StepWalk walk, out int cost)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        cost = 0;

        // The range check applies only on a tile (at a step boundary): mid-step the walker always finishes the step.
        if (walk.Index >= path.Count - 1 || (walk.StepStarts && InRange(grid, path[walk.Index], mover)))
        {
            return StepState.End;
        }

        int from = path[walk.Index];
        int to = path[walk.Index + 1];
        if (walk.StepStarts && !CanStep(grid, from, to))
        {
            return StepState.Blocked;
        }

        if (walk.StepStarts && !world.SiegeHooks.CanEnter(side, from, to))
        {
            return StepState.Gate;
        }

        cost = StepCost(world, stepTicks, from, to);
        if (walk.Progress < cost)
        {
            return StepState.Inside;
        }

        walk = new StepWalk(walk.Index + 1, walk.Progress - cost, true);
        return StepState.Finished;
    }

    // A path from `start` that leaves it, or false: no path, or a stalled partial one.
    private static bool TryFindPath(GameWorld world, PathSide side, int start, int goal, int range, out List<int> path)
    {
        path = [];
        PathResult result = FindPath(world.PathfinderFor(side), start, goal, range, path);
        return result.HasPath && !(result.Status == PathStatus.Partial && result.Length <= 1);
    }

    private static WalkOutcome Halt(Simulation sim, EntityId entity, ref Mover mover, int tile, string logCategory)
    {
        mover = Mover.Idle;
        sim.Positions.Get(entity) = Center(sim.World!.Pathfinder.Grid, tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, logCategory, "{entity} stopped: the way is blocked", LogField.Of("entity", entity.ToString()));
        return WalkOutcome.Blocked;
    }

    // True when a ranged mover (gathering) standing on `tile` is close enough to its goal.
    private static bool InRange(PassabilityGrid grid, int tile, Mover mover) =>
        mover.GoalRange > 0 && Distance(grid.XOf(tile), grid.YOf(tile), grid.XOf(mover.Goal), grid.YOf(mover.Goal)) <= mover.GoalRange;

    private static bool CanStep(PassabilityGrid grid, int from, int to)
    {
        int x = grid.XOf(from);
        int y = grid.YOf(from);
        int dx = grid.XOf(to) - x;
        int dy = grid.YOf(to) - y;
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            if (PassabilityGrid.DirectionX(d) == dx && PassabilityGrid.DirectionY(d) == dy)
            {
                return grid.CanStep(x, y, d);
            }
        }

        return false;
    }

    // A new path from `from` towards the mover's goal; false when there is none or it does not leave `from`.
    private static bool TryReplan(GameWorld world, PathSide side, int from, Mover mover, out IReadOnlyList<int> path)
    {
        var tiles = new List<int>();
        PathResult result = FindPath(world.PathfinderFor(side), from, mover.Goal, mover.GoalRange, tiles);
        path = [.. tiles];
        return result.Length > 1;
    }

    private static PathResult Search(Pathfinder pathfinder, int start, int goal, int range, List<int> path, int nodeLimit) =>
        range == 0 ? pathfinder.FindPath(start, goal, path, nodeLimit) : pathfinder.FindPathToAdjacent(start, goal, path, nodeLimit);

    private static Position Center(PassabilityGrid grid, int tile) => Simulation.TileCenter(grid.XOf(tile), grid.YOf(tile));

    private static Position Lerp(PassabilityGrid grid, int from, int to, int progress, int cost)
    {
        Position a = Center(grid, from);
        Position b = Center(grid, to);
        return new Position(
            a.X + (int)((long)(b.X - a.X) * progress / cost),
            a.Y + (int)((long)(b.Y - a.Y) * progress / cost));
    }

    // How one NextStep call ended.
    private enum StepState : byte
    {
        Finished,
        Inside,
        Blocked,
        End,
        Gate,
    }

    // The walk through one tick: the index of the tile the current step starts from, the progress left to spend on it,
    // and whether the walker stands on that tile (no part of the step taken yet).
    private readonly record struct StepWalk(int Index, int Progress, bool StepStarts);
}
