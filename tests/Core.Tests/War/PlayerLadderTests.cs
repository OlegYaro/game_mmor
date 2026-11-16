using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Siege;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The player's assault ladders by right click and the storm of a gate (wave 5b-1, ADR 0028, 06_siege_research §4.2,
/// 07_critic_siege С20): the soldiers carry a ladder to the enemy wall, set it up for its wood, climb it and fight on; the
/// shooters cover its foot; a ram and its escort storm a gate until it breaks.
/// </summary>
public sealed class PlayerLadderTests
{
    private static SiegeBalanceDef Siege => Sim.SimTestData.Real.Siege;

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-02")]
    public void SoldiersCarryALadderToTheEnemyWallSetItUpForItsWoodAndClimbIt()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        List<EntityId> guards = Guards(sim, 3);
        Give(sim, "wood", 30);
        int wood = Count(sim, "wood");
        Assert.Null(CommandOrders.WhyNotLadder(sim, new UnitSelection(guards), wall));

        sim.Enqueue(new CommandLadderCommand(new UnitSelection(guards), wall));
        sim.Step();
        Assert.All(guards, g => Assert.Equal(CombatOrderKind.Ladder, world.CombatOrders.Get(g).Kind));
        int foot = LadderRules.FootTileOf(sim, wall);
        Assert.All(guards, g => Assert.Equal(foot, Stand(sim, g)));

        StepUntil(sim, () => LadderOrders.LadderAt(world, wall) != EntityId.None, 1500);
        EntityId ladder = LadderOrders.LadderAt(world, wall);
        Assert.NotEqual(EntityId.None, ladder);
        Assert.Equal(wood - Siege.LadderCost![0].Count, Count(sim, "wood"));
        Assert.Equal(0, world.Ladders.Get(ladder).Party); // no raid: the ladder belongs to the player by its wall

        StepUntil(sim, () => world.Ladders.Get(ladder).State == LadderState.Up, Siege.LadderPlaceTicks + 5);
        Assert.All(guards, g => Assert.Equal(wall, Stand(sim, g)));
        // Iteration 2 (Б1, Б5): each climber gets onto the wall in its turn, one a tile up there, and may jump down inside after a
        // target at once (before, the three stood on the ladder's wall tile together and nobody got further).
        var climbed = new HashSet<EntityId>();
        StepUntil(sim, () =>
        {
            climbed.UnionWith(guards.Where(g => world.SiegeHooks.RaiseAt(Tile(sim, g)) >= 2));
            return guards.All(g => world.CombatOrders.Get(g).Kind == CombatOrderKind.Hold);
        }, 1500);
        Assert.All(guards, g => Assert.Equal(CombatStance.Aggressive, world.CombatOrders.Get(g).Stance));
        Assert.All(guards, g => Assert.Contains(g, climbed));
        Assert.Equal(wood - Siege.LadderCost[0].Count, Count(sim, "wood")); // one ladder, one cost
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheEnemyPushesOffThePlayersEmptyLadder()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        EntityId guard = Guards(sim, 1)[0];
        Give(sim, "wood", 30);
        sim.Enqueue(new CommandLadderCommand(new UnitSelection([guard]), wall));
        StepUntil(sim, () => LadderOrders.LadderAt(world, wall) != EntityId.None, 1500);
        EntityId ladder = LadderOrders.LadderAt(world, wall);
        sim.Enqueue(new DevKillCommand(guard));
        StepUntil(sim, () => world.Ladders.Get(ladder).State == LadderState.Up, Siege.LadderPlaceTicks + 5);

