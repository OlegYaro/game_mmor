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
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.War;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// Human towns in the full simulation and trade in town (M5 slice C3; FR-WAR-09, FR-ECO-07, FR-NPC-14, FR-FAC-04): a village,
/// town or castle of the humans comes onto the map like an orc camp, with houses, a market, its garrison and peaceful figures
/// that walk about and never fight; the hero trades at its market with the same window and commands as with a caravan, from
/// a stock that is full again every game day; a town below the relation threshold or under the player's raid does not
/// trade; and a friendly town can be raided, at the price of the plunder's and the destruction's relation modifiers.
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
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-FAC-04")]
    public void TheHeroTradesAtTheMarketWithTheSameCommands()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown(gold: 500);
        TradeBalanceDef trade = sim.Content.Trade;
        Buildings.BuildingTestWorld.Build(sim, "house"); // a place for the hired specialist (wave 2, BUG-1)
        HeroAway(sim, town);
        Assert.Null(TradeView.Build(sim));
        Assert.Equal(TradeRefusal.NoCaravan, TradeRules.CheckBuy(sim, "bread", 1, out _));

        HeroAtMarket(sim, town);
        CaravanView view = Assert.IsType<CaravanView>(TradeView.Build(sim));
        Assert.Equal((TradePartnerKind.Town, town.Id, TradeRefusal.None, trade.LevelAt(0).Purse), (view.Kind, view.Source, view.Closed, view.Purse));
        Assert.Equal(TownMarkets.TicksToRefill(sim), view.TicksLeft);
        int breadStock = view.Goods.Single(g => g.Item == "bread").Stock;
        Assert.Equal(trade.GoodOf("bread")!.Stock, breadStock);
        Assert.False(view.Goods.Single(g => g.Item == "sword").Carried); // a village sells no swords

        // The market's price (wave 3, MarketMemory: pinned by MarketMemoryTests) is what the deal pays.
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "bread", 10, out int price));
        Assert.InRange(price, 180, 2 * 180 * 125 / 100);
        List<TradeEvent> bought = TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 10));
        TradeEvent deal = Assert.Single(bought);
        Assert.Equal((TradeEventKind.Bought, town.Id, price), (deal.Kind, deal.Settlement, deal.Gold));
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "bread"));
        Assert.Equal(500 - price, TradeRules.GoldOf(sim));
        MarketRecord market = Assert.Single(sim.World!.Factions.Markets);
        Assert.Equal((town.Id, sim.Now.Day, trade.LevelAt(0).Purse + price), (market.Settlement, market.Day, market.Purse));
        Assert.Equal(breadStock - 10, TradeView.Build(sim)!.Goods.Single(g => g.Item == "bread").Stock);

        // The deal moved the relation with the town as the subject.
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == trade.TradeReason);
        Assert.Equal(town.Id, reason.Param);

        // Selling and hiring at the town's price (no caravan markup).
        JobTestWorld.Fill(sim, storage, "stone", 20);
        Assert.Equal(TradeEventKind.Sold, Assert.Single(TradeTestWorld.Run(sim, new TradeSellCommand("stone", 20))).Kind);
        TradeSpecialistView specialist = Assert.Single(TradeView.Build(sim)!.Specialists);
        Assert.Equal(trade.TownHirePrice(trade.SpecialistOf(specialist.Profession)!), specialist.Price);
        Assert.True(specialist.Price < trade.HirePrice(trade.SpecialistOf(specialist.Profession)!));
        int residents = sim.World.Residents.Count;
        TradeEvent hired = Assert.Single(TradeTestWorld.Run(sim, new HireSpecialistCommand(specialist.Profession)));
        Assert.Equal((TradeEventKind.Hired, specialist.Price), (hired.Kind, hired.Gold));
        Assert.Equal(residents + 1, sim.World.Residents.Count);
        Assert.Empty(TradeView.Build(sim)!.Specialists);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheMarketComesBackAQuarterADayNotAllAtOnce()
    {
        // Wave 3 (К11, ECO-009, SIM-019): the market remembers; it restocks a quarter of the normal every new day.
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 9000);
        HeroAtMarket(sim, town);
        int stock = TradeView.Build(sim)!.Goods.Single(g => g.Item == "wood").Stock;
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "wood", stock, out int paid));
        TradeTestWorld.Run(sim, new TradeBuyCommand("wood", stock));
        Assert.Equal(0, TradeView.Build(sim)!.Goods.Single(g => g.Item == "wood").Stock);
        Assert.Equal(TradeRefusal.NoStock, TradeRules.CheckBuy(sim, "wood", 1, out _));
        int purse = TradeView.Build(sim)!.Purse;
        Assert.Equal(sim.Content.Trade.LevelAt(town.Level).Purse + paid, purse);

        // Still the same day: still sold out. Each next day a quarter more, and the purse back down a quarter of the normal.
        long nextDay = sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0);
        Factions.FactionTestWorld.StepTo(sim, nextDay - 2);
        Assert.Equal(0, TradeView.Build(sim)!.Goods.Single(g => g.Item == "wood").Stock);
        int normalPurse = sim.Content.Trade.LevelAt(town.Level).Purse;
        for (int day = 1; day <= 5; day++)
        {
            Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day + (day == 1 ? 1 : 1), 0));
            HeroAtMarket(sim, town);
            CaravanView view = TradeView.Build(sim)!;
            Assert.Equal(Math.Min(stock, stock * day / 4), view.Goods.Single(g => g.Item == "wood").Stock);
            Assert.Equal(Math.Max(normalPurse, purse - (normalPurse * day / 4)), view.Purse);
        }

        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "wood", stock, out _));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-FAC-04")]
    public void ATownBelowTheRelationThresholdOrRecoveringFromAPlunderDoesNotTrade()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        HeroAtMarket(sim, town);
        int relation = RelationRules.Get(sim, FactionIds.Player, Human);
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, TradeTestWorld.Id(sim, "debug"), 0, sim.Content.Trade.MinRelation - relation - 1));
        Assert.Equal(TradeRefusal.Relation, TradeView.Build(sim)!.Closed);
        Assert.Equal("relation", Assert.Single(TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 1))).Reason);
        Assert.Equal(TradeRefusal.Relation, TradeRules.CheckHire(sim, "healer", out _));

        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, TradeTestWorld.Id(sim, "debug"), 0, 1));
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "bread", 1, out _));
        int index = sim.World!.Factions.SettlementsList.FindIndex(s => s.Id == town.Id);
        sim.World.Factions.SettlementsList[index] = Record(sim, town.Id) with { StateUntilTick = sim.Tick + 1000 };
        Assert.Equal(TradeRefusal.TownClosed, TradeRules.CheckSell(sim, "bread", 1, out _));
        Assert.Empty(sim.World.Factions.Markets);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheTownsMarketComesBeforeTheCaravanWhileTheHeroIsThere()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 300);
        TradeTestWorld.ArriveNow(sim);
        HeroAtMarket(sim, town);
        Assert.Equal(TradePartnerKind.Town, TradeView.Build(sim)!.Kind);
        TradeTestWorld.Run(sim, new TradeBuyCommand("wood", 5));
        Assert.Equal(TradeTestWorld.TradeData.GoodOf("wood")!.Stock, TradeTestWorld.Caravan(sim).StockOf(TradeTestWorld.Id(sim, "wood")));

        // Wave 3 (К11): the caravan of this town sells from the town's own stock: five are gone already.
        HeroAway(sim, town);
        Assert.Equal(town.Id, TradeTestWorld.Caravan(sim).Source);
        Assert.Equal(TradePartnerKind.Caravan, TradeView.Build(sim)!.Kind);
        Assert.Equal(TradeTestWorld.TradeData.GoodOf("wood")!.Stock - 5, TradeView.Build(sim)!.Goods.Single(g => g.Item == "wood").Stock);
        TradeTestWorld.Run(sim, new TradeBuyCommand("wood", 5));
        Assert.Equal(TradeTestWorld.TradeData.GoodOf("wood")!.Stock - 10, TradeTestWorld.Caravan(sim).StockOf(TradeTestWorld.Id(sim, "wood")));
        Assert.Equal(TradeTestWorld.TradeData.GoodOf("wood")!.Stock - 10, Assert.Single(sim.World!.Factions.Markets).Goods
            .Single(g => g.Item == TradeTestWorld.Id(sim, "wood")).Count);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheTownWithItsMarketAndPeopleGoesOnLikeTheRunWithoutIt()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown(gold: 400);
        HeroAtMarket(sim, town);
        TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 6));
        sim.Step(150);
        sim.Enqueue(new TradeBuyCommand("wood", 4));

        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;

        Assert.Equal(sim.World!.Factions.CaptureState(), loaded.World!.Factions.CaptureState());
        Assert.Single(loaded.World.Factions.Markets);
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 400; i++)
        {
            sim.Step();
            loaded.Step();
        }

        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(Civilians(sim, town).Select(c => CombatTestWorld.TileOf(sim, c)), Civilians(loaded, town).Select(c => CombatTestWorld.TileOf(loaded, c)));
        Assert.Equal(4, JobTestWorld.Stored(loaded, storage, "wood"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void AFriendlyTownCanBePlunderedButThePlunderCostsTheRelationAndClosesTheMarket()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 0);
        GameWorld world = sim.World!;
        Assert.False(FactionRules.IsHostile(sim, FactionIds.Player, Human));
        Assert.Equal(PlayerRaidRules.NoFighters, PlayerRaidRules.WhyNot(sim, town.Id, AssaultMode.Plunder)); // only without a fighter (P-126)
        int before = RelationRules.Get(sim, FactionIds.Player, Human);

        HeroAtMarket(sim, town);
        foreach (EntityId fighter in Garrison(sim, town))
        {
            sim.Enqueue(new DevKillCommand(fighter));
        }

        War.PlayerRaidTestWorld.Followers(sim, 1); // a raid does not set out without a fighter (P-126)
        sim.Enqueue(new SetRaidModeCommand(town.Id, "plunder"));
        sim.Step();
        Assert.Empty(Garrison(sim, town));
        Assert.NotEmpty(Civilians(sim, town)); // the peaceful figures do not hold the plunder up
        Assert.Equal(TradeRefusal.TownClosed, TradeRules.CheckBuy(sim, "bread", 1, out _));

        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered), 1600);
        RelationPart reason = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == sim.Content.Factions.PlunderReason);
        Assert.Equal((-50, town.Id), (reason.Delta, reason.Param));
        Assert.Equal(before - 50, RelationRules.Get(sim, FactionIds.Player, Human));
        Assert.True(Record(sim, town.Id).StateUntilTick > sim.Tick);
        Assert.True(RelationRules.Get(sim, FactionIds.Player, Human) < sim.Content.Trade.MinRelation);
        Assert.Equal(TradeRefusal.TownClosed, TradeRules.CheckBuy(sim, "bread", 1, out _)); // recovering, and the relation too low after it
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-10")]
    [Trait("Req", "FR-FAC-04")]
    public void DestroyingAFriendlyTownCostsEightyRemovesItsPeopleAndBringsTheRetaliation()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 0, level: 1);
        GameWorld world = sim.World!;
        HeroAtMarket(sim, town);
        War.PlayerRaidTestWorld.Followers(sim, 1); // a raid does not set out without a fighter (P-126)
        sim.Enqueue(new SetRaidModeCommand(town.Id, "destroy"));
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
        Assert.Null(TradeView.Build(sim));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-ECO-07")]
    public void TheHeroWalksThroughTheGateOfAFriendlyTownToItsMarket(int level)
    {
        // A village, town or castle on the real 512² map, its wall line closed; the hero 20 tiles in front of it.
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 0, level: level);
        GameWorld world = sim.World!;
        Assert.False(FactionRules.IsHostile(sim, FactionIds.Player, Human));
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, town);
        int half = SettlementMaterializer.TemplateOf(sim.Content, town)!.Buildings.Where(b => b.Building == "wall").Max(b => Math.Max(Math.Abs(b.Dx), Math.Abs(b.Dy)));
        EntityId gate = Gate(sim, town);
        int gateHp = world.Durabilities.Get(gate).Hp;
        Assert.False(world.Walls.Bars(PathSide.Player, gate, PathSide.Ai));
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        Assert.True(Math.Max(Math.Abs(hx - cx), Math.Abs(hy - cy)) > half);

        // «herogo» to the market: the hero goes in through the open gate (it does not strike it) and stops at the market.
        MoveHeroCommand walk = Replay.M3aScenario.WalkNextTo(sim, Market(sim, town));
        sim.Enqueue(walk);
        sim.Step();
        int ticks = CombatTestWorld.StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, 1500);
        (hx, hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        output.WriteLine($"level {level}: center {cx},{cy}, wall half {half}; the hero at the market {hx},{hy} after {ticks} ticks");
        Assert.Equal((walk.X, walk.Y), (hx, hy));
        Assert.True(Math.Max(Math.Abs(hx - cx), Math.Abs(hy - cy)) < half);
        Assert.Equal(gateHp, world.Durabilities.Get(gate).Hp);
        TradePartner partner = Assert.IsType<TradePartner>(TradePartners.Current(sim));
        Assert.Equal((TradePartnerKind.Town, town.Id, TradeRefusal.None), (partner.Kind, partner.Settlement, partner.Closed));
    }

    // SIM-018 (wave 2): the player's land grows over the site of a town — the town still comes onto the map near the hero at
    // home (its market and specialists do not vanish); an orc camp on such a site does not (only the hero abroad or the
    // player's raid bring a hostile camp).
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
        (Simulation sim, _, SettlementRecord town) = NewTown(gold: 0);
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
        sim.Enqueue(new SetRaidModeCommand(town.Id, "plunder"));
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
