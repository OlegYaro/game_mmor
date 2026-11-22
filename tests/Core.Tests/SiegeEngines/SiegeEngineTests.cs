using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Pathfinding;
using Core.Save;
using Core.Siege;
using Core.Siege.Engines;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.SiegeEngines;

/// <summary>
/// The siege engines of wave 4a (Б13–Б15, Б20 trophies; ADR 0035): the catapult that sets up, needs its crew and its stones and breaks a
/// stone wall into a breach that grows whole, the ballista fitted to a tower, the mantlet's shield and push, the workshop's era and
/// blueprint, the trophies of a plundered camp and the v25 tail block of the save.
/// </summary>
public sealed class SiegeEngineTests
{
    private static SiegeBalanceDef Siege => Sim.SimTestData.Real.Siege;

    private static UnitDef Unit(string id) => Sim.SimTestData.Real.Units.Single(u => u.Id == id);

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheStoneBreaksWallsAndTowersThreeTimesAsHardAsGatesAndTheBoltNoBuilding()
    {
        CombatBalanceDef combat = Sim.SimTestData.Real.Combat;
        Assert.True(Siege.WallDurability);
        Assert.Equal(3000, EngineRules.BuildingCounterPermille(combat, Unit("siege_catapult"), "wall"));
        Assert.Equal(3000, EngineRules.BuildingCounterPermille(combat, Unit("siege_catapult"), "tower"));
        Assert.Equal(1000, EngineRules.BuildingCounterPermille(combat, Unit("siege_catapult"), "gate"));
        Assert.Equal(0, EngineRules.BuildingCounterPermille(combat, Unit("siege_ballista"), "wall"));
        Assert.Equal(0, EngineRules.BuildingCounterPermille(combat, Unit("siege_ballista"), "gate"));

        // The gate column repeats the structure column for every blow of before the wave: nothing changes for the ram, the sword, the wolf.
        foreach (string unit in new[] { "orc_ram", "orc_warrior", "unit_guard", "wolf", "unit_villager" })
        {
            Assert.Equal(DamageFormula.StructureCounterPermille(combat, Unit(unit)), EngineRules.BuildingCounterPermille(combat, Unit(unit), "gate"));
        }
    }

    // Scenario 11 (Б14): a stone wall II falls to at most eight stones of a catapult; the breach is ground both sides walk through, and it
    // grows whole again 2250 ticks after the last stone.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-12")]
    public void ACrewedCatapultSetsUpAndBreaksAStoneWallIntoABreachThatGrowsWhole()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        UnitDef catapultUnit = Unit("siege_catapult");
        (int x, int y) = FlatArea(sim, 11, 17, level: false);
        Ring(sim, x, y, 9, wallLevel: 2);
        int wallTile = Tile(sim, x + 6, y + 8);
        EntityId wall = world.Tiles.GetOccupant(x + 6, y + 8);
        Assert.Equal(900, world.Durabilities.Get(wall).Hp);

        EntityId catapult = Spawn(sim, "siege_catapult", Orc, x + 6, y + 14);
        // The crew stands beside it also after the one step it takes on its order before it halts.
        List<EntityId> crew = [Holder(sim, "orc_warrior", Orc, x + 5, y + 13), Holder(sim, "orc_warrior", Orc, x + 7, y + 13), Holder(sim, "orc_warrior", Orc, x + 5, y + 14)];
        Assert.True(CombatRules.SetOrder(sim, catapult, new CombatOrder(CombatOrderKind.Objective, wallTile, wall, CombatStance.Aggressive, sim.Tick)));
        Assert.Equal(3, EngineRules.CrewNear(sim, world, catapult));

