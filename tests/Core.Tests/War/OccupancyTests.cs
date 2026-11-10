using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The occupancy of the tiles and the ways of the fight (iteration 2, ядро 3a, поток 3a-1; 06_plan Б1, Б2, Б5, Б19; 03_combat_design
/// §3.2, §7.3, §9, §11.4; ADR 0033): one standing fighter a tile, at most <c>maxMeleePerTarget</c> melee fighters at a target, the
/// feed of hits that changes nothing, the closed gates, the jump down off a wall, the counters inside the clamp. Scenario 7 of
/// 03 §12: «не склеиваются».
/// </summary>
public sealed class OccupancyTests(ITestOutputHelper output)
{
    /// <summary>
    /// The breaches of the occupancy in <paramref name="sim"/> now: two fighters standing still on one tile (idle movers, fighters by
    /// <see cref="Occupancy.TakesTile"/>), or more than <c>maxMeleePerTarget</c> melee fighters standing next to one target with it as
    /// their target. Empty when there is none. Shared with the design invariant (DesignInvariantsTests).
    /// </summary>
    internal static List<string> Breaches(Simulation sim)
    {
        GameWorld world = sim.World!;
        var breaches = new List<string>();
        var standing = new Dictionary<int, EntityId>();
        var attackers = new Dictionary<EntityId, int>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            Combatant c = values[i];
            if (!Occupancy.TakesTile(sim, world, entity, c) || (world.Movers.TryGet(entity, out Mover mover) && mover.IsMoving))
            {
                continue;
            }

            Position p = sim.Positions.Get(entity);
            int tile = (p.TileY * world.Size) + p.TileX;
            if (!standing.TryAdd(tile, entity))
            {
                breaches.Add($"tick {sim.Tick}: {standing[tile]} and {entity} stand on {p.TileX},{p.TileY} ({Describe(sim, standing[tile])}; {Describe(sim, entity)})");
            }

            if (c.Target != EntityId.None && Occupancy.IsMelee(sim, c) && TargetIndex.CanFight(world.Combatants, c.Target)
                && sim.Positions.TryGet(c.Target, out Position t) && AgentMovement.Distance(p.TileX, p.TileY, t.TileX, t.TileY) <= 1)
            {
                attackers[c.Target] = attackers.TryGetValue(c.Target, out int n) ? n + 1 : 1;
            }
        }

        foreach ((EntityId target, int count) in attackers)
        {
            if (count > sim.Content.Combat.MaxMeleePerTarget)
            {
                breaches.Add($"tick {sim.Tick}: {count} melee fighters at {target}");
            }
        }

        return breaches;
    }

    // What a fighter of a breach is and does: its unit, faction, flags, order and squad state (iteration 2: the squads and their routs).
    private static string Describe(Simulation sim, EntityId entity)
    {
        GameWorld world = sim.World!;
        Combatant c = world.Combatants.Get(entity);
        string order = world.CombatOrders.TryGet(entity, out CombatOrder o) ? $"{o.Kind}/{o.Stance}" : "no order";
        string squad = Squads.TryGet(world, entity, out SquadRecord s) ? $"squad {s.Id} {s.State}" : "no squad";
        return $"{sim.Content.Get(c.Unit).Id} of {c.Faction}, {c.Flags}, {order}, {squad}";
    }

    /// <summary>
    /// Scenario 7 (03 §12): ten orc warriors spawned on two tiles against three swordsmen spawned on one. From the first fight tick
    /// on no two of them stand still on one tile, and no swordsman has more than four orcs at it; the extra orcs look for another one.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-COMBAT")]
    public void AfterTheyStopNoTwoStandOnOneTileAndAtMostFourStrikeOneTarget()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 12, 12);
        var orcs = new List<EntityId>();
        for (int i = 0; i < 10; i++)
        {
            orcs.Add(Spawn(sim, "orc_warrior", Orc, x + 2 + (i % 2), y + 2));
        }

        var guards = new List<EntityId>();
        for (int i = 0; i < 3; i++)
        {
            guards.Add(Spawn(sim, "unit_guard", FactionIds.Player, x + 8, y + 8));
        }

        int most = 0;
        int strikes = 0;
        for (int t = 0; t < 600 && guards.Any(g => CombatRules.IsAlive(sim, g)) && orcs.Any(o => CombatRules.IsAlive(sim, o)); t++)
        {
            sim.Step();
            Assert.Empty(Breaches(sim));
            foreach (EntityId guard in guards.Where(g => CombatRules.IsAlive(sim, g)))
            {
                (int gx, int gy) = TileOf(sim, guard);
                most = Math.Max(most, orcs.Count(o => CombatRules.IsAlive(sim, o) && CombatantOf(sim, o).Target == guard
                    && !sim.World!.Movers.Get(o).IsMoving && AgentMovement.Distance(TileOf(sim, o).X, TileOf(sim, o).Y, gx, gy) <= 1));
            }

            strikes += sim.CombatFeed.LastSeq > 0 ? 1 : 0;
        }

        output.WriteLine($"at most {most} orcs at one swordsman; the feed holds {sim.CombatFeed.LastSeq} hits");
        Assert.InRange(most, 2, sim.Content.Combat.MaxMeleePerTarget);
        Assert.True(sim.CombatFeed.LastSeq > 0 && strikes > 0, "the fight was written to the feed");
    }

    /// <summary>Fighters holding on one tile step aside, ring by ring, until each stands on a tile of its own; their posts move with them.</summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    public void FightersPutOnOneTileStepAsideToTilesOfTheirOwn()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 9);
        int tile = SiegeTestWorld.Tile(sim, x + 4, y + 4);
        var fighters = new List<EntityId>();
        for (int i = 0; i < 6; i++)
        {
            EntityId fighter = Spawn(sim, "unit_guard", FactionIds.Player, x + 4, y + 4);
            Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, tile, EntityId.None, CombatStance.Hold, sim.Tick)));
            fighters.Add(fighter);
        }

        StepUntil(sim, () => fighters.All(f => !sim.World!.Movers.Get(f).IsMoving) && sim.Tick > 2, 200);
        sim.Step(5);
        int[] tiles = [.. fighters.Select(f => SiegeTestWorld.Tile(sim, TileOf(sim, f).X, TileOf(sim, f).Y))];
        Assert.Equal(tiles.Length, tiles.Distinct().Count());
        Assert.Equal(tile, tiles[0]); // the lowest entity index keeps the tile
        Assert.All(fighters, f => Assert.Equal(SiegeTestWorld.Tile(sim, TileOf(sim, f).X, TileOf(sim, f).Y), sim.World!.CombatOrders.Get(f).Tile));
        Assert.All(tiles, t => Assert.InRange(AgentMovement.Distance(t % sim.World!.Size, t / sim.World.Size, x + 4, y + 4), 0, 1));
        Assert.Empty(Breaches(sim));
    }

    /// <summary>
    /// Б2: the feed is for the view only. Two runs of the same fight, one reading the feed every tick and one never, give the same
    /// hashes of every subsystem; the feed holds the blows (with a kill) and the arrows (the shot and its landing).
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-COMBAT")]
    public void ReadingTheFeedChangesNothing()
    {
        Simulation read = Skirmish();
        Simulation unread = Skirmish();
        var seen = new List<CombatHit>();
        var buffer = new CombatHit[CombatFeed.Capacity];
        long last = 0;
        for (int t = 0; t < 400; t++)
        {
            read.Step();
            unread.Step();
            int count = read.CombatFeed.ReadSince(last, buffer);
            for (int i = 0; i < count; i++)
            {
                seen.Add(buffer[i]);
                last = buffer[i].Seq;
            }
        }

        Assert.Null(read.ComputeHashes().FindFirstMismatch(unread.ComputeHashes()));
        Assert.Equal(read.CombatFeed.LastSeq, unread.CombatFeed.LastSeq);
        Assert.Equal(Enumerable.Range(1, seen.Count).Select(i => (long)i), seen.Select(h => h.Seq));
        Assert.Contains(seen, h => h.Kind == HitKind.Melee && h.Damage > 0);
        Assert.Contains(seen, h => h.Killed);
        Assert.Contains(seen, h => h.Kind == HitKind.Arrow && h.FlightTicks > 0 && h.Damage == 0); // the shot leaves
        Assert.Contains(seen, h => h.Kind == HitKind.Arrow && h.FlightTicks == 0); // and lands
    }

    /// <summary>
    /// Б5: a swordsman the player sends from the top of a wall (no stairs) to the ground below jumps down: the way has one step
    /// down of two, it takes <c>fallDamagePermille</c> of <c>ladderHp</c> (250 ‰ of 40 = 10) and the feed shows the fall. Without a
    /// sending order (a post) it does not jump: there is no way.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ASentFighterJumpsDownOffTheWallAndTakesTheFall()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 7);
        SiegeTestWorld.WallLine(sim, x, x + 8, y + 3);
        EntityId guard = Spawn(sim, "unit_guard", FactionIds.Player, x + 4, y + 3);
        int below = SiegeTestWorld.Tile(sim, x + 4, y + 6);
        int hp = CombatantOf(sim, guard).Hp;
        Assert.Equal(10, AgentMovement.FallDamage(sim.Content.Siege));

        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, SiegeTestWorld.Tile(sim, x + 4, y + 3), EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));
        Assert.False(AgentMovement.TryPlan(sim, world, guard, below, 0, sprint: false, out _), "a post on the wall does not jump");

        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Move, below, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));
        Assert.True(world.Movers.Get(guard).IsMoving);
        PassabilityGrid grid = world.Pathfinder.Grid;
        IReadOnlyList<int> path = world.Movers.Get(guard).Path;
        Assert.Equal(1, Enumerable.Range(0, path.Count - 1).Count(i => grid.IsDrop(path[i], path[i + 1], AgentMovement.DropsOf(sim, world, guard))));

        StepUntil(sim, () => TileOf(sim, guard) == (x + 4, y + 6), 300);
        Assert.Equal(hp - 10, CombatantOf(sim, guard).Hp);
        var hits = new CombatHit[16];
        int count = sim.CombatFeed.ReadSince(0, hits);
        CombatHit fall = Assert.Single(hits.Take(count), h => h.Kind == HitKind.Fall);
        Assert.Equal((guard, (short)10), (fall.Target, fall.Damage));
    }

    /// <summary>
    /// Б5: the closed gates. Outside a ring of walls with stairs inside and no ladder, an orc's way to the inside goes through the
    /// gate when it is open (a breach tile), and there is none when the gate is closed; once the gate is broken the closed way runs
    /// through it too. The stairs inside do not help from outside.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheClosedGateModeFindsNoWayThroughAWholeGate()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 9);
        EntityId gate = SiegeTestWorld.Ring(sim, x, y, 9);
        (int ox, int oy) = PassableNear(sim, x + 4, y + 11); // outside, south of the gate
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        int outside = SiegeTestWorld.Tile(sim, ox, oy);
        int inside = SiegeTestWorld.Tile(sim, x + 4, y + 4);

        Assert.True(AgentMovement.TryPlan(sim, world, orc, inside, 0, sprint: false, GateMode.Open, out Mover open));
        Assert.True(open.IsMoving);
        Assert.False(AgentMovement.TryPlan(sim, world, orc, inside, 0, sprint: false, GateMode.Closed, out _));
        Pathfinder closed = ClosedGatePaths.For(world, PathSide.Ai);
        Assert.False(closed.IsReachable(outside, inside, DropRule.None));
        Assert.True(world.PathfinderFor(PathSide.Ai).IsReachable(outside, inside, DropRule.None));

        Fortifications.Damage(sim, gate, world.Durabilities.Get(gate).Hp, EntityId.None);
        Assert.True(AgentMovement.TryPlan(sim, world, orc, inside, 0, sprint: false, GateMode.Closed, out Mover broken));
        Assert.True(broken.IsMoving);
        Assert.True(ClosedGatePaths.For(world, PathSide.Ai).IsReachable(outside, inside, DropRule.None));
    }

    /// <summary>
    /// Б5 and NFR-02: while the map has no gate the closed mode is the side's own search (no twin whose connectivity map would be
    /// built over the whole map in the tick a raid arrives at a town without walls: 40–50 ms at 512²); once a ring with a gate
    /// stands, the twin blocks the whole gate as in <see cref="TheClosedGateModeFindsNoWayThroughAWholeGate"/>.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "NFR-02")]
    public void WithoutAGateTheClosedModeIsTheSidesOwnSearch()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        Assert.Same(world.PathfinderFor(PathSide.Ai), ClosedGatePaths.For(world, PathSide.Ai));
        Assert.Same(world.PathfinderFor(PathSide.Player), ClosedGatePaths.For(world, PathSide.Player));

        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 9);
        SiegeTestWorld.Ring(sim, x, y, 9);
        (int ox, int oy) = PassableNear(sim, x + 4, y + 11);
        int outside = SiegeTestWorld.Tile(sim, ox, oy);
        int inside = SiegeTestWorld.Tile(sim, x + 4, y + 4);
        Pathfinder closed = ClosedGatePaths.For(world, PathSide.Ai);
        Assert.NotSame(world.PathfinderFor(PathSide.Ai), closed);
        Assert.False(closed.IsReachable(outside, inside, DropRule.None));
        Assert.True(world.PathfinderFor(PathSide.Ai).IsReachable(outside, inside, DropRule.None));
    }

    /// <summary>
    /// Б5: a jump links two components one way only. From the top of a wall the ground on both sides is reachable by a jump; from the
    /// ground the top is not (a cliff of two up), and without the rule nothing below is reachable from the top.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void AJumpDownLinksTheComponentsOneWay()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 7);
        SiegeTestWorld.WallLine(sim, x, x + 8, y + 3);
        Pathfinder pathfinder = world.PathfinderFor(PathSide.Ai);
        var drops = new DropRule(sim.Content.Siege.MaxDropTiles, sim.Content.Siege.DropStepPermille);
        int top = SiegeTestWorld.Tile(sim, x + 4, y + 3);
        int north = SiegeTestWorld.Tile(sim, x + 4, y + 1);
        int south = SiegeTestWorld.Tile(sim, x + 4, y + 5);

        Assert.True(pathfinder.IsReachable(top, north, drops));
        Assert.True(pathfinder.IsReachable(top, south, drops));
        Assert.False(pathfinder.IsReachable(north, top, drops));
        Assert.False(pathfinder.IsReachable(top, south, DropRule.None));
        var path = new List<int>();
        Assert.Equal(PathStatus.Found, pathfinder.FindPath(top, south, path, 10_000, drops).Status);
        Assert.Equal(PathStatus.Unreachable, pathfinder.FindPath(top, south, path, 10_000).Status);
        Assert.Equal(10, DropRule.None.Cost(10));
        Assert.Equal(30, drops.Cost(10)); // dropStepPermille 3000: a jump costs three steps
    }

    /// <summary>
    /// Б19: the counters inside the clamp. With the neutral counter the damage is the old one; a counter of 0 harms nothing; the
    /// product is clamped, not the factors: Attack 3 below Defense (850 ‰) against a building (350 ‰) gives 300 ‰ (297 before the
    /// clamp), and a ram's 3000 ‰ with Attack above Defense stops at 3000.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheCountersMultiplyInsideTheClamp()
    {
        CombatBalanceDef balance = Sim.SimTestData.Real.Combat;
        Assert.Equal(DamageFormula.MultiplierPermille(balance, 5, 2), DamageFormula.MultiplierPermille(balance, 5, 2, CountersDef.Neutral));
        Assert.Equal(DamageFormula.Damage(balance, 9, 5, 2), DamageFormula.Damage(balance, 9, 5, 2, CountersDef.Neutral));
        Assert.Equal(0, DamageFormula.Damage(balance, 9, 5, 2, 0));
        Assert.Equal(300, DamageFormula.MultiplierPermille(balance, 2, 5, 350));
        Assert.Equal(balance.MaxMultiplierPermille, DamageFormula.MultiplierPermille(balance, 9, 3, 3000));
        Assert.Equal(350, DamageFormula.MultiplierPermille(balance, 4, 4, 350));

        UnitDef ram = Sim.SimTestData.Real.Units.Single(u => u.Id == "orc_ram");
        UnitDef wolf = Sim.SimTestData.Real.Units.Single(u => u.Id == "wolf");
        UnitDef warrior = Sim.SimTestData.Real.Units.Single(u => u.Id == "orc_warrior");
        Assert.Equal((3000, 0, 350), (DamageFormula.StructureCounterPermille(balance, ram), DamageFormula.StructureCounterPermille(balance, wolf),
            DamageFormula.StructureCounterPermille(balance, warrior)));
        Assert.Equal(0, DamageFormula.CounterPermille(balance, ram, warrior));
    }

    /// <summary>Б5 (S8): the defenders of a front are counted near it (assault.json frontDefenderTiles), not on the whole map.</summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheDefendersAreCountedAtTheFront()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 20, 5);
        int radius = sim.Content.Assault.FrontDefenderTiles;
        Spawn(sim, "unit_guard", FactionIds.Player, x + 1, y + 2);
        Spawn(sim, "unit_guard", FactionIds.Player, x + 1 + radius, y + 2);
        Spawn(sim, "unit_guard", FactionIds.Player, x + 2 + radius, y + 2);
        Spawn(sim, "orc_warrior", Orc, x + 1, y + 3);

        int front = SiegeTestWorld.Tile(sim, x + 1, y + 2);
        Assert.Equal(2, Fortifications.DefendersNear(sim, front, FactionIds.Player, radius));
        Assert.Equal(1, Fortifications.DefendersNear(sim, front, Orc, radius));
        Assert.Equal(0, Fortifications.DefendersNear(sim, SiegeTestWorld.Tile(sim, x + 19, y), FactionIds.Player, 2));
    }

    // Four swordsmen and two archers of the player against five orc warriors and two orc archers, in the open.
    private static Simulation Skirmish()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        StockArrows(sim, 50);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 12, 12);
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim, "unit_guard", FactionIds.Player, x + 2 + i, y + 2);
        }

        Spawn(sim, "unit_archer", FactionIds.Player, x + 3, y + 1);
        Spawn(sim, "unit_archer", FactionIds.Player, x + 4, y + 1);
        for (int i = 0; i < 5; i++)
        {
            Spawn(sim, "orc_warrior", Orc, x + 2 + i, y + 9);
        }

        Spawn(sim, "orc_archer", Orc, x + 3, y + 10);
        Spawn(sim, "orc_archer", Orc, x + 5, y + 10);
        return sim;
    }
}
