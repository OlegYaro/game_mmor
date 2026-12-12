using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Save;
using Core.Siege;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// Human towns in the full simulation (M5 slice C3; FR-WAR-09, FR-WAR-10, FR-FAC-04): a village, town or castle of the humans comes
/// onto the map like an orc camp, with houses, a market square, its garrison and peaceful figures that walk about and never fight;
/// a friendly town opens its gates to the hero and can be raided, at the price of the plunder's and the destruction's relation
/// modifiers. Step 2 wave 2.4б (CUT-12): nothing trades in the town any more (the market building is scenery); the caravan is the
/// only trade partner (<see cref="TradeDealTests"/>).
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TownTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void EveryHumanLevelHasALayoutWithAHallAMarketHousesAndPeacefulFigures()
    {
        ContentCatalog content = SimTestData.Real;
        RaceDef human = FactionIds.RaceOf(content, Human);
        for (int level = 0; level < human.SettlementLevels.Count; level++)
        {
            var record = new SettlementRecord(2, Human, 0, 0, level, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
            SettlementTemplateDef template = Assert.IsType<SettlementTemplateDef>(SettlementMaterializer.TemplateOf(content, record));
            Assert.Equal(human.SettlementLevels[level].Id, template.Level);
            string[] buildings = template.Buildings.Select(b => b.Building).ToArray();
            Assert.Single(buildings, b => b == "human_hall");
            Assert.Single(buildings, b => b == "market");
            Assert.Contains("house", buildings);
            Assert.Contains("storage", buildings);
            Assert.True(template.Civilians > 0);
            Assert.True(content.Get<UnitDef>(content.TryGetId(template.CivilianUnit!, out DefId unit) ? unit : default).Flees);

            // Slice 1d: the village has a palisade with a gate, the town a larger one with two towers, the castle a stone wall
            // with a gate and four towers (SettlementLifeTests checks the growth).
            Assert.Contains("gate", buildings);
            Assert.Equal(level > 0, buildings.Contains("tower"));
            Assert.All(template.Buildings.Where(b => b.Building is "wall" or "gate"), b => Assert.Equal(level == 2 ? 2 : 1, b.Level));
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "NFR-04")]
    public void AHumanSettlementComesOntoTheMapWhenTheHeroIsNearWithBuildingsGarrisonAndPeacefulFigures()
    {
        (Simulation a, _, _) = PlayerRaidTestWorld.NewGame();
        (Simulation b, _, _) = PlayerRaidTestWorld.NewGame();
        SettlementRecord town = HumanAbroad(a);
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(a.Content, town)!;
        a.Step(5);
        b.Step(5);
        Assert.Equal(SettlementState.Strategic, Record(a, town.Id).State);

        SettlementRecord ta = PlayerRaidTestWorld.Materialize(a, town);
        PlayerRaidTestWorld.Materialize(b, town);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        GameWorld world = a.World!;

        // The layout stands with the town's number (the town site is cleared like a camp site).
        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, town.Id);
        Assert.Equal(template.Buildings.Count, buildings.Count);
        Assert.NotEqual(EntityId.None, PlunderRules.HallOf(a, world, town.Id));
        Assert.Single(buildings, e => Construction.DefOf(a.Content, world.Buildings.Get(e)).Id == "market");

        // The garrison is the points' militia and archers; the peaceful figures are no part of it.
        (List<DefId> units, int spent) = SettlementMaterializer.ComposeGarrison(a.Content, FactionIds.RaceOf(a.Content, Human), town.Level, town.Garrison);
        List<EntityId> garrison = Garrison(a, town);
        Assert.Equal(units.Select(u => u.Value).Order(), garrison.Select(g => world.Combatants.Get(g).Unit.Value).Order());
        Assert.Equal(town.Garrison - spent, ta.Garrison);
        List<EntityId> civilians = Civilians(a, town);
        Assert.Equal(template.Civilians, civilians.Count);
        Assert.All(civilians, c => Assert.Equal(template.CivilianUnit, a.Content.Get(world.Combatants.Get(c).Unit).Id));
        Assert.Empty(civilians.Intersect(garrison));
        output.WriteLine($"town {town.Id} at {town.X},{town.Y}: {buildings.Count} buildings, {garrison.Count} fighters, {civilians.Count} figures");

        // The hero far away and the town quiet: it leaves the map with its people, its points come back.
        PlayerRaidTestWorld.HeroHome(a);
        a.Step(a.Content.Factions.DematerializeQuietTicks + 2);
        SettlementRecord left = Record(a, town.Id);
        Assert.Equal(SettlementState.Strategic, left.State);
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, town.Id));
        Assert.DoesNotContain(world.Combatants.Values.ToArray(), c => c.Faction == Human);
        Assert.Equal(town.Garrison, left.Garrison);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void PeacefulFiguresWalkAboutTheHousesAndNeverPickAFight()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, town)!;
        List<EntityId> civilians = Civilians(sim, town);
        Assert.Equal(template.Civilians, civilians.Count);
        var start = civilians.ToDictionary(c => c, c => CombatTestWorld.TileOf(sim, c));
        List<int> spots = SettlementMaterializer.WalkingSpots(sim, sim.World!, town, hallOnly: false);
        Assert.All(civilians, c => Assert.Contains(TileIndex(sim, c), spots));

        // An orc next to a figure: the figure never turns on it (the garrison does the fighting).
        EntityId figure = civilians[0];
        (int fx, int fy) = start[figure];
        CombatTestWorld.Spawn(sim, "orc_warrior", CombatTestWorld.Orc, fx + 1, fy);
        int moved = 0;
        for (int t = 0; t < 2 * template.CivilianWanderTicks; t++)
        {
            sim.Step();
            Assert.All(Civilians(sim, town), c => Assert.Equal(EntityId.None, sim.World!.Combatants.Get(c).Target));
        }

        foreach (EntityId c in Civilians(sim, town))
        {
            moved += CombatTestWorld.TileOf(sim, c) != start[c] ? 1 : 0;
        }

        Assert.True(moved > 0, "no peaceful figure walked");
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheTownWithItsPeopleGoesOnLikeTheRunWithoutIt()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        HeroInTown(sim, town);
        sim.Step(150);

        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;

        Assert.Equal(sim.World!.Factions.CaptureState(), loaded.World!.Factions.CaptureState());
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 400; i++)
        {
            sim.Step();
            loaded.Step();
        }

        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.NotEmpty(Civilians(sim, town));
        Assert.Equal(Civilians(sim, town).Select(c => CombatTestWorld.TileOf(sim, c)), Civilians(loaded, town).Select(c => CombatTestWorld.TileOf(loaded, c)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void AFriendlyTownCanBePlunderedButThePlunderCostsTheRelation()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        GameWorld world = sim.World!;
        Assert.False(FactionRules.IsHostile(sim, FactionIds.Player, Human));
        Assert.Equal(PlayerRaidRules.NoFighters, PlayerRaidRules.WhyNot(sim, town.Id, AssaultMode.Plunder)); // only without a fighter (P-126)
        int before = RelationRules.Get(sim, FactionIds.Player, Human);

        HeroInTown(sim, town);
        foreach (EntityId fighter in Garrison(sim, town))
        {
            sim.Enqueue(new DevKillCommand(fighter));
        }

        War.PlayerRaidTestWorld.Followers(sim, 1); // a raid does not set out without a fighter (P-126)
        sim.Enqueue(CampaignSetCommand.Raid(town.Id, "plunder"));
        sim.Step();
        Assert.Empty(Garrison(sim, town));
        Assert.NotEmpty(Civilians(sim, town)); // the peaceful figures do not hold the plunder up

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered), 1600);
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == sim.Content.Factions.PlunderReason);
        Assert.Equal((-50, town.Id), (reason.Delta, reason.Param));
        Assert.Equal(before - 50, RelationRules.Get(sim, FactionIds.Player, Human));
        Assert.True(Record(sim, town.Id).StateUntilTick > sim.Tick);
        Assert.True(RelationRules.Get(sim, FactionIds.Player, Human) < sim.Content.Trade.MinRelation); // the humans send no caravans now
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void DestroyingAFriendlyTownCostsEightyRemovesItsPeopleAndBringsTheRetaliation()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown(level: 1);
        GameWorld world = sim.World!;
        HeroInTown(sim, town);
        War.PlayerRaidTestWorld.Followers(sim, 1); // a raid does not set out without a fighter (P-126)

        // Step 4, wave 4.13 (A3-21): «Разорить» burns a town still recovering from the last plunder (the aim «destroy» before).
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == town.Id);
        world.Factions.SettlementsList[index] = Record(sim, town.Id) with { StateUntilTick = sim.Tick + sim.Calendar.TicksPerDay };
        sim.Enqueue(CampaignSetCommand.Raid(town.Id, "plunder"));
        sim.Step(2);
        Assert.True(PlayerRaidRules.TryGetParty(world, out PartyRecord party));
        Assert.Equal(PartyState.Engaged, party.State);
        Assert.True(FactionRules.IsHostile(sim, FactionIds.Player, Human)); // the assault makes the town fight back

        EntityId hall = PlunderRules.HallOf(sim, world, town.Id);
        Fortifications.Damage(sim, hall, Fortifications.MaxHp(sim, hall), world.HeroEntity);
        sim.Step();

        Assert.Equal(SettlementState.Destroyed, Record(sim, town.Id).State);
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, town.Id));
        Assert.DoesNotContain(world.Combatants.Values.ToArray(), c => c.Faction == Human && c.Hp > 0);
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == sim.Content.Factions.DestroyReason);
        Assert.Equal((-80, town.Id), (reason.Delta, reason.Param));
        Assert.Contains(world.Factions.Parties, p => p.Kind == PartyKind.Retaliation && p.Faction == Human && p.Source == town.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [Trait("Req", "FR-WAR-09")]
    public void TheHeroWalksThroughTheGateOfAFriendlyTownToItsMarketSquare(int level)
    {
        // A village, town or castle on the real 512² map, its wall line closed; the hero 20 tiles in front of it.
        (Simulation sim, _, SettlementRecord town) = NewTown(level: level);
        GameWorld world = sim.World!;
        Assert.False(FactionRules.IsHostile(sim, FactionIds.Player, Human));
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, town);
        int half = SettlementMaterializer.TemplateOf(sim.Content, town)!.Buildings.Where(b => b.Building == "wall").Max(b => Math.Max(Math.Abs(b.Dx), Math.Abs(b.Dy)));
        EntityId gate = Gate(sim, town);
        int gateHp = world.Durabilities.Get(gate).Hp;
        Assert.False(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        Assert.True(Math.Max(Math.Abs(hx - cx), Math.Abs(hy - cy)) > half);

        // «herogo» to the market square: the hero goes in through the open gate (it does not strike it) and stops there.
        MoveHeroCommand walk = Replay.M3aScenario.WalkNextTo(sim, Market(sim, town));
        sim.Enqueue(walk);
        sim.Step();
        int ticks = CombatTestWorld.StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, 1500);
        (hx, hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        output.WriteLine($"level {level}: center {cx},{cy}, wall half {half}; the hero at the market {hx},{hy} after {ticks} ticks");
        Assert.Equal((walk.X, walk.Y), (hx, hy));
        Assert.True(Math.Max(Math.Abs(hx - cx), Math.Abs(hy - cy)) < half);
        Assert.Equal(gateHp, world.Durabilities.Get(gate).Hp);
    }

    // SIM-018 (wave 2): the player's land grows over the site of a town — the town still comes onto the map near the hero at
    // home (it does not vanish); an orc camp on such a site does not (only the hero abroad or the player's raid bring a hostile
    // camp).
    [Theory]
    [Trait("Req", "FR-WAR-09")]
    [InlineData(true)]
    [InlineData(false)]
    public void ATownInsideThePlayersLandComesOntoTheMapButAHostileCampDoesNot(bool friendly)
    {
        (Simulation sim, _, _) = PlayerRaidTestWorld.NewGame();
        GameWorld world = sim.World!;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        SettlementRecord town = HumanAbroad(sim);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == town.Id);
        int x = territory.CenterX + territory.Radius - 2;
        settlements[index] = town with { X = x, Y = territory.CenterY, Faction = friendly ? Human : CombatTestWorld.Orc };
        Assert.True(territory.Contains(x, territory.CenterY));
        PlayerRaidTestWorld.HeroHome(sim);
        sim.Step();
        Assert.Equal(friendly ? SettlementState.Active : SettlementState.Strategic, Record(sim, town.Id).State);
        sim.Step(100);
        Assert.Equal(friendly ? SettlementState.Active : SettlementState.Strategic, Record(sim, town.Id).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    public void AHostileOrRaidedTownKeepsItsGatesShutForTheHero()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        GameWorld world = sim.World!;
        EntityId gate = Gate(sim, town);
        Assert.False(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
        Assert.False(world.Walls.Bars(PathSide.Ai, gate, PathSide.Ai)); // its own side walks through as ever

        // Hostile: the gate is shut for the player's side (the hero waits in front of it and strikes it).
        int relation = RelationRules.Get(sim, FactionIds.Player, Human);
        DefId debug = TradeTestWorld.Id(sim, "debug");
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, sim.Content.Factions.HostileRelation - relation));
        Assert.True(FactionRules.IsHostile(sim, FactionIds.Player, Human));
        Assert.True(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
        Assert.False(world.Walls.IsOpenTo(PathSide.Player, gate));

        // Friendly again: open; the player's raid goes for the town: shut again.
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, relation - sim.Content.Factions.HostileRelation));
        Assert.False(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
        War.PlayerRaidTestWorld.Followers(sim, 1); // a raid does not set out without a fighter (P-126)
        sim.Enqueue(CampaignSetCommand.Raid(town.Id, "plunder"));
        sim.Step();
        Assert.True(PlayerRaidRules.IsTargeted(world, town.Id));
        Assert.True(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
    }

    // The gate of the town on the map.
    private static EntityId Gate(Simulation sim, SettlementRecord town) =>
        SettlementMaterializer.BuildingsOf(sim.World!, town.Id).Single(e => Construction.DefOf(sim.Content, sim.World!.Buildings.Get(e)).Id == "gate");

    private static int TileIndex(Simulation sim, EntityId entity)
    {
        (int x, int y) = CombatTestWorld.TileOf(sim, entity);
        return (y * sim.World!.Size) + x;
    }
}
