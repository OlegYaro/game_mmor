using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Save;
using Core.Siege;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Walls, gates, ladders and the assault (slice C4, ADR 0014, <c>docs/research/siege-walls.md</c> «Как проверить»): walking
/// on the walls, gates for one's own side and breaches for the other, restoration, ladders as ramps, climbing, pushing off
/// and falling, the breach cost against a detour, cover, line of fire, height in melee, placement rules and saves.
/// </summary>
public sealed class SiegeTests
{
    private static SiegeBalanceDef Siege => Sim.SimTestData.Real.Siege;

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-BUILD-07")]
    public void ResidentsWalkOnTheWallFromTheStairsButNotFromTheGround()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 5);
        WallLine(sim, x + 1, x + 8, y + 2);
        Fort(sim, "wall_stairs", x + 1, y + 3);
        PassabilityGrid grid = world.Pathfinder.Grid;
        int ground = world.Map.Terrain.GetHeight(x + 4, y + 2);

        Assert.Equal(ground + 2, grid.HeightAt(x + 4, y + 2));
        Assert.True(grid.IsPassable(x + 4, y + 2)); // the occupied wall tile is walked on
        Assert.False(grid.CanStep(x + 4, y + 3, 3)); // ground inside -> wall top
        Assert.False(grid.CanStep(x + 4, y + 1, 1)); // ground outside -> wall top
        Assert.Equal(2, SiegeHooks.RaiseAt(world, x + 4, y + 2));
        Assert.Equal(1, SiegeHooks.RaiseAt(world, x + 1, y + 3));

        // A farmer told to the far end of the wall climbs the stairs and walks along the top.
        EntityId farmer = Soldier(sim, "farmer", x + 6, y + 4);
        Assert.True(AgentMovement.TryPlan(sim, world, farmer, Tile(sim, x + 8, y + 2), 0, sprint: false, out Mover mover));
        Assert.Contains(Tile(sim, x + 1, y + 3), mover.Path);
        world.Movers.Get(farmer) = mover;
        StepUntil(sim, () => TileOf(sim, farmer) == (x + 8, y + 2), 600);

        // Both sides walk the same tops: the AI grid shares the raise.
        Assert.Equal(ground + 2, world.PathfinderFor(PathSide.Ai).Grid.HeightAt(x + 4, y + 2));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ADiagonalWallIsNoWalkway()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 6, 6);
        for (int i = 1; i <= 4; i++)
        {
            Fort(sim, "wall", x + i, y + i);
        }

        Fort(sim, "wall_stairs", x, y + 1);
        Assert.False(world.Pathfinder.Grid.CanStep(x + 1, y + 1, 4));
        Assert.False(world.Pathfinder.IsReachable(x + 1, y + 1, x + 2, y + 2));
        Assert.True(world.Pathfinder.IsReachable(x, y + 3, x + 1, y + 1)); // the first one has its stairs
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    public void OwnGatesArePassableTheEnemyStopsAndBreaksThemAndTheBreachLetsEveryoneIn()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 9, 9);
        EntityId gate = Ring(sim, x, y, 9);
        Building g = world.Buildings.Get(gate);
        int gateTile = Tile(sim, g.X, g.Y);
        (int cx, int cy) = (x + 4, y + 4);
        Assert.Equal(500, world.Durabilities.Get(gate).Hp);

        // The player's side walks out through its own gate at the ground's price.
        List<int> way = PathOf(sim, PathSide.Player, cx, cy, g.X, g.Y + 3);
        Assert.Contains(way, t => world.Walls.Layer.TryGetGate(t, out _, out _));
        Assert.True(world.SiegeHooks.CanEnter(PathSide.Player, gateTile + world.Size, gateTile));
        Assert.False(world.SiegeHooks.CanEnter(PathSide.Ai, gateTile + world.Size, gateTile));
        Assert.Equal(110, SiegeHooks.BreachCost(Siege, 500));

        // An orc going for a farmer inside stops in front of the gate and strikes it until it breaks, then walks in.
        EntityId farmer = Dummy(sim, cx, cy);
        (int ox, int oy) = PassableNear(sim, g.X, g.Y + 4);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        int struck = StepUntil(sim, () => world.Durabilities.Get(gate).Hp < 500, 600);
        (int sx, int sy) = TileOf(sim, orc);
        Assert.Equal(g.Y + 1, sy); // in front of the gate, outside
        Assert.InRange(sx, g.X - 1, g.X + 2);
        Assert.True(CombatantOf(sim, farmer).Hp > 0);
        StepUntil(sim, () => world.Durabilities.Get(gate).Hp == 0, 8000); // one warrior at 350 permille of its blow
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.GateBroken && e.Subject == gate);
        Assert.True(world.SiegeHooks.CanEnter(PathSide.Ai, gateTile + world.Size, gateTile));
        StepUntil(sim, () => !CombatRules.IsAlive(sim, farmer) || CombatantOf(sim, farmer).Hp < 40, 600);
        (int ix, int iy) = TileOf(sim, orc);
        Assert.True(iy < g.Y, $"the orc is inside ({ix},{iy}) after striking from tick {struck}");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void AGateIsWholeAgain2250TicksAfterTheLastDamageAndABrokenOneOnlyWhenFree()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 9, 9);
        EntityId gate = Ring(sim, x, y, 9);
        Building g = world.Buildings.Get(gate);
        Assert.Equal(2250, Siege.GateRestoreTicks);

        Fortifications.Damage(sim, gate, 120, EntityId.None);
        long hit = sim.Tick;
        sim.Step((int)(hit + Siege.GateRestoreTicks - 1 - sim.Tick));
        Assert.Equal(380, world.Durabilities.Get(gate).Hp);
        sim.Step();
        Assert.Equal(500, world.Durabilities.Get(gate).Hp);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.GateRestored && e.Subject == gate);

        // Broken, with someone standing in the gateway: it waits until the way is free.
        Fortifications.Damage(sim, gate, 500, EntityId.None);
        EntityId farmer = Dummy(sim, g.X, g.Y);
        sim.Step(Siege.GateRestoreTicks + 5);
        Assert.Equal(0, world.Durabilities.Get(gate).Hp);
        Put(sim, farmer, x + 4, y + 4);
        sim.Step();
        Assert.Equal(500, world.Durabilities.Get(gate).Hp);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheBreachCostSendsTheEnemyThroughAWeakGateAndAroundAStrongOne()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 24, 7);
        int gx = x + 11;
        WallLine(sim, x + 1, gx - 1, y + 3);
        EntityId gate = Fort(sim, "gate", gx, y + 3);
        WallLine(sim, gx + 2, x + 22, y + 3);

        bool ThroughGate(PathSide side) => PathOf(sim, side, gx, y + 1, gx, y + 5).Contains(Tile(sim, gx, y + 3)) ||
            PathOf(sim, side, gx, y + 1, gx, y + 5).Contains(Tile(sim, gx + 1, y + 3));

        // A wooden gate (110) is cheaper than walking around the wall's end; for its own side it is just ground.
        Assert.True(ThroughGate(PathSide.Ai));
        Assert.True(ThroughGate(PathSide.Player));

        // A banded gate's health (1500: 310) makes the detour cheaper.
        world.Durabilities.Get(gate) = new Durability(1500, Durability.NeverDamaged);
        Assert.False(ThroughGate(PathSide.Ai));
        Assert.True(ThroughGate(PathSide.Player));

        // A breach costs the ground again.
        world.Durabilities.Get(gate) = new Durability(0, sim.Tick);
        Assert.True(ThroughGate(PathSide.Ai));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    public void ALadderIsARampOntoTheWallClimbersAreSlowAndVulnerable()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 6);
        WallLine(sim, x + 1, x + 8, y + 3);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        int wall = Tile(sim, x + 4, y + 3);
        Assert.False(world.PathfinderFor(PathSide.Ai).IsReachable(x + 4, y + 1, x + 4, y + 3));

        // An orc warrior on the ground outside sets a ladder; a guard is no ladder carrier, and one ladder per spot.
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 4, y + 2);
        EntityId ladder = LadderRules.TryPlace(sim, orc, wall);
        Assert.NotEqual(EntityId.None, ladder);
        Assert.Equal(LadderState.Placing, world.Ladders.Get(ladder).State);
        Assert.Equal("too_close", LadderRules.CheckPlace(sim, Spawn(sim, "orc_warrior", Orc, x + 5, y + 2), Tile(sim, x + 5, y + 3), out _));
        Assert.Equal("no_ladder_carrier", LadderRules.CheckPlace(sim, Spawn(sim, "orc_archer", Orc, x + 2, y + 2), Tile(sim, x + 2, y + 3), out _));
        Assert.Equal(0, grid.RaiseAt(x + 4, y + 2));

        sim.Step(Siege.LadderPlaceTicks);
        Assert.Equal(LadderState.Up, world.Ladders.Get(ladder).State);
        Assert.Equal(1, grid.RaiseAt(x + 4, y + 2));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.LadderPlaced);
        Assert.True(world.PathfinderFor(PathSide.Ai).IsReachable(x + 4, y, x + 4, y + 3));
        Assert.Contains(Tile(sim, x + 4, y + 2), PathOf(sim, PathSide.Ai, x + 4, y, x + 6, y + 3));

        // On the ladder: climbing, Defense −3, four times slower onto it.
        Assert.True(world.SiegeHooks.IsClimbing(orc));
        int defense = CombatRules.DefenseAgainst(sim, world, EntityId.None, orc, 0, melee: false);
        Assert.Equal(sim.Content.Get<UnitDef>(Id(sim, "orc_warrior")).Defense - Siege.ClimbDefensePenalty, defense);
        int step = AgentMovement.StepCost(world, 3, Tile(sim, x + 4, y + 1), Tile(sim, x + 4, y + 2));
        Assert.Equal(AgentMovement.StepCost(world, 3, Tile(sim, x + 3, y + 1), Tile(sim, x + 3, y + 2)) * Siege.ClimbStepPermille / 1000, step);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ADefenderPushesAnEmptyLadderOffAndABrokenLadderDropsItsClimber()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 14, 6);
        WallLine(sim, x + 1, x + 12, y + 3);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 3, y + 2);
        EntityId ladder = LadderRules.TryPlace(sim, orc, Tile(sim, x + 3, y + 3));
        EntityId second = Spawn(sim, "orc_warrior", Orc, x + 10, y + 2);
        EntityId other = LadderRules.TryPlace(sim, second, Tile(sim, x + 10, y + 3));
        sim.Step(Siege.LadderPlaceTicks);
        Assert.Equal(LadderState.Up, world.Ladders.Get(ladder).State);

        // Broken while the orc stands on it: the orc falls and loses a quarter of its health.
        int hp = CombatantOf(sim, second).Hp;
        LadderRules.Damage(sim, other, Siege.LadderHp);
        sim.Step();
        Assert.False(world.Ladders.Has(other));
        Assert.Equal(hp - (UnitHp(sim, "orc_warrior") * Siege.FallDamagePermille / 1000), CombatantOf(sim, second).Hp);
        Assert.Equal(0, world.Walls.Layer.RaiseAt(x + 10, y + 2));

        // A guard on the wall next to the first ladder cannot start pushing while the orc is on it; once it is empty, 20 ticks.
        EntityId guard = Dummy(sim, x + 3, y + 3);
        sim.Step(5);
        Assert.Equal(0, world.Ladders.Get(ladder).StateTicks);
        CombatRules.DevKill(sim, orc);
        CombatRules.DevKill(sim, second);
        sim.Step(Siege.PushTicks);
        Assert.False(world.Ladders.Has(ladder));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.LadderPushed && e.Reason == "pushed");
        Assert.Equal(0, world.Walls.Layer.RaiseAt(x + 3, y + 2));
        Assert.True(CombatRules.IsAlive(sim, guard));
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void CoverLineOfFireTowerRangeAndHeight()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 14, 9, level: false);
        WallLine(sim, x + 1, x + 4, y + 4);
        WallLine(sim, x + 5, x + 8, y + 4, level: 2);
        Fort(sim, "tower", x + 9, y + 3);
        EntityId stoneTower = Fort(sim, "tower", x + 11, y + 3, level: 2);
        EntityId orcArcher = Spawn(sim, "orc_archer", Orc, x + 3, y + 1);
        EntityId onPalisade = Soldier(sim, "archer", x + 2, y + 4);
        EntityId onStone = Soldier(sim, "archer", x + 6, y + 4);
        EntityId onTower = Soldier(sim, "archer", x + 9, y + 4);
        EntityId onStoneTower = Soldier(sim, "archer", x + 11, y + 4);
        EntityId behind = Soldier(sim, "archer", x + 3, y + 7);
        ISiegeHooks hooks = world.SiegeHooks;

        Assert.Equal(300, hooks.CoverPermille(orcArcher, onPalisade));
        Assert.Equal(500, hooks.CoverPermille(orcArcher, onStone));
        Assert.Equal(500, hooks.CoverPermille(orcArcher, onTower));
        Assert.Equal(650, hooks.CoverPermille(orcArcher, onStoneTower));
        Assert.Equal(0, hooks.CoverPermille(onStone, onPalisade)); // shooter as high as the target
        Assert.Equal(0, hooks.CoverPermille(onPalisade, orcArcher)); // target on the ground

        // The wall stops shots from the ground; from the top one shoots over it.
        Assert.False(hooks.LineOfFire(Tile(sim, x + 3, y + 7), Tile(sim, x + 3, y + 1)));
        Assert.False(hooks.LineOfFire(Tile(sim, x + 3, y + 1), Tile(sim, x + 3, y + 7)));
        Assert.True(hooks.LineOfFire(Tile(sim, x + 2, y + 4), Tile(sim, x + 3, y + 1)));
        Assert.True(hooks.LineOfFire(Tile(sim, x + 3, y + 1), Tile(sim, x + 2, y + 4)));
        Assert.True(hooks.LineOfFire(Tile(sim, x + 3, y + 7), Tile(sim, x + 6, y + 7)));

        // A tower adds range; standing higher adds Defense in melee.
        Combatant archer = CombatantOf(sim, onTower);
        int baseRange = sim.Content.Get<UnitDef>(archer.Unit).Range;
        Assert.Equal(baseRange + 2, WeaponTiers.StatsOf(sim, onTower, archer, 0).Range);
        Assert.Equal(baseRange + 3, WeaponTiers.StatsOf(sim, onStoneTower, CombatantOf(sim, onStoneTower), 0).Range);
        Assert.Equal(baseRange, WeaponTiers.StatsOf(sim, behind, CombatantOf(sim, behind), 0).Range);
        Assert.Equal(Siege.HeightDefenseBonus, hooks.HeightDefenseBonus(orcArcher, onPalisade));
        Assert.Equal(0, hooks.HeightDefenseBonus(onPalisade, orcArcher));
        Assert.Equal(2, hooks.RaiseAt(Tile(sim, x + 12, y + 4)));
        Assert.NotEqual(EntityId.None, stoneTower);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void NobodyStrikesUpOrDownAWall()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 6);
        WallLine(sim, x + 1, x + 8, y + 3);
        EntityId guard = Soldier(sim, "guard", x + 4, y + 3);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 4, y + 2);
        sim.Step(200);
        Assert.Equal(UnitHp(sim, "unit_guard"), CombatantOf(sim, guard).Hp);
        Assert.Equal(UnitHp(sim, "orc_warrior"), CombatantOf(sim, orc).Hp);
        Assert.Empty(world.Combat.Projectiles);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ShotsFromBelowHitTheBattlementsByTheCombatStream()
    {
        int ShotsToKill(int wallLevel, bool onWall)
        {
            Simulation sim = NewSiege();
            GameWorld world = sim.World!;
            (int x, int y) = FlatArea(sim, 8, 8);
            WallLine(sim, x + 1, x + 6, y + 4, wallLevel);
            EntityId target = Dummy(sim, x + 3, y + (onWall ? 4 : 5));
            Spawn(sim, "orc_archer", Orc, x + 3, y + 1);
            int fired = world.Combat.NextProjectileId;
            StepUntil(sim, () => !CombatRules.IsAlive(sim, target), 20_000);
            return world.Combat.NextProjectileId - fired;
        }

        // The ground behind the wall is out of the line of fire: count shots on the wall top only.
        int palisade = ShotsToKill(1, onWall: true);
        int stone = ShotsToKill(2, onWall: true);
        Assert.True(stone > palisade, $"stone {stone} vs palisade {palisade}");
        Assert.Equal(palisade, ShotsToKill(1, onWall: true)); // the same rolls every run
    }

    [Fact]
    [Trait("Req", "FR-BUILD-07")]
    [Trait("Req", "FR-BUILD-08")]
    public void StairsNeedAWallGatesAWallLineAndBuildingRequirementsCountFinishedOnes()
    {
        Simulation sim = NewSettlement();
        Village(sim);
        GameWorld world = sim.World!;
        Assert.Equal(0, Construction.CountFinished(sim, "wall"));
        Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "wall_stairs", 1);
        (int x, int y) = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "wall", minDistance: 4);
        Assert.Equal(BuildResult.NotNextToWall, Construction.CheckPlacement(sim, "wall_stairs", x, y, 0).Reason);
        EntityId first = Core.Tests.Buildings.BuildingTestWorld.Place(sim, "wall", x, y);

        Assert.Equal(0, Construction.CountFinished(sim, "wall")); // still under construction
        Assert.False(world.Pathfinder.Grid.IsPassable(x, y));
        Core.Tests.Buildings.BuildingTestWorld.StepUntilActive(sim, first);
        Assert.Equal(1, Construction.CountFinished(sim, "wall"));
        Assert.True(world.Pathfinder.Grid.IsPassable(x, y));
        Assert.Equal(2, world.Walls.Layer.RaiseAt(x, y));
        var requirement = new RequirementDef("building", "wall", 2);
        var level = new BuildingLevelDef([], 1, 1, [requirement]);
        Assert.Equal(requirement, Construction.FirstUnmetRequirement(sim, level));

        // Stairs next to it are fine; a gate must continue the line.
        int[] dx = [1, 0, -1, 0];
        int[] dy = [0, 1, 0, -1];
        bool stairs = false;
        for (int d = 0; d < 4 && !stairs; d++)
        {
            PlacementResult check = Construction.CheckPlacement(sim, "wall_stairs", x + dx[d], y + dy[d], 0);
            stairs = check.IsOk;
        }

        Assert.True(stairs);
        Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "gate", 1);
        bool lined = false;
        bool refused = false;
        foreach ((int gx, int gy, int rotation) in new[] { (x + 1, y, 0), (x - 2, y, 0), (x, y + 1, 1), (x, y - 2, 1), (x + 3, y, 0), (x, y + 3, 1) })
        {
            BuildResult result = Construction.CheckPlacement(sim, "gate", gx, gy, rotation).Reason;
            lined |= result == BuildResult.Ok;
            refused |= result == BuildResult.NotInWallLine;
        }

        Assert.True(lined);
        Assert.True(refused);

        // Demolishing the wall drops its raise.
        Core.Tests.Buildings.BuildingTestWorld.Order(sim, new DemolishBuildingCommand(first));
        Assert.Equal(0, world.Walls.Layer.RaiseAt(x, y));
        Assert.True(world.Pathfinder.Grid.IsPassable(x, y));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAnAssaultContinuesLikeTheUninterruptedRun()
    {
        static Simulation Assault()
        {
            Simulation sim = NewSiege();
            (int x, int y) = FlatArea(sim, 9, 9);
            Ring(sim, x, y, 9);
            Dummy(sim, x + 4, y + 4);
            Soldier(sim, "archer", x + 2, y + 8);
            EntityId carrier = Spawn(sim, "orc_warrior", Orc, x + 6, y - 1);
            Assert.NotEqual(EntityId.None, LadderRules.TryPlace(sim, carrier, Tile(sim, x + 6, y)));
            (int ox, int oy) = PassableNear(sim, x + 4, y + 12);
            Spawn(sim, "orc_warrior", Orc, ox, oy);
            Spawn(sim, "orc_archer", Orc, ox, oy);
            return sim;
        }

        Simulation sim = Assault();
        Simulation twin = Assault();
        GameWorld world = sim.World!;
        StepUntil(sim, () => world.Ladders.Values.ToArray().Any(l => l.State == LadderState.Up)
            && world.Durabilities.Values.ToArray().Any(d => d.Hp is > 0 and < 500), 2000);
        twin.Step((int)(sim.Tick - twin.Tick));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(1, SiegeHooks.RaiseAt(copy.World!, world.Ladders.Values[0].FootTile % world.Size, world.Ladders.Values[0].FootTile / world.Size));
        for (int i = 0; i < 600; i++)
        {
            twin.Step();
            copy.Step();
            Assert.Equal(twin.ComputeHashes().Entries, copy.ComputeHashes().Entries);
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void PeaceWithWallsDrawsNothingFromTheCombatStream()
    {
        Simulation sim = NewSiege();
        (int x, int y) = FlatArea(sim, 9, 9);
        Ring(sim, x, y, 9);
        JobTestWorld.Spawn(sim, "farmer");
        Core.Determinism.Xoshiro256State before = sim.Rng[Core.Determinism.RngStreamId.Combat].GetState();
        sim.Step(3000);
        Assert.Equal(before, sim.Rng[Core.Determinism.RngStreamId.Combat].GetState());
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void DefenderPostsAreTheReachableWallTopsFacingTheThreatFirst()
    {
        Simulation sim = NewSiege();
        ISiegeHooks hooks = sim.World!.SiegeHooks;
        Assert.Empty(hooks.DefenderPosts(sim, 1, Raids.CompassDirection.South)); // no walls yet
        (int x, int y) = FlatArea(sim, 9, 9);
        Ring(sim, x, y, 9);
        Fort(sim, "wall", x + 4, y + 4); // a lone wall tile inside: no stairs, nobody gets up there

        IReadOnlyList<int> south = hooks.DefenderPosts(sim, 1, Raids.CompassDirection.South);
        Assert.Equal(30, south.Count); // the ring but the gate's two tiles
        Assert.DoesNotContain(Tile(sim, x + 4, y + 4), south);
        Assert.Equal(y + 8, south[0] / sim.World.Size);
        Assert.Equal(y, hooks.DefenderPosts(sim, 1, Raids.CompassDirection.North)[0] / sim.World.Size);
        Assert.Equal(x + 8, hooks.DefenderPosts(sim, 1, Raids.CompassDirection.East)[0] % sim.World.Size);
        Assert.Empty(hooks.DefenderPosts(sim, 99, Raids.CompassDirection.South));

        // No party, no plan; a party against a settlement without fortifications gets none either.
        Assert.Same(AssaultPlan.None, hooks.PlanAssault(sim, 1, Tile(sim, x, y + 12)));
        Assert.Same(AssaultPlan.None, hooks.PlanAssault(sim, 1, -1));
    }
}
