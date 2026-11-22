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
    public static bool TryPlan(Simulation sim, GameWorld world, EntityId entity, int goal, int range, bool sprint, out Mover planned) =>
        TryPlan(sim, world, entity, goal, range, sprint, RouteOf(sim, world, entity), out planned);

    /// <summary>
    /// <see cref="TryPlan(Simulation, GameWorld, EntityId, int, int, bool, out Mover)"/> with the whole gates of the other side
    /// treated by <paramref name="gates"/> instead of <see cref="GateModeOf"/> (iteration 2, Б5). A way planned again on the walk
    /// (a blocked step, the end of a partial path) follows <see cref="GateModeOf"/>, so a role that walks otherwise belongs there.
    /// </summary>
    public static bool TryPlan(Simulation sim, GameWorld world, EntityId entity, int goal, int range, bool sprint, GateMode gates, out Mover planned) =>
        TryPlan(sim, world, entity, goal, range, sprint, RouteOf(sim, world, entity, gates), out planned);

    private static bool TryPlan(Simulation sim, GameWorld world, EntityId entity, int goal, int range, bool sprint, in Route route, out Mover planned)
    {
        PassabilityGrid grid = route.Pathfinder.Grid;
        Mover current = world.Movers.Get(entity);
        if (current.StepProgress > 0 && current.NextTile >= 0)
        {
            if (!TryFindPath(route, current.NextTile, goal, range, out List<int> path))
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

        return TryPlanFrom(route, grid.Index(position.TileX, position.TileY), goal, range, sprint, out planned);
    }

    /// <summary>
    /// How <paramref name="entity"/> treats the whole gates of the other side now (iteration 2, Б5, 03_combat_design §7.3):
    /// <see cref="GateMode.Closed"/> for a fighter of an AI raid (a party member that fights) unless its role is the gate (a ram, or
    /// an objective on a gate tile, the gate tactic of today's raids); <see cref="GateMode.Open"/> for everyone else. Read from the
    /// state of the tick (the party, the order), so a way planned again on the walk or after a load is planned alike.
    /// </summary>
    public static GateMode GateModeOf(Simulation sim, GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!IsFighting(sim, world, entity, out Combat.Combatant c) || !world.PartyMembers.TryGet(entity, out Combat.PartyMember member)
            || (PathSides.Of(c.Faction) != PathSide.Ai && member.Role == Combat.PartyRole.Fighter))
        {
            return GateMode.Open;
        }

        // Iteration 2 (Б4): a withdrawing fighter never seeks its way through a whole gate (03 §7.1, S7); the roles of the commander of
        // the assault (the player's campaign's too, once its commander gave one) walk the gate only at the gate.
        if (world.CombatOrders.TryGet(entity, out Combat.CombatOrder order) && order.Kind == Combat.CombatOrderKind.Retreat)
        {
            return GateMode.Closed;
        }

        return IsGateRole(world, entity) ? GateMode.Open : GateMode.Closed;
    }

    /// <summary>
    /// True when the role of <paramref name="entity"/> in the assault is the gate (iteration 2, Б5): its order is an objective on a gate
    /// tile, the gate tactic of today's raids and of the player's breach (the commander of 3a-2 hands out the roles).
    /// </summary>
    public static bool IsGateRole(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.PartyMembers.TryGet(entity, out Combat.PartyMember member) && member.Role is Combat.PartyRole.RamEscort or Combat.PartyRole.Crew)
        {
            return true; // iteration 2 (Б4): the commander's gate roles
        }

        return world.CombatOrders.TryGet(entity, out Combat.CombatOrder order) && order.Kind == Combat.CombatOrderKind.Objective && order.Tile >= 0
            && world.Walls.Layer.TryGetGate(order.Tile, out _, out _);
    }

    /// <summary>
    /// The jumps down <paramref name="entity"/> may take (iteration 2, Б5, question 9 (а)): a fighter of the player's campaign (the
    /// assault goes down inside, the retreat out) or one the player sent (a move, an attack, an objective, a ladder, a raid on a hut,
    /// the aggressive hold a climber gets on the enemy wall) jumps down at most <see cref="SiegeBalanceDef.MaxDropTiles"/> steps at
    /// <see cref="SiegeBalanceDef.DropStepPermille"/> of a step and takes the fall (<see cref="FallDamage"/>). Nobody else jumps: a
    /// defender at its post on the wall does not leap after a raider below (the wall is what it holds), a patrol walks down the stairs,
    /// the hero and the engines never jump. A raider of the AI jumps in the roles the commander of the assault gives it: a climber down
    /// inside, a breacher, and on the withdrawal (step 3a-4; ADR 0033).
    /// </summary>
    public static DropRule DropsOf(Simulation sim, GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!IsFighting(sim, world, entity, out Combat.Combatant c))
        {
            return DropRule.None;
        }

        bool sent = world.CombatOrders.TryGet(entity, out Combat.CombatOrder order) && order.ByPlayer
            && (order.Kind is Combat.CombatOrderKind.Move or Combat.CombatOrderKind.Attack or Combat.CombatOrderKind.Objective
                or Combat.CombatOrderKind.Ladder or Combat.CombatOrderKind.Raze
                || order is { Kind: Combat.CombatOrderKind.Hold, Stance: Combat.CombatStance.Aggressive });
        // Iteration 2 (Б4, Б5): an AI raider jumps once the commander made it a breacher (down from a breach's rubble) or a climber (down
        // inside from the wall top: a town without stairs, the hole S11) and on its withdrawal (out over the wall). Step 3a-2 held the
        // climbers back («design repels 70 %» fell to 8 of 15 with the jump before the withdrawal by the fronts' power); with the commander's
        // withdrawal it is 9 of 12 (step 3a-4, PROGRESS-3a-notes).
        bool raider = world.PartyMembers.TryGet(entity, out Combat.PartyMember member)
            && (PathSides.Of(c.Faction) == PathSide.Player || member.Role is Combat.PartyRole.Breacher or Combat.PartyRole.Climber
                || (world.CombatOrders.TryGet(entity, out Combat.CombatOrder own) && own.Kind == Combat.CombatOrderKind.Retreat));
        if (!sent && !raider)
        {
            return DropRule.None;
        }

        SiegeBalanceDef siege = sim.Content.Siege;
        return new DropRule(siege.MaxDropTiles, siege.DropStepPermille);
    }

    /// <summary>
    /// Health a jump down costs (iteration 2, Б5, 06_plan: «урон <c>fallDamagePermille</c> 250 от <c>ladderHp</c> (≈ 10)»):
    /// <see cref="SiegeBalanceDef.FallDamagePermille"/> of <see cref="SiegeBalanceDef.LadderHp"/>, at least 1, the same for every unit (a
    /// drop of two steps hurts alike; a ladder falling under a climber keeps its share of the climber's health, <see cref="Siege.LadderRules"/>).
    /// </summary>
    public static int FallDamage(SiegeBalanceDef siege)
    {
        ArgumentNullException.ThrowIfNull(siege);
        return (int)Math.Max(1, (long)siege.LadderHp * siege.FallDamagePermille / 1000);
    }

    /// <summary>The fighters that landed from a jump down in this tick's movement, in entity order; the fight takes their fall and empties it.</summary>
    internal static List<EntityId> Landed(GameWorld world) => _landed.GetValue(world, _ => []);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameWorld, List<EntityId>> _landed = [];

    // A fighter of the fight: alive combatant, not the hero, no engine, with an order of the fight or in a party.
    private static bool IsFighting(Simulation sim, GameWorld world, EntityId entity, out Combat.Combatant c) =>
        world.Combatants.TryGet(entity, out c) && !world.Heroes.Has(entity) && (world.CombatOrders.Has(entity) || world.PartyMembers.Has(entity))
        && sim.Content.Get(c.Unit) is UnitDef { StructuresOnly: false };

    /// <summary>The path search and jumps of <paramref name="entity"/>: its side's, with the gates by <see cref="GateModeOf"/>.</summary>
    internal static Route RouteOf(Simulation sim, GameWorld world, EntityId entity) => RouteOf(sim, world, entity, GateModeOf(sim, world, entity));

    /// <summary>The path search and jumps of <paramref name="entity"/> with the gates by <paramref name="gates"/>.</summary>
    internal static Route RouteOf(Simulation sim, GameWorld world, EntityId entity, GateMode gates)
    {
        PathSide side = SideOf(world, entity);
        Pathfinder pathfinder = gates == GateMode.Closed ? Siege.ClosedGatePaths.For(world, side) : world.PathfinderFor(side);
        return new Route(pathfinder, DropsOf(sim, world, entity));
    }

    /// <summary>
    /// Plans a path from tile <paramref name="start"/> for an agent standing there (not mid-step), as
    /// <see cref="TryPlan"/>: false when unreachable; true with an idle <paramref name="planned"/> when already there.
    /// </summary>
    public static bool TryPlanFrom(GameWorld world, int start, int goal, int range, bool sprint, out Mover planned) =>
        TryPlanFrom(world, PathSide.Player, start, goal, range, sprint, out planned);

    /// <summary>As <see cref="TryPlanFrom(GameWorld, int, int, int, bool, out Mover)"/> on the path search of <paramref name="side"/> (ADR 0014 b).</summary>
    public static bool TryPlanFrom(GameWorld world, PathSide side, int start, int goal, int range, bool sprint, out Mover planned) =>
        TryPlanFrom(new Route(world.PathfinderFor(side), DropRule.None), start, goal, range, sprint, out planned);

    private static bool TryPlanFrom(in Route route, int start, int goal, int range, bool sprint, out Mover planned)
    {
        PassabilityGrid grid = route.Pathfinder.Grid;
        if (range > 0 && Distance(grid.XOf(start), grid.YOf(start), grid.XOf(goal), grid.YOf(goal)) <= range)
        {
            planned = Mover.Idle;
            return true; // already close enough
        }

        if (!TryFindPath(route, start, goal, range, out List<int> path))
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
        DropRule drops = DropsOf(sim, world, entity);
        IReadOnlyList<int> path = mover.Path;
        var walk = new StepWalk(mover.StepIndex, mover.StepProgress + rate, mover.StepProgress == 0);
        while (true)
        {
            switch (NextStep(world, side, drops, path, mover, stepTicks, ref walk, out int cost))
            {
                case StepState.Finished:
                    int to = path[walk.Index];
                    world.Tiles.Trample(grid.XOf(to), grid.YOf(to));
                    if (drops.Enabled && grid.IsDrop(path[walk.Index - 1], to, drops))
                    {
                        Landed(world).Add(entity); // Б5: the fall is taken by the fight of this tick (CombatRules), not mid-walk
                    }

                    continue;
                case StepState.Inside:
                    mover = mover with { Path = path, StepIndex = walk.Index, StepProgress = walk.Progress };
                    sim.Positions.Get(entity) = Lerp(grid, path[walk.Index], path[walk.Index + 1], walk.Progress, cost);
                    return WalkOutcome.Walking;
                case StepState.Blocked:
                    int from = path[walk.Index];
                    if (!TryReplan(RouteOf(sim, world, entity), from, mover, out path))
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
        if (TryReplan(RouteOf(sim, world, entity), tile, mover, out IReadOnlyList<int> next))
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
        DropRule drops = DropsOf(sim, world, entity);
        Mover mover = world.Movers.Get(entity);
        IReadOnlyList<int> path = mover.Path;
        var walk = new StepWalk(mover.StepIndex, mover.StepProgress + rate, mover.StepProgress == 0);
        StepState state;
        int cost;
        do
        {
            state = NextStep(world, side, drops, path, mover, stepTicks, ref walk, out cost);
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
            rate = Combat.Morale.FleeRate(sim, world, entity, rate); // iteration 2 (Б8): a broken squad runs faster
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
        world.Combatants.TryGet(entity, out Combat.Combatant combatant) && sim.Content.Get(combatant.Unit) is UnitDef unit
            ? Siege.Engines.Mantlets.PushStepTicks(sim, world, entity, unit.StepTicks) // wave 4a (Б14): whoever pushes a mantlet walks slower
            : fallback;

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
    public static PathResult FindPath(Pathfinder pathfinder, int start, int goal, int range, List<int> path) =>
        FindPath(pathfinder, start, goal, range, path, DropRule.None);

    /// <summary><see cref="FindPath(Pathfinder, int, int, int, List{int})"/> that may also jump down by <paramref name="drops"/> (iteration 2, Б5).</summary>
    public static PathResult FindPath(Pathfinder pathfinder, int start, int goal, int range, List<int> path, in DropRule drops)
    {
        ArgumentNullException.ThrowIfNull(pathfinder);
        PathResult result = Search(pathfinder, start, goal, range, path, NodeLimit, drops);
        if (result.Status == PathStatus.Partial && result.Length <= 1)
        {
            result = Search(pathfinder, start, goal, range, path, StallNodeLimit(pathfinder.Grid), drops);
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
    private static StepState NextStep(GameWorld world, PathSide side, in DropRule drops, IReadOnlyList<int> path, in Mover mover, int stepTicks, ref StepWalk walk,
        out int cost)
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
        bool drop = drops.Enabled && grid.IsDrop(from, to, drops); // Б5: a jump down is a step of its own (a cliff for CanStep)
        if (walk.StepStarts && !drop && !CanStep(grid, from, to))
        {
            return StepState.Blocked;
        }

        if (walk.StepStarts && !world.SiegeHooks.CanEnter(side, from, to))
        {
            return StepState.Gate;
        }

        cost = StepCost(world, stepTicks, from, to);
        if (drop)
        {
            cost = (int)Math.Min(int.MaxValue, (long)cost * Math.Max(1000, drops.StepPermille) / 1000);
        }
        if (walk.Progress < cost)
        {
            return StepState.Inside;
        }

        walk = new StepWalk(walk.Index + 1, walk.Progress - cost, true);
        return StepState.Finished;
    }

    // A path from `start` that leaves it, or false: no path, or a stalled partial one.
    private static bool TryFindPath(in Route route, int start, int goal, int range, out List<int> path)
    {
        path = [];
        PathResult result = FindPath(route.Pathfinder, start, goal, range, path, route.Drops);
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
    private static bool TryReplan(in Route route, int from, Mover mover, out IReadOnlyList<int> path)
    {
        var tiles = new List<int>();
        PathResult result = FindPath(route.Pathfinder, from, mover.Goal, mover.GoalRange, tiles, route.Drops);
        path = [.. tiles];
        return result.Length > 1;
    }

    private static PathResult Search(Pathfinder pathfinder, int start, int goal, int range, List<int> path, int nodeLimit, in DropRule drops) =>
        range == 0 ? pathfinder.FindPath(start, goal, path, nodeLimit, drops) : pathfinder.FindPathToAdjacent(start, goal, path, nodeLimit, drops);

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

    /// <summary>The path search a walker plans with and the jumps down it may take (iteration 2, Б5).</summary>
    /// <param name="Pathfinder">The side's search, or its closed-gate twin (<see cref="GateMode.Closed"/>).</param>
    /// <param name="Drops">The jumps down it may take.</param>
    internal readonly record struct Route(Pathfinder Pathfinder, DropRule Drops);
}