        // Packed: it sets up first and shoots only then.
        sim.Step(catapultUnit.PackTicks - 5);
        Assert.False(EngineRules.IsSetUp(sim, catapult));
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.EngineFired);
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.EngineAssembled && e.Subject == catapult), 20);
        Assert.True(EngineRules.IsSetUp(sim, catapult));

        int ticks = StepUntil(sim, () => world.Durabilities.Get(wall).Hp == 0, 2000);
        Assert.True(ticks < 2000, "the wall never fell");
        int stones = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == catapult);
        Assert.InRange(stones, 7, 10); // 900 health, 96–144 a stone (Attack 4 against 8, ×3 on a wall): 7 at best, 10 at worst, 8 on average
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.WallBreached && e.Subject == wall);

        WallTile breach = world.Walls.Layer.At(wallTile);
        Assert.Equal(WallTileKind.Breach, breach.Kind);
        Assert.Equal(0, world.SiegeHooks.RaiseAt(wallTile));
        Assert.Contains(wallTile, PathOf(sim, PathSide.Ai, x + 6, y + 10, x + 6, y + 6));
        Assert.Contains(wallTile, PathOf(sim, PathSide.Player, x + 6, y + 6, x + 6, y + 10));

        // Without its crew it stops; the breach grows whole after the restore time without a stone.
        foreach (EntityId c in crew)
        {
            sim.Enqueue(new DevKillCommand(c));
        }

        sim.Step(2);
        int fired = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == catapult);
        StepUntil(sim, () => world.Durabilities.Get(wall).Hp > 0, Siege.GateRestoreTicks + 50);
        Assert.Equal(fired, world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == catapult));
        Assert.Equal(900, world.Durabilities.Get(wall).Hp);
        Assert.Equal(WallTileKind.Wall, world.Walls.Layer.At(wallTile).Kind);
        Assert.Equal(2, world.SiegeHooks.RaiseAt(wallTile));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ThePlayersCatapultNeedsItsCrewItsStoneAndRoomAndPacksWhenItWalks()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        UnitDef unit = Unit("siege_catapult");
        (int x, int y) = FlatArea(sim, 16, 6);
        EntityId catapult = Holder(sim, "siege_catapult", FactionIds.Player, x + 2, y + 2);
        EntityId near = Holder(sim, "orc_warrior", Orc, x + 4, y + 2); // two tiles: closer than the catapult's least reach

        // No crew: it neither sets up nor shoots.
        sim.Step(unit.PackTicks + 20);
        Assert.Empty(world.Engines.Setups);
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.EngineFired);

        // A crew, but the enemy is too close: still nothing.
        for (int i = 0; i < unit.CrewMin; i++)
        {
            Holder(sim, "unit_guard", FactionIds.Player, x + 1, y + 1 + i);
        }

        sim.Step(unit.PackTicks + 20);
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.EngineFired);

        // Far enough: one stone a shot out of the storages, none without.
        sim.Entities.Destroy(near);
        Holder(sim, "orc_warrior", Orc, x + 10, y + 2);
        TakeAll(sim, "stone");
        Give(sim, "stone", 2);
        int stone = Count(sim, "stone");
        StepUntil(sim, () => world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired) >= 2, unit.PackTicks + (4 * unit.CooldownTicks));
        Assert.Equal(stone - 2, Count(sim, "stone"));
        sim.Step(3 * unit.CooldownTicks);
        Assert.Equal(2, world.CombatEvents.Count(e => e.Kind == CombatEventKind.EngineFired && e.Subject == catapult));

        // It walks: packed again.
        Assert.True(EngineRules.IsSetUp(sim, catapult));
        Assert.True(CombatRules.SetOrder(sim, catapult, new CombatOrder(CombatOrderKind.Move, Tile(sim, x + 2, y + 5), EntityId.None, CombatStance.Hold, sim.Tick)));
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.EnginePacked && e.Subject == catapult), 50);
        Assert.False(EngineRules.IsSetUp(sim, catapult));
        Assert.Equal(-1, EngineRules.SetUpTick(world, catapult));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-02")]
    public void ThePlayersBallistaTakesAnAttackOrderTheMantletDoesNot()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        UnitDef unit = Unit("siege_ballista");
        (int x, int y) = FlatArea(sim, 14, 5);
        EntityId ballista = Spawn(sim, "siege_ballista", FactionIds.Player, x + 1, y + 2);
        EntityId mantlet = Spawn(sim, "siege_mantlet", FactionIds.Player, x + 1, y + 4);
        Holder(sim, "unit_guard", FactionIds.Player, x + 1, y + 1);
        Holder(sim, "unit_guard", FactionIds.Player, x + 2, y + 1);
        EntityId near = Holder(sim, "orc_warrior", Orc, x + 8, y + 2);
        EntityId far = Holder(sim, "orc_warrior", Orc, x + 12, y + 2);
        sim.Enqueue(new CommandAttackCommand(new UnitSelection([ballista, mantlet]), far));
        sim.Step();
        Assert.Equal(far, world.CombatOrders.Get(ballista).Target);
        Assert.False(world.CombatOrders.Has(mantlet));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Subject == mantlet && e.Reason == CommandOrders.Engine);

        int nearHp = CombatantOf(sim, near).Hp;
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.EngineFired && e.Subject == ballista), unit.PackTicks + 10);
        Assert.Equal(far, world.CombatEvents.First(e => e.Kind == CombatEventKind.EngineFired && e.Subject == ballista).Other);
        Assert.Equal(nearHp, CombatantOf(sim, near).Hp);
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    public void ABallistaFittedToATowerIIShootsTheRamFirstAndItsCrewShootsNoArrows()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        BallistaFitDef fit = Siege.BallistaFit!;
        (int x, int y) = FlatArea(sim, 6, 22, level: false);
        EntityId low = Fort(sim, "tower", x + 3, y + 1);
        EntityId tower = Fort(sim, "tower", x + 1, y + 1, level: fit.TowerLevel);
        Assert.Equal(BallistaFits.NotATower, BallistaFits.WhyNotFit(sim, low));
        Assert.Equal(BallistaFits.FitLimit, BallistaFits.WhyNotFit(sim, tower)); // a village has none

        Assert.True(sim.Content.TryGetId("town", out DefId town));
        world.ReachedEra = town;
        TakeAll(sim, fit.FitCost.Select(c => c.Item).ToArray());
        Assert.Equal(SiegeWorks.NoMaterials, BallistaFits.WhyNotFit(sim, tower));
        GiveCost(sim, fit);
        sim.Enqueue(new FitBallistaCommand(tower));
        sim.Step();
        Assert.True(BallistaFits.HasFit(world, tower));
        Assert.Equal(BallistaFits.HasBallista, BallistaFits.WhyNotFit(sim, tower));
        Assert.Equal(sim.Tick + fit.FitTicks, world.Engines.Fits.Single().ReadyTick);

        EntityId first = Holder(sim, "unit_archer", FactionIds.Player, x + 1, y + 1);
        EntityId second = Holder(sim, "unit_archer", FactionIds.Player, x + 2, y + 2);
        StockArrows(sim, 20);
        EntityId ram = Spawn(sim, "orc_ram", Orc, x + 2, y + 20); // out of the archers' reach, in the bolt's (16 + 3)
        int ramHp = CombatantOf(sim, ram).Hp;
        StepUntil(sim, () => sim.Tick >= world.Engines.Fits.Single().ReadyTick, fit.FitTicks + 5);
        Assert.True(BallistaFits.IsCrewing(sim, world, first));
        Assert.True(BallistaFits.IsCrewing(sim, world, second));
        EntityId warrior = Holder(sim, "orc_warrior", Orc, x + 1, y + 8); // in an archer's reach
        int warriorHp = CombatantOf(sim, warrior).Hp;

        sim.Step(60);
        CombatEvent bolt = world.CombatEvents.First(e => e.Kind == CombatEventKind.EngineFired && e.Subject == tower);
        Assert.Equal(ram, bolt.Other);
        Assert.True(CombatantOf(sim, ram).Hp < ramHp, "the bolt struck the ram");
        Assert.Equal(warriorHp, CombatantOf(sim, warrior).Hp); // the crew shot no arrows at the warrior in their reach
    }

    [Theory]
    [Trait("Req", "FR-WAR-15")]
    [InlineData(0, -6, 0, 1, true)] // the shooter north of the mantlet: the tile right south of it
    [InlineData(0, -6, 1, 1, true)]
    [InlineData(0, -6, -1, 1, true)]
    [InlineData(0, -6, 1, 0, false)] // beside it, not behind
    [InlineData(0, -6, 0, -1, false)] // in front of it
    [InlineData(5, 5, -1, -1, true)] // the shooter south-east: behind is north-west
    [InlineData(5, 5, 0, -1, true)]
    [InlineData(5, 5, 1, -1, false)]
    public void TheMantletCoversTheArcOfThreeTilesBehindItsShield(int shooterDx, int shooterDy, int dx, int dy, bool covered)
    {
        const int Size = 64;
        int mantlet = (20 * Size) + 20;
        int shooter = ((20 + shooterDy) * Size) + 20 + shooterDx;
        int tile = ((20 + dy) * Size) + 20 + dx;
        Assert.Equal(covered, Mantlets.InArc(mantlet, tile, shooter, Size, Siege.Mantlet!.CoverArcTiles));
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void TheMantletTakesTheArrowsMeantForTheFighterBehindItAndSlowsWhoeverPushesIt()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 4, 14);
        EntityId archer = Holder(sim, "unit_archer", FactionIds.Player, x + 1, y + 1);
        StockArrows(sim, 40);
        EntityId mantlet = Holder(sim, "siege_mantlet", Orc, x + 1, y + 7);
        EntityId warrior = Holder(sim, "orc_warrior", Orc, x + 1, y + 8);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Attack, -1, warrior, CombatStance.Aggressive, sim.Tick, ByPlayer: true)));
        int hp = CombatantOf(sim, mantlet).Hp;
        sim.Step(300);
        Assert.True(CombatantOf(sim, mantlet).Hp < hp, "no arrow struck the shield");
        Assert.True(CombatantOf(sim, warrior).Hp < UnitHp(sim, "orc_warrior") || !CombatRules.IsAlive(sim, warrior), "the shield stopped every arrow");

        // Push: the orc next to the walking mantlet walks at 700 ‰ of its pace, one far away at its own.
        Simulation push = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld pw = push.World!;
        (int px, int py) = FlatArea(push, 12, 4);
        EntityId shield = Spawn(push, "siege_mantlet", Orc, px + 1, py + 1);
        EntityId pusher = Spawn(push, "orc_warrior", Orc, px + 1, py + 2);
        EntityId far = Spawn(push, "orc_warrior", Orc, px + 10, py + 2);
        Assert.True(AgentMovement.TryPlan(push, pw, shield, Tile(push, px + 6, py + 1), 0, sprint: false, out Mover planned));
        pw.Movers.Get(shield) = planned;
        int step = Unit("orc_warrior").StepTicks;
        Assert.Equal(step * 1000 / Siege.Mantlet!.PushSpeedPermille, Mantlets.PushStepTicks(push, pw, pusher, step));
        Assert.Equal(step, Mantlets.PushStepTicks(push, pw, far, step));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-PROG-01")]
    public void TheWorkshopBuildsAMantletInTheTownAndTheCatapultOnlyInTheFortressWithItsBlueprint()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 8);
        EntityId workshop = Fort(sim, "siege_workshop", x + 2, y + 2);
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        Assert.True(sim.Content.TryGetId("fortress", out DefId fortress));
        world.ReachedEra = town;
        TakeAll(sim, "lumber", "ingot", "stone");
        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotBuild(sim, workshop, "siege_mantlet"));
        Assert.Equal(EngineRules.EraTooLow, SiegeWorks.WhyNotBuild(sim, workshop, "siege_catapult"));
        Assert.Equal(SiegeWorks.NotAnEngineSite, SiegeWorks.WhyNotBuild(sim, workshop, "orc_ram")); // the ram stays at the barracks

        world.ReachedEra = fortress;
        Assert.Equal(EngineRules.NoBlueprint, SiegeWorks.WhyNotBuild(sim, workshop, "siege_catapult"));
        Assert.True(GearRules.LearnEngineBlueprint(sim, "siege_catapult", "ruins"));
        Assert.False(GearRules.LearnEngineBlueprint(sim, "siege_catapult", "ruins"));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.BlueprintFound && e.Name == "siege_catapult");
        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotBuild(sim, workshop, "siege_catapult"));
        Assert.Null(GearRules.RollEngineBlueprint(sim, "ruins")); // known: nothing left to find

        EngineDef mantlet = EngineRules.EngineOf(sim.Content, "siege_mantlet")!;
        foreach (ItemAmountDef cost in mantlet.Cost)
        {
            Give(sim, cost.Item, cost.Count);
        }

        sim.Enqueue(new BuildEngineCommand(workshop, "siege_mantlet"));
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.EngineBuilt && e.Name == "siege_mantlet"), mantlet.BuildTicks + 5);
        Assert.Equal(1, SiegeWorks.CountEngines(sim, Id(sim, "siege_mantlet")));
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void RuinsHoldTheCatapultsBlueprintNowAndThen()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        string? found = null;
        int tries = 0;
        while (found is null && tries < 200)
        {
            found = GearRules.RollEngineBlueprint(sim, "ruins");
            tries++;
        }

        Assert.Equal("siege_catapult", found);
        Assert.True(EngineRules.KnowsBlueprint(sim, "siege_catapult"));
        Assert.Null(GearRules.RollEngineBlueprint(sim, "ruins"));
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-FAC-04")]
    public void AnAllySellsTheCatapultsBlueprintOnceForGold()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        EngineBlueprintDef blueprint = sim.Content.Loot.EngineBlueprintList.Single(b => b.Unit == "siege_catapult");
        Assert.True(FactionIds.TryOfRace(sim.Content, "human", out byte humans));
        Assert.Equal(EngineBlueprints.NotForSale, EngineBlueprints.WhyNotBuy(sim, "siege_ballista", humans));
        Assert.Equal(EngineBlueprints.NoAlly, EngineBlueprints.WhyNotBuy(sim, "siege_catapult", FactionIds.Player));
        if (Core.Factions.RelationRules.Get(sim, FactionIds.Player, humans) < blueprint.BuyMinRelation)
        {
            Assert.Equal(EngineBlueprints.NoAlly, EngineBlueprints.WhyNotBuy(sim, "siege_catapult", humans));
            Core.Factions.RelationRules.DevAdd(sim, FactionIds.NameOf(sim.Content, humans), 200);
        }

        Core.Economy.Treasury.Lose(sim, Core.Economy.Treasury.GoldOf(sim));
        Assert.Equal(EngineBlueprints.NoGold, EngineBlueprints.WhyNotBuy(sim, "siege_catapult", humans));
        Core.Economy.Treasury.Add(sim, blueprint.BuyGold + 5, Core.Economy.LedgerFlow.Found);
        sim.Enqueue(new BuyEngineBlueprintCommand("siege_catapult", humans));
        sim.Step();
        Assert.True(EngineRules.KnowsBlueprint(sim, "siege_catapult"));
        Assert.Equal(5, Core.Economy.Treasury.GoldOf(sim));
        Assert.Equal(EngineBlueprints.Known, EngineBlueprints.WhyNotBuy(sim, "siege_catapult", humans));
    }

    [Fact]
    [Trait("Req", "FR-WAR-10")]
    public void APlunderedCampHandsOverItsRamWhereItStands()
    {
        (Simulation sim, _, SettlementRecord camp) = War.PlayerRaidTestWorld.NewGame();
        GameWorld world = sim.World!;
        camp = War.PlayerRaidTestWorld.Materialize(sim, camp, 16);
        (int rx, int ry) = PassableNear(sim, camp.X + 2, camp.Y + 2);
        EntityId ram = Spawn(sim, "orc_ram", camp.Faction, rx, ry);
        Assert.Contains(ram, War.PlayerRaidTestWorld.Garrison(sim, camp.Id));

        Assert.Equal(1, EngineTrophies.TakeFrom(sim, world, camp));
        Assert.Equal(FactionIds.Player, CombatantOf(sim, ram).Faction);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EngineBuilt && e.Subject == ram && e.Reason == EngineTrophies.CampSource);

        // The camp's race does not know the catapult at its level: no blueprint.
        Assert.False(FactionIds.RaceOf(sim.Content, camp.Faction).Knows(camp.Level, "siege_catapult"));
        Assert.False(EngineRules.KnowsBlueprint(sim, "siege_catapult"));
    }

    // The v25 tail block (ADR 0007, 06_plan §1.7): written only while there is something, loaded alike, and the game goes on tick for tick.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheEnginesBlockIsSavedOnlyWhileUsedAndTheGameGoesOnTickForTick()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        Assert.DoesNotContain("\"engines\"", Json(sim), StringComparison.Ordinal);

        (int x, int y) = FlatArea(sim, 9, 14, level: false);
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        world.ReachedEra = town;
        EntityId tower = Fort(sim, "tower", x + 1, y + 1, level: Siege.BallistaFit!.TowerLevel);
        GiveCost(sim, Siege.BallistaFit);
        sim.Enqueue(new FitBallistaCommand(tower));
        Holder(sim, "unit_archer", FactionIds.Player, x + 1, y + 1);
        Holder(sim, "unit_archer", FactionIds.Player, x + 2, y + 2);
        GearRules.LearnEngineBlueprint(sim, "siege_catapult", "ruins");
        EntityId catapult = Holder(sim, "siege_catapult", Orc, x + 6, y + 12);
        Holder(sim, "orc_warrior", Orc, x + 5, y + 12);
        Holder(sim, "orc_warrior", Orc, x + 7, y + 12);
        Holder(sim, "orc_warrior", Orc, x + 6, y + 13);
        Holder(sim, "unit_guard", FactionIds.Player, x + 6, y + 6);
        sim.Step(100);
        Assert.True(world.Engines.Setups.Count > 0 && world.Engines.Fits.Count > 0 && world.Engines.Blueprints.Count > 0);
        Assert.Contains("\"engines\"", Json(sim), StringComparison.Ordinal);

        Simulation copy = War.SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(EngineRules.SetUpTick(world, catapult), EngineRules.SetUpTick(copy.World!, catapult));
        for (int i = 0; i < 600; i++)
        {
            sim.Step();
            copy.Step();
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the load.");
        }

        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EngineFired);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenEnginesBlockIsRefused()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GearRules.LearnEngineBlueprint(sim, "siege_catapult", "ruins");
        string json = Json(sim);
        Assert.Contains("siege_catapult", json, StringComparison.Ordinal);
        byte[] broken = System.Text.Encoding.UTF8.GetBytes(json.Replace("\"siege_catapult\"", "\"orc_warrior\"", StringComparison.Ordinal));
        SaveLoadResult loaded = SaveGame.Read(broken, sim.Content);
        Assert.False(loaded.Succeeded);
        Assert.Equal(SaveErrorKind.InvalidState, loaded.Error!.Kind);
    }

    // A fighter that holds its tile.
    private static EntityId Holder(Simulation sim, string unit, byte faction, int x, int y)
    {
        EntityId entity = Spawn(sim, unit, faction, x, y);
        Assert.True(CombatRules.SetOrder(sim, entity, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x, y), EntityId.None, CombatStance.Hold, sim.Tick)));
        return entity;
    }

    private static string Json(Simulation sim) => System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));

    // Empties the storages of each item (the settlement starts with some).
    private static void TakeAll(Simulation sim, params string[] items)
    {
        foreach (string item in items)
        {
            int count = Count(sim, item);
            if (count > 0)
            {
                BuildingRules.Spend(sim, [new ItemAmountDef(item, count)]);
            }
        }
    }

    private static void GiveCost(Simulation sim, BallistaFitDef fit)
    {
        foreach (ItemAmountDef cost in fit.FitCost)
        {
            Give(sim, cost.Item, cost.Count);
        }
    }
}
