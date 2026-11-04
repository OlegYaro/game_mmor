using Core.Content;
using Core.Buildings;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Residents;
using Core.Tests.War;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;

namespace Core.Tests.Trade;

/// <summary>Caravans come, stand and go (M5 slice C2, FR-ECO-07, FR-EXP-06): schedule, conditions, determinism.</summary>
public sealed class CaravanTests
{
    private static long FirstDay(Simulation sim) => (long)TradeData.FirstCaravanDay * sim.Calendar.TicksPerDay;

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-EXP-06")]
    public void TheFirstCaravanSetsOutOnItsDayStandsAtTheStorageAndLeavesADayLater()
    {
        (Simulation sim, EntityId storage, int village) = NewTradeTown();
        long first = FirstDay(sim);
        Assert.Equal(first, CaravanRules.NextDepartureTick(sim));
        ResidentTestWorld.StepTo(sim, first - 1);
        Assert.Empty(sim.World!.Factions.Caravans);

        sim.Step();
        CaravanRecord coming = Assert.Single(sim.World.Factions.Caravans);
        SettlementRecord source = sim.World.Factions.Settlements.Single(s => s.Id == village);
        (int X, int Y) center = Construction.CenterTile(sim)!.Value;
        long dx = source.X - center.X;
        long dy = source.Y - center.Y;
        long travel = Core.Raids.RaidParty.ISqrt((dx * dx) + (dy * dy)) * TradeData.TravelTicksPerTile;
        Assert.Equal((1, Human, village, 0, CaravanState.Coming, first, first + travel, FactionTable.Never, -1, TradeData.Levels[0].Purse),
            (coming.Id, coming.Faction, coming.Source, coming.Level, coming.State, coming.DepartTick, coming.ArriveTick, coming.LeaveTick, coming.Tile, coming.Purse));
        Assert.Equal(TradeData.Goods.Where(g => g.MinLevel == 0).Select(g => (g.Item, g.Stock)),
            coming.Goods.Select(g => (sim.Content.Get(g.Item).Id, g.Count)));
        Assert.InRange(coming.Specialists.Count, 0, TradeData.Levels[0].MaxSpecialists);
        long day = sim.Calendar.TicksPerDay;
        Assert.InRange(sim.World.Factions.NextCaravanTick, first + (TradeData.IntervalMinDays * day), first + (TradeData.IntervalMaxDays * day));
        Assert.Equal(TradeEventKind.CaravanSetOut, sim.World.TradeEvents[^1].Kind);
        Assert.Null(TradeView.Build(sim));

        ResidentTestWorld.StepTo(sim, coming.ArriveTick);
        CaravanRecord standing = Caravan(sim);
        Assert.Equal((CaravanState.Standing, coming.ArriveTick, coming.ArriveTick + TradeData.StandTicks), (standing.State, standing.ArriveTick, standing.LeaveTick));
        Assert.Equal(CaravanRules.StandTile(sim, sim.World), standing.Tile);
        Building store = sim.World.Buildings.Get(storage);
        long distance = Core.Economy.Storages.DistanceSquared(sim.Content, store, standing.Tile % sim.World.Size, standing.Tile / sim.World.Size);
        Assert.InRange(distance, 1, 2); // on the ring around the storage
        TradeEvent arrived = sim.World.TradeEvents[^1];
        Assert.Equal((TradeEventKind.CaravanArrived, Human, village, standing.Tile), (arrived.Kind, arrived.Faction, arrived.Settlement, arrived.Tile));
        Assert.NotNull(TradeView.Build(sim));

        ResidentTestWorld.StepTo(sim, standing.LeaveTick);
        Assert.Empty(sim.World.Factions.Caravans);
        TradeEvent left = sim.World.TradeEvents[^1];
        Assert.Equal((TradeEventKind.CaravanLeft, CaravanRules.LeftOnTime), (left.Kind, left.Reason));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "NFR-02")]
    public void TheCaravansFollowTheSameScheduleInEveryRunAndAcrossASave()
    {
        (Simulation a, _, _) = NewTradeTown();
        (Simulation b, _, _) = NewTradeTown();
        long end = FirstDay(a) + (12L * a.Calendar.TicksPerDay);
        var departures = new List<long>();
        long mid = -1;
        while (a.Tick < end)
        {
            a.Step();
            b.Step();
            if (a.World!.Factions.Caravans.Count == 1 && a.World.Factions.Caravans[0].DepartTick == a.Tick)
            {
                departures.Add(a.Tick);
            }

            if (mid < 0 && CaravanRules.Standing(a.World) is not null)
            {
                mid = a.Tick;

                // Saved and loaded in the middle of the stand: the run goes on as if nothing happened.
                b = SaveGame.Read(SaveGame.ToBytes(b), b.Content).Simulation!;
                Assert.Equal(a.World.Factions.CaptureState(), b.World!.Factions.CaptureState());
            }
        }

        Assert.True(departures.Count >= 3, $"only {departures.Count} caravans in 12 days");
        for (int i = 1; i < departures.Count; i++)
        {
            long gap = departures[i] - departures[i - 1];
            Assert.InRange(gap, TradeData.IntervalMinDays * a.Calendar.TicksPerDay, TradeData.IntervalMaxDays * a.Calendar.TicksPerDay);
        }

        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void NoCaravanSetsOutDuringAnAlarmAndNothingIsRolled()
    {
        (Simulation sim, _, _) = NewTradeTown();
        ResidentTestWorld.StepTo(sim, FirstDay(sim) - 2);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Xoshiro256State events = sim.Rng[RngStreamId.Events].GetState();

        sim.Step();
        Assert.Empty(sim.World!.Factions.Caravans);
        Assert.Equal(FirstDay(sim) + TradeData.RetryTicks, sim.World.Factions.NextCaravanTick);
        Assert.Equal(events, sim.Rng[RngStreamId.Events].GetState());
        Assert.Equal("alarm", CaravanRules.WhyNoCaravan(sim, out _));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-FAC-03")]
    public void APoorRelationAPlunderedVillageOrNoVillageSendsNoCaravan()
    {
        (Simulation sim, _, int village) = NewTradeTown();
        Assert.Equal(CaravanRules.CanSetOut, CaravanRules.WhyNoCaravan(sim, out SettlementRecord source));
        Assert.Equal(village, source.Id);

        // Below the trade data's least relation (20 - 31 = -11 < -10).
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, Id(sim, "debug"), 0, -31));
        Assert.Equal("no_source", CaravanRules.WhyNoCaravan(sim, out _));
        Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, Id(sim, "debug"), 0, 31));
        Assert.Equal(CaravanRules.CanSetOut, CaravanRules.WhyNoCaravan(sim, out _));

        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == village);
        settlements[index] = settlements[index] with { State = SettlementState.Plundered, StateUntilTick = long.MaxValue };
        Assert.Equal("no_source", CaravanRules.WhyNoCaravan(sim, out _));

        // An orc camp never trades.
        settlements.RemoveAt(index);
        RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        Assert.Equal("no_source", CaravanRules.WhyNoCaravan(sim, out _));
        ResidentTestWorld.StepTo(sim, FirstDay(sim));
        Assert.Empty(sim.World.Factions.Caravans);
        Assert.Equal(FirstDay(sim) + TradeData.RetryTicks, sim.World.Factions.NextCaravanTick);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-WAR-01")]
    public void NoCaravanSetsOutWhileARaidIsComingButAPlannedRetaliationDoesNotStopIt()
    {
        (Simulation sim, _, _) = NewTradeTown();
        RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        PartyRecord raid = RaidTestWorld.ForceRaid(sim);
        Assert.NotEqual(PartyState.Scheduled, raid.State);
        Assert.Equal("raid", CaravanRules.WhyNoCaravan(sim, out _));

        List<PartyRecord> parties = sim.World!.Factions.PartiesList;
        parties[0] = raid with { Kind = PartyKind.Retaliation, State = PartyState.Scheduled };
        Assert.Equal(CaravanRules.CanSetOut, CaravanRules.WhyNoCaravan(sim, out _));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void NoCaravanComesWithoutACenter()
    {
        Simulation sim = Buildings.BuildingTestWorld.NewGame(JobTestWorld.Quiet);
        sim.World!.Factions.SettlementsList.Add(new SettlementRecord(FactionTable.FirstSettlementId, Human, 2, 2, 0, 300, 0, SettlementState.Strategic,
            FactionTable.Never, AssaultMode.None, FactionTable.Never));
        Assert.Equal(CaravanRules.LeftNoCenter, CaravanRules.WhyNoCaravan(sim, out _));

        sim.Enqueue(new DevCaravanCommand());
        sim.Step();
        Assert.Empty(sim.World.Factions.Caravans);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-WAR-16")]
    public void AStandingCaravanLeavesWhenTheAlarmGoesOnAndAComingOneTurnsBack()
    {
        (Simulation sim, _, _) = NewTradeTown();
        ArriveNow(sim);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Empty(sim.World!.Factions.Caravans);
        Assert.Equal((TradeEventKind.CaravanLeft, CaravanRules.LeftForAlarm), (sim.World.TradeEvents[^1].Kind, sim.World.TradeEvents[^1].Reason));

        sim.Enqueue(new SetAlarmCommand(false));
        ResidentTestWorld.StepTo(sim, FirstDay(sim));
        CaravanRecord coming = Assert.Single(sim.World.Factions.Caravans);
        Assert.Equal(CaravanState.Coming, coming.State);
        ResidentTestWorld.StepTo(sim, coming.ArriveTick - 2);
        sim.Enqueue(new SetAlarmCommand(true));
        ResidentTestWorld.StepTo(sim, coming.ArriveTick);
        Assert.Empty(sim.World.Factions.Caravans);
        Assert.Equal((TradeEventKind.CaravanTurnedBack, CaravanRules.LeftForAlarm), (sim.World.TradeEvents[^1].Kind, sim.World.TradeEvents[^1].Reason));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ACaravanFromALargerVillageCarriesMoreAndBetterGoods()
    {
        (Simulation sim, _, _) = NewTradeTown(level: 1);
        CaravanRecord caravan = ArriveNow(sim);

        Assert.Equal(1, caravan.Level);
        Assert.Equal(TradeData.Levels[1].Purse, caravan.Purse);

        // Wave 3: swords, bows and ingots only once the player's settlement is a town; the rest at the level's stock.
        Assert.Equal(TradeData.Goods.Where(g => g.MinEra is null).Select(g => (g.Item, g.Stock * TradeData.Levels[1].StockPermille / 1000)),
            caravan.Goods.Select(g => (sim.Content.Get(g.Item).Id, g.Count)));
        Assert.DoesNotContain(caravan.Goods, g => sim.Content.Get(g.Item).Id == "sword");
        Assert.Equal(TradeRefusal.NotYet, TradeRules.CheckBuy(sim, "sword", 1, out _));

        // A town: the caravan sells from its town's stock (one memory per town), which now has them.
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        sim.World!.ReachedEra = town;
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "sword", 1, out _));
        sim.World.Factions.CaravansList.Clear();
        CaravanRecord next = ArriveNow(sim);
        Assert.Equal(TradeData.Goods.Single(g => g.Item == "sword").Stock * TradeData.Levels[1].StockPermille / 1000, next.StockOf(Id(sim, "sword")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ADevelopersCaravanWithoutAVillageStillStands()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        CaravanRecord caravan = ArriveNow(sim);

        Assert.Equal((0, Human, 0), (caravan.Source, caravan.Faction, caravan.Level));
        sim.Enqueue(new DevCaravanCommand()); // a second one is ignored while one stands
        sim.Step();
        Assert.Single(sim.World!.Factions.Caravans);
        Assert.True(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheFirstCaravanComesOnItsOwnOnTheFirstDayAndAPoorPlayerCanBuyWithTheGoldHeHas()
    {
        // A new player: little gold, no dev command; the caravan sets out on day 1 (first caravan day) and arrives by itself.
        (Simulation sim, _, _) = NewTradeTown(gold: 30);
        Assert.Equal(1, TradeData.FirstCaravanDay);
        Assert.False(TradePartners.IsAvailable(sim));
        TradeOutlook before = TradeView.Outlook(sim);
        Assert.Equal((false, FirstDay(sim), CaravanRules.CanSetOut), (before.Coming, before.Tick, before.Why));

        ResidentTestWorld.StepTo(sim, FirstDay(sim));
        CaravanRecord coming = Assert.Single(sim.World!.Factions.Caravans);
        TradeOutlook onTheWay = TradeView.Outlook(sim);
        Assert.Equal((true, coming.ArriveTick), (onTheWay.Coming, onTheWay.Tick));
        TradeEvent setOut = sim.World.TradeEvents[^1];
        Assert.Equal(TradeEventKind.CaravanSetOut, setOut.Kind);
        Assert.Equal(coming.ArriveTick - coming.DepartTick, setOut.Gold);

        ResidentTestWorld.StepTo(sim, coming.ArriveTick);
        Assert.True(TradePartners.IsAvailable(sim));
        long wood = Construction.CountAvailable(sim, Id(sim, "wood"));
        int gold = Gold(sim);
        Assert.InRange(gold, 1, 30);

        // The most wood the gold buys (wave 3: the market's price, dearer with each unit).
        int count = 0;
        while (TradeRules.CheckBuy(sim, "wood", count + 1, out _) == TradeRefusal.None)
        {
            count++;
        }

        Assert.InRange(count, 1, gold * 10 / TradeData.GoodOf("wood")!.Buy);
        TradeRules.CheckBuy(sim, "wood", count, out int price);
        List<TradeEvent> events = Run(sim, new TradeBuyCommand("wood", count));
        Assert.Equal((TradeEventKind.Bought, price), (Assert.Single(events).Kind, events[0].Gold));
        Assert.Equal(gold - price, Gold(sim));
        Assert.Equal(wood + count, Construction.CountAvailable(sim, Id(sim, "wood")));

        // One more than the gold allows is refused with the gold it lacks.
        int more = 1;
        while (TradeRules.CheckBuy(sim, "wood", more, out _) == TradeRefusal.None)
        {
            more++;
        }

        List<TradeEvent> refused = Run(sim, new TradeBuyCommand("wood", more));
        Assert.Equal((TradeEventKind.Refused, "no_gold"), (refused[0].Kind, refused[0].Reason));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheOutlookNamesTheReasonWhileTheAlarmIsOn()
    {
        (Simulation sim, _, _) = NewTradeTown();
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        TradeOutlook outlook = TradeView.Outlook(sim);
        Assert.Equal((false, "alarm"), (outlook.Coming, outlook.Why));
        Assert.True(outlook.Tick >= sim.Tick);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheWagonStandsOnTheTileOfTheRingFacingTheCamera()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown();
        int tile = CaravanRules.StandTile(sim, sim.World!);
        Building store = sim.World!.Buildings.Get(storage);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, store), store.Rotation);
        int size = sim.World.Size;
        int x = tile % size;
        int y = tile / size;
        Assert.True(sim.World.Pathfinder.Grid.IsPassable(x, y));
        int best = int.MinValue;
        for (int ry = store.Y - 1; ry <= store.Y + height; ry++)
        {
            for (int rx = store.X - 1; rx <= store.X + width; rx++)
            {
                bool ring = rx == store.X - 1 || rx == store.X + width || ry == store.Y - 1 || ry == store.Y + height;
                if (ring && sim.World.Pathfinder.Grid.IsPassable(rx, ry))
                {
                    best = Math.Max(best, rx + ry);
                }
            }
        }

        Assert.Equal(best, x + y);
        Assert.True(x + y > store.X + store.Y, "the wagon is in front of the storage, not behind it");
        Assert.Equal(tile, CaravanRules.StandTile(sim, sim.World)); // deterministic
    }
}