        // An orc on the wall top next to the foot pushes the empty ladder off: the ladder's side is the player's, not its own.
        int foot = world.Ladders.Get(ladder).FootTile;
        EntityId orc = Spawn(sim, "orc_warrior", Orc, wall % world.Size, wall / world.Size);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, wall, EntityId.None, CombatStance.Hold, sim.Tick)));
        StepUntil(sim, () => !world.Ladders.Has(ladder), Siege.PushTicks + 10);
        Assert.False(world.Ladders.Has(ladder));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.LadderPushed && e.Reason == "pushed" && e.X == foot % world.Size);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-UI-11")]
    public void ALadderOrderIsTurnedDownWithAReason()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        List<EntityId> guards = Guards(sim, 2);
        var units = new UnitSelection(guards);
        Assert.Equal(CommandOrders.NoLadderWood, CommandOrders.WhyNotLadder(sim, units, wall));
        Give(sim, "wood", 30);
        Assert.Null(CommandOrders.WhyNotLadder(sim, units, wall));

        // Not a wall: the ground; the player's own wall; nobody who carries ladders.
        Assert.Equal(CommandOrders.NotAnEnemyWall, CommandOrders.WhyNotLadder(sim, units, Tile(sim, guards[0])));
        List<EntityId> archers = Guards(sim, 2, "unit_archer");
        Assert.Equal(CommandOrders.NoLadderCarrier, CommandOrders.WhyNotLadder(sim, new UnitSelection(archers), wall));

        sim.Enqueue(new CommandLadderCommand(new UnitSelection(archers), wall));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == CommandLadderCommand.KindName
            && e.Reason == CommandOrders.NoLadderCarrier);

        // Archers with a guard: the guard carries, the archers walk out from the foot to cover it.
        sim.Enqueue(new CommandLadderCommand(new UnitSelection([guards[0], .. archers]), wall));
        sim.Step();
        Assert.Equal(CombatOrderKind.Ladder, world.CombatOrders.Get(guards[0]).Kind);
        int foot = LadderRules.FootTileOf(sim, wall);
        int size = world.Size;
        foreach (EntityId archer in archers)
        {
            CombatOrder order = world.CombatOrders.Get(archer);
            Assert.Equal(CombatOrderKind.Move, order.Kind);
            int d = AgentMovement.Distance(order.Tile % size, order.Tile / size, foot % size, foot / size);
            Assert.InRange(d, 1, CommandOrders.LadderCoverTiles + 3);
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ALadderOrderOnTheOwnWallIsTurnedDown()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 13, 14);
        SiegeTestWorld.Ring(sim, x, y, 9);
        EntityId guard = Spawn(sim, "unit_guard", FactionIds.Player, x + 4, y - 1);
        Give(sim, "wood", 30);
        Assert.Equal(CommandOrders.NotAnEnemyWall, CommandOrders.WhyNotLadder(sim, new UnitSelection([guard]), SiegeTestWorld.Tile(sim, x + 4, y)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheCarrierWithoutWoodAtTheFootStops()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        EntityId guard = Guards(sim, 1)[0];
        Give(sim, "wood", Siege.LadderCost![0].Count);
        sim.Enqueue(new CommandLadderCommand(new UnitSelection([guard]), wall));
        sim.Step();
        BuildingRules.Spend(sim, [new ItemAmountDef("wood", Count(sim, "wood"))]);
        StepUntil(sim, () => world.CombatOrders.Get(guard).Kind != CombatOrderKind.Ladder, 1500);
        Assert.Equal(CombatOrderKind.Hold, world.CombatOrders.Get(guard).Kind);
        Assert.Equal(EntityId.None, LadderOrders.LadderAt(world, wall));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Reason == CommandOrders.NoLadderWood);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-09")]
    public void ARamAndItsEscortStormTheGateUntilItBreaks()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).First(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        (int hx, int hy) = TileOf(sim, world.HeroEntity);
        (int rx, int ry) = PassableAt(sim, hx, hy, 2);
        EntityId ram = Spawn(sim, "orc_ram", FactionIds.Player, rx, ry);
        List<EntityId> guards = Guards(sim, 2);
        Assert.Null(CommandOrders.WhyNotBreach(sim, gate));
        Assert.Equal(CommandOrders.NotAnEnemyGate, CommandOrders.WhyNotBreach(sim, world.Buildings.Entities.ToArray().First(b => world.Buildings.Get(b).Settlement == Building.PlayerSettlement)));

        sim.Enqueue(new CommandBreachCommand(new UnitSelection([ram, world.HeroEntity, .. guards]), gate));
        sim.Step();
        Assert.Equal(CombatOrderKind.Objective, world.CombatOrders.Get(ram).Kind);
        Assert.True(world.CombatOrders.Get(ram).ByPlayer);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Subject == world.HeroEntity && e.Reason == CommandOrders.IsHero);

        StepUntil(sim, () => world.Durabilities.Get(gate).Hp == 0, 4000);
        Assert.Equal(0, world.Durabilities.Get(gate).Hp);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.GateBroken && e.Other == ram);
        sim.Step(2);
        Assert.Equal(CombatOrderKind.Hold, world.CombatOrders.Get(ram).Kind);
        Assert.Equal(CombatStance.Hold, world.CombatOrders.Get(ram).Stance);
        Assert.All(guards.Where(g => CombatRules.IsAlive(sim, g)), g => Assert.Equal(CombatStance.Aggressive, world.CombatOrders.Get(g).Stance));
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-09")]
    public void InTheRaidAClimberGoesBackToTheAssaultOnceUpOnTheWall()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        List<EntityId> followers = PlayerRaidTestWorld.Followers(sim, 2);
        PlayerRaidTestWorld.Aim(sim, camp.Id, "plunder");
        Give(sim, "wood", 30);
        sim.Enqueue(new CommandLadderCommand(new UnitSelection(followers), wall));
        sim.Step();
        EntityId ladder = EntityId.None;
        StepUntil(sim, () => (ladder = LadderOrders.LadderAt(world, wall)) != EntityId.None, 1500);
        Assert.True(Core.Raids.PlayerRaidRules.TryGetParty(world, out PartyRecord party));
        Assert.Equal(party.Id, world.Ladders.Get(ladder).Party);
        StepUntil(sim, () => followers.Any(f => world.CombatOrders.TryGet(f, out CombatOrder o) && o.Kind != CombatOrderKind.Ladder), 1500);
        EntityId up = followers.First(f => !world.CombatOrders.TryGet(f, out CombatOrder o) || o.Kind != CombatOrderKind.Ladder);
        Assert.True(!world.CombatOrders.TryGet(up, out CombatOrder after) || !after.ByPlayer, "the raid's assault takes the climber back");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-COMBAT")]
    public void AFleeingCarrierSetsNoLadderUntilItsSquadRallied()
    {
        (Simulation sim, SettlementRecord camp, int wall) = CampWithoutGuards();
        GameWorld world = sim.World!;
        List<EntityId> guards = Guards(sim, 2);
        Give(sim, "wood", 30);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks); // the squad forms
        sim.Enqueue(new CommandLadderCommand(new UnitSelection(guards), wall));
        sim.Step();

        // Iteration 2 (Б8, 3b-4): the squad breaks on the way; its fighters run to the rally point and the ladder order waits (a runner
        // used to turn back to the foot and set the ladder up, again and again, without ever climbing it).
        int index = world.Combat.SquadIndexOf(guards[0]);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = 0 };
        Core.Combat.Morale.Judge(sim, world, index, Core.Combat.Morale.CauseLosses);
        Assert.All(guards, g => Assert.True(Squads.IsFleeing(world, g)));
        for (int i = 0; i < 300 && guards.Any(g => Squads.IsFleeing(world, g)); i++)
        {
            sim.Step();
            Assert.Equal(EntityId.None, LadderOrders.LadderAt(world, wall));
        }

        Assert.All(guards.Where(g => Squads.IsFleeing(world, g)), g => Assert.Equal(CombatOrderKind.Ladder, world.CombatOrders.Get(g).Kind));
    }

    // The test camp on the map with its garrison gone and the hero in front of it; a wall of it whose foot is on the hero's side.
    private static (Simulation Sim, SettlementRecord Camp, int Wall) CampWithoutGuards()
    {
        (Simulation sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        camp = PlayerRaidTestWorld.Materialize(sim, camp, 14);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        GameWorld world = sim.World!;
        (int hx, int hy) = TileOf(sim, world.HeroEntity);
        int size = world.Size;
        int best = -1;
        int bestDistance = int.MaxValue;
        foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
        {
            Building b = world.Buildings.Get(building);
            if (Construction.DefOf(sim.Content, b).Id != "wall")
            {
                continue;
            }

            int tile = (b.Y * size) + b.X;
            int foot = LadderRules.FootTileOf(sim, tile);
            int d = foot < 0 ? int.MaxValue : AgentMovement.Distance(hx, hy, foot % size, foot / size);
            if (foot >= 0 && world.PathfinderFor(PathSide.Player).IsReachable(hx, hy, foot % size, foot / size) && d < bestDistance)
            {
                (best, bestDistance) = (tile, d);
            }
        }

        Assert.True(best >= 0);
        return (sim, camp, best);
    }

    private static List<EntityId> Guards(Simulation sim, int count, string unit = "unit_guard")
    {
        GameWorld world = sim.World!;
        (int hx, int hy) = TileOf(sim, world.HeroEntity);
        var list = new List<EntityId>();
        for (int r = 1; r < 8 && list.Count < count; r++)
        {
            for (int y = hy - r; y <= hy + r && list.Count < count; y++)
            {
                for (int x = hx - r; x <= hx + r && list.Count < count; x++)
                {
                    if (Math.Max(Math.Abs(x - hx), Math.Abs(y - hy)) == r && world.Pathfinder.Grid.Contains(x, y) && world.Pathfinder.Grid.IsPassable(x, y)
                        && world.SiegeHooks.RaiseAt((y * world.Size) + x) == 0 && world.PathfinderFor(PathSide.Player).IsReachable(hx, hy, x, y)
                        && world.Combatants.Entities.ToArray().All(e => TileOf(sim, e) != (x, y)))
                    {
                        list.Add(Spawn(sim, unit, FactionIds.Player, x, y));
                    }
                }
            }
        }

        Assert.Equal(count, list.Count);
        return list;
    }

    private static int Stand(Simulation sim, EntityId fighter) => LadderOrders.StandTileOf(sim, sim.World!, sim.World!.CombatOrders.Get(fighter));

    private static int Tile(Simulation sim, EntityId entity)
    {
        (int x, int y) = TileOf(sim, entity);
        return (y * sim.World!.Size) + x;
    }
}
