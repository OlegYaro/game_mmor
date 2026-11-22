using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The siege works of wave 5b-1 (ADR 0028, 06_siege_research §2.2): the ram that finally strikes the gate it is sent to, the
/// player's engines built at the barracks, the cauldron of boiling oil over a gate, the stones from the wall, the climber that keeps
/// climbing, the weakest gate of a faction's raid, the camp's sortie against an engine and the save in the middle of it all.
/// </summary>
public sealed class SiegeWorksTests
{
    private static SiegeBalanceDef Siege => Sim.SimTestData.Real.Siege;

    // Before wave 5b-1 a ram never struck: its conduct was passive, so it stood in front of the gate (06_siege_research §1.1).
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    public void AnOrcRamSentToTheGateBreaksIt()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 13, 14);
        EntityId gate = Ring(sim, x, y, 9);
        Building g = world.Buildings.Get(gate);
        EntityId ram = Spawn(sim, "orc_ram", Orc, g.X, g.Y + 4);
        Assert.True(CombatRules.SetOrder(sim, ram, new CombatOrder(CombatOrderKind.Objective, Tile(sim, g.X, g.Y), gate, CombatStance.Aggressive, sim.Tick)));

        int ticks = StepUntil(sim, () => world.Durabilities.Get(gate).Hp == 0, 3000);
        Assert.True(ticks < 3000, "the ram never broke the gate");
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.GateBroken && e.Other == ram);
        Assert.Equal(EntityId.None, CombatantOf(sim, ram).Target); // it never took a fighter for its target
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-02")]
    public void ThePlayersRamTakesMoveFollowAndBreachButNoAttackOrPost()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 10);
        EntityId ram = Spawn(sim, "orc_ram", FactionIds.Player, x + 2, y + 2);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 8, y + 8);

        Assert.True(CommandOrders.IsCommandable(sim, ram));
        Assert.True(CommandOrders.TryGetSquadMember(sim, ram, out SquadMember member));
        Assert.Equal(SquadRole.Engine, member.Role);

        sim.Enqueue(new CommandAttackCommand(new UnitSelection([ram]), orc));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Subject == ram && e.Reason == CommandOrders.Engine);
        Assert.False(world.CombatOrders.Has(ram));

        sim.Enqueue(new CommandMoveCommand(new UnitSelection([ram]), x + 5, y + 2));
        sim.Step();
        Assert.Equal(CombatOrderKind.Move, world.CombatOrders.Get(ram).Kind);
        StepUntil(sim, () => !world.Movers.Get(ram).IsMoving, 600);
        Assert.Equal((x + 5, y + 2), TileOf(sim, ram));

        // A ram holds nothing: with the hero in a shelter and nobody else, the town counts as undefended.
        foreach (EntityId resident in world.Residents.Entities.ToArray())
        {
            sim.Entities.Destroy(resident);
        }

        ref Combatant hero = ref world.Combatants.Get(world.HeroEntity);
        hero = hero with { Flags = hero.Flags | CombatantConditions.Sheltered };
        Assert.True(CombatRules.IsAlive(sim, ram));
        Assert.False(RaidTactics.HasDefenders(sim, world));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheBarracksBuildsARamForWoodAndLumberOneAtATimeAndUpToTheLimit()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 6);
        EntityId barracks = Fort(sim, "barracks", x + 2, y + 2);
        EngineDef engine = Assert.Single(Siege.EngineList, e => e.Building == "barracks"); // the workshop's machines (wave 4a) are not the barracks'
        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotBuild(sim, barracks, "orc_ram"));
        sim.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == BuildEngineCommand.KindName && e.Reason == SiegeWorks.NoMaterials);

        Give(sim, "wood", 200);
        Give(sim, "lumber", 40);
        int wood = Count(sim, "wood");
        int lumber = Count(sim, "lumber");
        Assert.Equal(SiegeWorks.NotAnEngineSite, SiegeWorks.WhyNotBuild(sim, barracks, "orc_warrior"));
        sim.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
        sim.Step();
        Assert.True(SiegeWorks.TryGetOrder(world, barracks, out EngineOrder order));
        Assert.Equal(sim.Tick + engine.BuildTicks, order.ReadyTick);
        Assert.Equal(wood - 40, Count(sim, "wood"));
        Assert.Equal(lumber - 10, Count(sim, "lumber"));
        Assert.Equal(SiegeWorks.EngineBusy, SiegeWorks.WhyNotBuild(sim, barracks, "orc_ram"));

        // A save with the order on: it loads and goes on alike.
        Simulation copy = RoundTrip(sim);
        StepUntil(sim, () => !SiegeWorks.TryGetOrder(world, barracks, out _), engine.BuildTicks + 5);
        copy.Step((int)(sim.Tick - copy.Tick));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        CombatEvent built = world.CombatEvents.Last(e => e.Kind == CombatEventKind.EngineBuilt);
        EntityId ram = built.Subject;
        Assert.True(SiegeWorks.IsEngine(sim, ram));
        Assert.Equal(FactionIds.Player, CombatantOf(sim, ram).Faction);
        Assert.Equal(0, world.SiegeHooks.RaiseAt(Tile(sim, built.X, built.Y)));
        Assert.Equal(1, SiegeWorks.CountEngines(sim, Id(sim, "orc_ram")));

        // The second one, then the limit.
        sim.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
        sim.Step();
        Assert.Equal(SiegeWorks.EngineBusy, SiegeWorks.WhyNotBuild(sim, barracks, "orc_ram"));
        StepUntil(sim, () => !SiegeWorks.TryGetOrder(world, barracks, out _), engine.BuildTicks + 5);
        Assert.Equal(engine.MaxCount, SiegeWorks.CountEngines(sim, Id(sim, "orc_ram")));
        Assert.Equal(SiegeWorks.EngineLimit, SiegeWorks.WhyNotBuild(sim, barracks, "orc_ram"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AnEngineOnOrderAtABarracksThatIsGoneGivesTheCostBack()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 6);
        EntityId barracks = Fort(sim, "barracks", x + 2, y + 2);
        Give(sim, "wood", 60);
        Give(sim, "lumber", 20);
        sim.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
        sim.Step();
        int wood = Count(sim, "wood");
        sim.Enqueue(new DemolishBuildingCommand(barracks));
        StepUntil(sim, () => !world.Buildings.Has(barracks), 50);
        StepUntil(sim, () => world.Combat.EngineOrders.Count == 0, Siege.EngineList[0].BuildTicks + 5);

        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EngineBuilt && e.Reason == "cancelled");
        Assert.True(Count(sim, "wood") >= wood + 40, "the cost came back");
        Assert.Equal(0, SiegeWorks.CountEngines(sim, Id(sim, "orc_ram")));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    public void AFittedCauldronPoursBoilingOilOnTheEnemiesInFrontOfTheGate()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        OilDef oil = Siege.Oil!;
        (int x, int y) = FlatArea(sim, 13, 14);
        EntityId gate = Ring(sim, x, y, 9);
        Building g = world.Buildings.Get(gate);
        Assert.Equal(SiegeWorks.NoMaterials, SiegeWorks.WhyNotFit(sim, gate));
        Give(sim, "wood", 100);
        Give(sim, "lumber", 20);
        Assert.Equal(SiegeWorks.NotAGate, SiegeWorks.WhyNotFit(sim, world.Buildings.Entities.ToArray().First(b => b != gate && world.Buildings.Get(b).Settlement == Building.PlayerSettlement
            && Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "wall")));

        sim.Enqueue(new FitCauldronCommand(gate));
        sim.Step();
        Assert.True(SiegeWorks.TryGetCauldron(world, gate, out CauldronRecord cauldron));
        Assert.Equal(sim.Tick + oil.FitTicks, cauldron.ReadyTick);
        Assert.Equal(SiegeWorks.HasCauldron, SiegeWorks.WhyNotFit(sim, gate));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CauldronFitted && e.Name == "ordered");

        // The oil reaches the rows outside, away from the center (the ring's gate faces south).
        IReadOnlyList<int> tiles = SiegeWorks.PourTiles(sim, gate);
        Assert.Equal((2 + 2) * oil.DepthTiles, tiles.Count);
        Assert.All(tiles, t => Assert.True(t / world.Size > g.Y && t / world.Size <= g.Y + oil.DepthTiles));

        StepUntil(sim, () => sim.Tick >= cauldron.ReadyTick + 1, oil.FitTicks + 5);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CauldronFitted && e.Name == "ready");

        // An enemy in front but nobody on the wall: no pour.
        EntityId warrior = Spawn(sim, "orc_warrior", Orc, g.X, g.Y + 1);
        EntityId ram = Spawn(sim, "orc_ram", Orc, g.X + 1, g.Y + 2);
        sim.Step();
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.OilPoured);

        // A guard on the wall next to the gate tips it: every enemy in front takes the roll, the ram twice, and a wood burns.
        EntityId guard = Soldier(sim, "guard", g.X - 1, g.Y);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, Tile(sim, g.X - 1, g.Y), EntityId.None, CombatStance.Hold, sim.Tick)));
        Put(sim, warrior, g.X, g.Y + 1);
        Put(sim, ram, g.X + 1, g.Y + 2);
        int wood = Count(sim, "wood");
        int warriorHp = CombatantOf(sim, warrior).Hp;
        int ramHp = CombatantOf(sim, ram).Hp;
        sim.Step();
        CombatEvent poured = Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.OilPoured);
        Assert.Equal(gate, poured.Subject);
        Assert.Equal(guard, poured.Other);
        Assert.Equal("2", poured.Reason);
        Assert.InRange(warriorHp - CombatantOf(sim, warrior).Hp, oil.DamageMin, oil.DamageMax + 20); // the guard may strike once too
        Assert.InRange(ramHp - CombatantOf(sim, ram).Hp, oil.DamageMin * oil.RamPermille / 1000, oil.DamageMax * oil.RamPermille / 1000);
        Assert.Equal(wood - 1, Count(sim, "wood"));

        // Not again before the cooldown; without wood not at all.
        sim.Step(oil.CooldownTicks - 2);
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.OilPoured);
        TakeAll(sim, "wood");
        sim.Step(5);
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.OilPoured);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ADefenderOnTheWallDropsStonesOnTheClimberAndTheLadderBreaks()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        StonesDef stones = Siege.Stones!;
        (int x, int y) = FlatArea(sim, 13, 14);
        Ring(sim, x, y + 2, 9);
        int wall = Tile(sim, x + 4, y + 2);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 4, y + 1);
        EntityId ladder = LadderRules.TryPlace(sim, orc, wall);
        Assert.NotEqual(EntityId.None, ladder);
        sim.Step(Siege.LadderPlaceTicks + 1);
        Assert.Equal(LadderState.Up, world.Ladders.Get(ladder).State);
        Put(sim, orc, x + 4, y + 1);
        Assert.True(world.SiegeHooks.IsClimbing(orc));
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x + 4, y + 1), EntityId.None, CombatStance.Hold, sim.Tick)));

        EntityId guard = Soldier(sim, "guard", x + 4, y + 2);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, wall, EntityId.None, CombatStance.Hold, sim.Tick)));
        int hp = CombatantOf(sim, orc).Hp;
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.StoneThrown), 40);
        CombatEvent stone = world.CombatEvents.First(e => e.Kind == CombatEventKind.StoneThrown);
        Assert.Equal(guard, stone.Subject);
        Assert.Equal(orc, stone.Other);
        Assert.True(hp - CombatantOf(sim, orc).Hp >= 1);
        Assert.Equal(Siege.LadderHp - stones.LadderDamage, world.Ladders.Get(ladder).Hp);
        Assert.Equal(stones.CooldownTicks, CombatantOf(sim, guard).Cooldown);

        // The ladder breaks under the stones although the orc stands on it: it falls with it (a worn ladder: two more stones).
        LadderRules.Damage(sim, ladder, world.Ladders.Get(ladder).Hp - (2 * stones.LadderDamage));
        StepUntil(sim, () => !world.Ladders.Has(ladder), (2 * stones.CooldownTicks) + 5);
        Assert.False(world.Ladders.Has(ladder));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.LadderPushed && e.Reason == "broken");
    }

    // Wave 5b-1: a climber whose target stands right above used to halt on the rungs and wait there to die.
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void AClimberKeepsClimbingPastTheDefenderAbove()
    {
        Simulation sim = NewSiege(Jobs.JobTestWorld.Quiet);
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 13, 14);
        Ring(sim, x, y + 2, 9);
        int wall = Tile(sim, x + 4, y + 2);
        EntityId carrier = Spawn(sim, "orc_warrior", Orc, x + 4, y + 1);
        EntityId ladder = LadderRules.TryPlace(sim, carrier, wall);
        sim.Step(Siege.LadderPlaceTicks + 1);
        Assert.Equal(LadderState.Up, world.Ladders.Get(ladder).State);
        sim.Entities.Destroy(carrier);

        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 4, y + 1);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Objective, Tile(sim, x + 4, y + 6), EntityId.None, CombatStance.Aggressive, sim.Tick)));
        Dummy(sim, x + 5, y + 2); // a villager on the wall next to the top: in reach of the climber
        StepUntil(sim, () => world.SiegeHooks.RaiseAt(Tile(sim, TileOf(sim, orc).X, TileOf(sim, orc).Y)) >= 2 || !CombatRules.IsAlive(sim, orc), 200);
        Assert.True(CombatRules.IsAlive(sim, orc));
        Assert.True(world.SiegeHooks.RaiseAt(Tile(sim, TileOf(sim, orc).X, TileOf(sim, orc).Y)) >= 2, "the climber stayed on the ladder");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void AFactionsRaidStormsTheGateWithoutACauldron()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 13, 13);
        // A ring of 11 with a gate in the south side and one in the north side.
        int x1 = x + 10;
        int y1 = y + 10;
        for (int tx = x; tx <= x1; tx++)
        {
            if (tx != x + 4 && tx != x + 5)
            {
                Fort(sim, "wall", tx, y);
                Fort(sim, "wall", tx, y1);
            }
        }

        for (int ty = y + 1; ty < y1; ty++)
        {
            Fort(sim, "wall", x, ty);
            Fort(sim, "wall", x1, ty);
        }

        EntityId north = Fort(sim, "gate", x + 4, y);
        EntityId south = Fort(sim, "gate", x + 4, y1);
        int entry = Tile(sim, x + 4, Math.Min(world.Size - 2, y1 + 6));
        DefId warrior = Id(sim, "orc_warrior");
        world.Factions.PartiesList.Add(new PartyRecord(FactionTable.FirstPartyId, Orc, PartyKind.Raid, 2, Building.PlayerSettlement, 300,
            [new PartyUnitCount(warrior, 10)], PartyState.Engaged, 0, 0, 0, 0, entry, 10, -1, Habit: RaidHabit.Direct));
        Assert.Equal(south, world.SiegeHooks.PlanAssault(sim, FactionTable.FirstPartyId, entry).ObjectiveBuilding); // the nearer

        world.Combat.CauldronsList.Add(new CauldronRecord(south, 0, CauldronRecord.NeverPoured));
        Assert.Equal(north, world.SiegeHooks.PlanAssault(sim, FactionTable.FirstPartyId, entry).ObjectiveBuilding); // the weaker
        Assert.True(world.SiegeHooks.WeakestWall(sim, Building.PlayerSettlement, entry) / world.Size < y1, "the weak wall is away from the cauldron");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-09")]
    public void ACampSortiesAgainstTheRamAtItsGateAndGoesBackToItsPosts()
    {
        (Simulation sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        GameWorld world = sim.World!;
        camp = PlayerRaidTestWorld.Materialize(sim, camp, 16);
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).First(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        Building g = world.Buildings.Get(gate);
        (int rx, int ry) = PlayerRaidTestWorld.InFront(sim, camp, (int)Math.Max(Math.Abs(g.X - camp.X), Math.Abs(g.Y - camp.Y)) + 3);
        List<EntityId> melee = PlayerRaidTestWorld.Garrison(sim, camp.Id).Where(f => !sim.Content.Get<UnitDef>(CombatantOf(sim, f).Unit).IsRanged).ToList();
        Assert.NotEmpty(melee);
        var posts = melee.ToDictionary(f => f, f => world.CombatOrders.Get(f).Tile);
        EntityId ram = Spawn(sim, "orc_ram", FactionIds.Player, rx, ry);
        sim.Step();

        List<EntityId> sortie = melee.Where(f => SortieRules.IsOnSortie(world, f)).ToList();
        int wanted = Math.Min(Siege.Sortie!.MaxFighters, Math.Max(1, melee.Count * Siege.Sortie.SharePermille / 1000));
        Assert.Equal(wanted, sortie.Count);
        Assert.All(sortie, f => Assert.Equal(ram, world.CombatOrders.Get(f).Target));
        Assert.All(sortie, f => Assert.Equal(posts[f], world.CombatOrders.Get(f).Tile));
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.Sortie);

        sim.Enqueue(new DevKillCommand(ram));
        sim.Step(3);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EngineDestroyed && e.Reason == "player");
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.EnemyKilled && e.Subject == ram);
        foreach (EntityId f in sortie.Where(f => CombatRules.IsAlive(sim, f)))
        {
            CombatOrder back = world.CombatOrders.Get(f);
            Assert.Equal(CombatOrderKind.Hold, back.Kind);
            Assert.Equal(posts[f], back.Tile);
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ACampWhoseLayoutHasCauldronsComesWithAReadyOneOverItsGate()
    {
        (Simulation sim, _, SettlementRecord camp) = PlayerRaidTestWorld.NewGame();
        GameWorld world = sim.World!;
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        SettlementTemplateDef warcamp = sim.Content.All.OfType<SettlementTemplateDef>().Single(t => t.Id == "template_orc_warcamp");
        Assert.True(warcamp.GateCauldrons);
        int level = sim.Content.Races.First(r => r.Id == "orc").SettlementLevels.ToList().FindIndex(l => l.Id == warcamp.Level);
        world.Factions.SettlementsList[index] = camp with { Level = level };
        camp = PlayerRaidTestWorld.Materialize(sim, camp, 20);
        EntityId gate = SettlementMaterializer.BuildingsOf(world, camp.Id).First(b => Construction.DefOf(sim.Content, world.Buildings.Get(b)).Levels[0].Defense?.Kind == "gate");
        Assert.True(SiegeWorks.HasReadyCauldron(world, gate, sim.Tick));
        Assert.NotEmpty(SiegeWorks.PourTiles(sim, gate));

        // The camp leaves the map: its cauldron goes with the gate.
        PlayerRaidTestWorld.HeroHome(sim);
        StepUntil(sim, () => PlayerRaidTestWorld.Record(sim, camp.Id).State != SettlementState.Active, 400);
        sim.Step(2);
        Assert.Empty(world.Combat.Cauldrons);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WAR-09")]
    public void TheRamTravelsWithTheHeroLikeACompanion()
    {
        Simulation sim = Factions.FactionTestWorld.NewRealGame();
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        (int hx, int hy) = TileOf(sim, world.HeroEntity);
        (int rx, int ry) = PassableAt(sim, hx, hy, 2);
        EntityId ram = Spawn(sim, "orc_ram", FactionIds.Player, rx, ry);
        Assert.Contains(ram, Core.Travel.TravelRules.Candidates(sim));
        (int tx, int ty) = PassableAt(sim, hx, hy, 80);
        Core.Travel.TravelPlan plan = Core.Travel.TravelRules.Plan(sim, tx, ty, [ram]);
        Assert.True(plan.CanStart, plan.Refusal.ToString());

        sim.Enqueue(new TravelCommand(tx, ty, new UnitSelection([ram])));
        sim.Step();
        Assert.True((CombatantOf(sim, ram).Flags & CombatantConditions.Sheltered) != 0);
        Simulation copy = RoundTrip(sim);
        Assert.NotNull(copy.World!.Factions.Travel);
        StepUntil(sim, () => world.Factions.Travel is null, (int)plan.Ticks + 10);
        Assert.True((CombatantOf(sim, ram).Flags & CombatantConditions.Sheltered) == 0);
        Assert.True(Math.Max(Math.Abs(TileOf(sim, ram).X - tx), Math.Abs(TileOf(sim, ram).Y - ty)) <= sim.Content.Travel.PlaceRadiusTiles + 2);
    }

    // A save holds the cauldrons and the engines on order only while there are some: a game without them writes what it wrote.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheSiegeWorksAreSavedOnlyWhileThereAreSome()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        Assert.DoesNotContain("cauldrons", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim)), StringComparison.Ordinal);
        (int x, int y) = FlatArea(sim, 13, 14);
        EntityId gate = Ring(sim, x, y, 9);
        EntityId barracks = Fort(sim, "barracks", x + 3, y + 3);
        Give(sim, "wood", 200);
        Give(sim, "lumber", 40);
        sim.Enqueue(new FitCauldronCommand(gate));
        sim.Enqueue(new BuildEngineCommand(barracks, "orc_ram"));
        sim.Step();

        Simulation copy = RoundTrip(sim);
        Assert.Equal(world.Combat.CaptureState(), copy.World!.Combat.CaptureState());
        for (int i = 0; i < 800; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Single(copy.World.Combat.Cauldrons);
        Assert.Empty(copy.World.Combat.EngineOrders);
    }

    // М14 of 06_siege_research §7.3: two runs of the same storm give the same hashes, and a save in the middle of it (a ram at the gate,
    // a ladder going up or standing, the cauldron pouring, the camp's sortie and its ladder defenders) goes on tick for tick like the run
    // without it.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-15")]
    [InlineData(60)]
    [InlineData(140)]
    [InlineData(260)]
    public void AStormIsTheSameEveryRunAndASaveInItsMiddleGoesOnAlike(int ticksInto)
    {
        var first = new CampAssault(CampConfig.Fortified, AssaultTactic.Combined, 0);
        var second = new CampAssault(CampConfig.Fortified, AssaultTactic.Combined, 0);
        first.Sim.Step(ticksInto);
        second.Sim.Step(ticksInto);
        Assert.Null(first.Sim.ComputeHashes().FindFirstMismatch(second.Sim.ComputeHashes()));

        Simulation copy = RoundTrip(first.Sim);
        for (int i = 0; i < 600; i++)
        {
            first.Sim.Step();
            copy.Step();
            SubsystemHashes a = first.Sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {first.Sim.Tick}: {a.FindFirstMismatch(b)} differs after the load at {ticksInto}.");
        }

        Assert.Contains(first.Sim.World!.CombatEvents, e => e.Kind is CombatEventKind.OilPoured or CombatEventKind.LadderPlaced or CombatEventKind.GateBroken
            or CombatEventKind.StoneThrown);
    }

    // Saves the simulation, reads it back and checks the bytes match.
    internal static Simulation RoundTrip(Simulation sim)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(bytes, SaveGame.ToBytes(loaded.Simulation!));
        return loaded.Simulation!;
    }

    private static void TakeAll(Simulation sim, string item)
    {
        int count = Count(sim, item);
        if (count > 0)
        {
            BuildingRules.Spend(sim, [new ItemAmountDef(item, count)]);
        }
    }
}
