using System.Text.RegularExpressions;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Loot;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Factions;
using Core.Tests.Heroes;
using Core.Tests.Jobs;
using Core.Tests.Loot;
using Core.Tests.Replay;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The neighbours' orders (wave 6, plan «Замирить край» п. 4, К35, <see cref="OrderRules"/>): a friendly town of the good side gives one
/// order at a time in its rolled window — none from the evil side, at a low relation, in winter or while a raid marches; goods handed
/// over pay gold, fame and the relation, too few goods are refused; an order not done by its deadline costs the relation; a lair order is
/// done when the lair is taken, and falls back to goods without a lair; everything is deterministic, saves mid-order and goes on alike,
/// and a game without orders saves and hashes as before.
/// </summary>
[Collection(LootTestWorld.Collection)]
public sealed class OrderTests
{
    private static OrdersBalanceDef Rules => SimTestData.Real.Orders;

    private static int TicksPerDay => FactionTestWorld.TicksPerDay;

    // The real data with an order every day; `lairPermille` the chance of a lair order (the raids keep their first raid's floor).
    private static ContentCatalog Daily(int lairPermille) => SimTestData.WithFiles(("balance/orders.json", json => json
        .Replace("\"intervalDaysMin\": 5,", "\"intervalDaysMin\": 1,", StringComparison.Ordinal)
        .Replace("\"intervalDaysMax\": 8,", "\"intervalDaysMax\": 1,", StringComparison.Ordinal)
        .Replace("\"chancePermille\": 250,", $"\"chancePermille\": {lairPermille},", StringComparison.Ordinal)));

    private static readonly Lazy<ContentCatalog> _dailyGoods = new(() => Daily(0));
    private static readonly Lazy<ContentCatalog> _dailyLairs = new(() => Daily(1000));

    // A small town with a human village and an orc camp; the grace is over, so the first daily order comes on day 1.
    private static (Simulation Sim, EntityId Storage, int Village) NewTown(ContentCatalog content)
    {
        (Simulation sim, EntityId storage) = RaidTestWorld.NewTown(villagers: 1, content: content);
        int village = AddCamp(sim, Human);
        EndGrace(sim);
        return (sim, storage, village);
    }

    private static NeighbourOrder Record(Simulation sim, byte faction) => Assert.Single(sim.World!.Factions.Orders, o => o.Faction == faction);

    // Steps until the faction has an open order; returns it.
    private static NeighbourOrder StepUntilOpen(Simulation sim, byte faction, int limit)
    {
        CombatTestWorld.StepUntil(sim, () => OrderRules.TryGetOpen(sim, faction, out _), limit);
        Assert.True(OrderRules.TryGetOpen(sim, faction, out NeighbourOrder order));
        return order;
    }

    private static CombatEvent LastRejection(Simulation sim) => sim.World!.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);

    private static void Shift(Simulation sim, byte faction, int delta, int param)
    {
        Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
        Assert.True(RelationRules.Add(sim, FactionIds.Player, faction, debug, param, delta));
    }

    // `json` with `pattern` replaced inside its orders list only.
    private static string InOrders(string json, string pattern, string replacement)
    {
        Match orders = Regex.Match(json, "\"orders\": \\[[^\\]]*\\]");
        Assert.True(orders.Success);
        return json.Replace(orders.Value, Regex.Replace(orders.Value, pattern, replacement), StringComparison.Ordinal);
    }

    private static ulong FactionsHash(Simulation sim)
    {
        Assert.True(sim.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong hash));
        return hash;
    }

    // The real data: the first order comes at the end of the grace (but not before its rolled 5-8 days), on an hour's first tick, from
    // the human village; the orcs (evil) give none.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-FAC-05")]
    public void AFriendlyTownGivesItsFirstOrderInItsWindow()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1, content: SimTestData.Real);
        int village = AddCamp(sim, Human);
        GameWorld world = sim.World!;
        Assert.True(OrderRules.IsGiver(sim.Content, Human));
        Assert.False(OrderRules.IsGiver(sim.Content, Orc));
        Assert.True(RelationRules.Get(sim, FactionIds.Player, Human) >= Rules.MinRelation);

        int interval = OrderRules.IntervalDays(sim, Human, 0);
        Assert.InRange(interval, Rules.IntervalDaysMin, Rules.IntervalDaysMax);
        long next = OrderRules.NextIssueTick(sim, Human);
        Assert.Equal(Math.Max(world.Factions.GraceUntilTick, (long)interval * TicksPerDay), next);
        Assert.Empty(world.Factions.Orders);

        NeighbourOrder order = StepUntilOpen(sim, Human, (int)next + TicksPerDay);
        Assert.Equal(next, sim.Tick);
        Assert.Equal((Human, 1, village, next, next + ((long)Rules.DurationDays * TicksPerDay)), (order.Faction, order.Number, order.Settlement, order.IssuedTick, order.DueTick));
        Assert.True(OrderRules.TryGetGiver(world, Human, out SettlementRecord giver) && giver.Id == village);
        Assert.Single(world.Factions.Orders); // the orcs give none
        FactionEvent given = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.OrderGiven);
        Assert.Equal((Human, village, OrderNames.Kinds[(int)order.Kind], 1, order.DueTick), (given.Faction, given.Settlement, given.Reason, given.Total, given.AtTick));
        if (order.Kind == NeighbourOrderKind.Goods)
        {
            OrderGoodDef good = Assert.Single(Rules.Goods, g => g.Item == sim.Content.Get(order.Item).Id);
            Assert.InRange(order.Amount, good.Min, good.Max);
            Assert.Equal(order.Amount, given.Shift);
        }

        // The next one counts its interval from this one.
        Assert.Equal(next + ((long)OrderRules.IntervalDays(sim, Human, 1) * TicksPerDay), OrderRules.NextIssueTick(sim, Human));
    }

    // No order below the minimum relation, without a giver (every settlement destroyed), in winter, or while a raid marches on the player;
    // once nothing stands in the way the order comes.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void NoOrderComesAtALowRelationWithoutAGiverInWinterOrWhileARaidMarches()
    {
        (Simulation sim, _, int village) = NewTown(_dailyGoods.Value);
        GameWorld world = sim.World!;
        Shift(sim, Human, -30, 0);
        Assert.True(RelationRules.Get(sim, FactionIds.Player, Human) < Rules.MinRelation);
        sim.Step(TicksPerDay + FactionTestWorld.TicksPerHour + 1);
        Assert.True(sim.Tick >= OrderRules.NextIssueTick(sim, Human));
        Assert.Empty(world.Factions.Orders);

        Shift(sim, Human, 30, 1);
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == village);
        SettlementRecord record = world.Factions.SettlementsList[index];
        world.Factions.SettlementsList[index] = record with { State = SettlementState.Destroyed };
        Assert.False(OrderRules.TryGetGiver(world, Human, out _));
        OrderRules.RunHour(sim, world);
        Assert.Empty(world.Factions.Orders);
        world.Factions.SettlementsList[index] = record;

        // A raid marching on the player: quiet.
        Assert.False(OrderRules.IsQuiet(sim));
        PartyRecord raid = ForceRaid(sim);
        world.Factions.PartiesList[0] = raid with { State = PartyState.Marching };
        Assert.True(OrderRules.IsQuiet(sim));
        OrderRules.RunHour(sim, world);
        Assert.Empty(world.Factions.Orders);
        world.Factions.PartiesList[0] = raid with { State = PartyState.Returning };
        Assert.False(OrderRules.IsQuiet(sim));
        OrderRules.RunHour(sim, world);
        Assert.True(OrderRules.TryGetOpen(sim, Human, out NeighbourOrder order));
        Assert.Equal(NeighbourOrderKind.Goods, order.Kind);

        // Winter is quiet too.
        (Simulation winter, _) = RaidTestWorld.NewTown(villagers: 1, content: SimTestData.WinterFirst);
        Assert.True(OrderRules.IsQuiet(winter));
    }

    // Handing the goods over: refused while the main storages hold too few; then the amount leaves them, the treasury gets the gold
    // (counted as an order), the chief the fame, the relation +10 about the order's number; the order closes; again: no order.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-ECO-12")]
    public void DeliveringTheGoodsDoesTheOrderAndPays()
    {
        (Simulation sim, EntityId storage, int village) = NewTown(_dailyGoods.Value);
        GameWorld world = sim.World!;
        NeighbourOrder order = StepUntilOpen(sim, Human, 2 * TicksPerDay);
        Assert.Equal(NeighbourOrderKind.Goods, order.Kind);
        string item = sim.Content.Get(order.Item).Id;

        // The view of the factions window.
        FactionOrderView view = FactionsView.Build(sim).Single(f => f.Faction == Human).Order!;
        Assert.Equal((1, "human", village, "goods", item, order.Amount, 0, string.Empty, -1, -1, Rules.DurationDays), (view.Number, view.RaceId, view.Settlement,
            view.Kind, view.Item, view.Amount, view.Have, view.LairKind, view.LairX, view.LairY, view.DaysLeft));
        Assert.Equal((Rules.Rewards.GoldPerItem * order.Amount, Rules.Rewards.Glory, Rules.DoneReason, 10, Rules.FailedReason, -3, OrderRules.NotEnough),
            (view.Gold, view.Glory, view.DoneReason, view.DoneShift, view.FailedReason, view.FailedShift, view.DeliverRefusal));
        Assert.Null(FactionsView.Build(sim).Single(f => f.Faction == Orc).Order);

        // Too few: refused, nothing moves.
        JobTestWorld.Fill(sim, storage, item, order.Amount - 1);
        Assert.Equal(OrderRules.NotEnough, OrderRules.WhyNotDeliver(sim, Human));
        sim.Enqueue(new OrderDeliverCommand("human"));
        sim.Step();
        Assert.Equal((OrderDeliverCommand.KindName, OrderRules.NotEnough), (LastRejection(sim).Name, LastRejection(sim).Reason));
        Assert.True(OrderRules.TryGetOpen(sim, Human, out _));

        JobTestWorld.Fill(sim, storage, item, 1);
        Assert.Null(OrderRules.WhyNotDeliver(sim, Human));
        Assert.Equal(order.Amount, FactionsView.Build(sim).Single(f => f.Faction == Human).Order!.Have);
        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));
        int treasury = world.Treasury;
        int fame = world.Chief.Fame;
        int relation = RelationRules.Get(sim, FactionIds.Player, Human);
        int stored = JobTestWorld.Stored(sim, storage, item);
        long spent = world.Ledger.Get(LedgerFlow.Spent, order.Item);
        sim.Enqueue(new OrderDeliverCommand("human"));
        sim.Step();

        int pay = Rules.Rewards.GoldPerItem * order.Amount;
        Assert.Equal(stored - order.Amount, JobTestWorld.Stored(sim, storage, item));
        Assert.Equal(spent + order.Amount, world.Ledger.Get(LedgerFlow.Spent, order.Item));
        Assert.Equal(treasury + pay, world.Treasury);
        Assert.Equal(pay, world.Ledger.Get(LedgerFlow.Order, gold));
        Assert.Equal(fame + Rules.Rewards.Glory, world.Chief.Fame);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.Order && e.Amount == Rules.Rewards.Glory);
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == Rules.DoneReason);
        Assert.Equal((10, 1), (part.Delta, part.Param));
        Assert.Equal(relation + 10, RelationRules.Get(sim, FactionIds.Player, Human));
        FactionEvent done = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.OrderDone);
        Assert.Equal((Human, village, Rules.DoneReason, 10, pay), (done.Faction, done.Settlement, done.Reason, done.Shift, done.Total));
        NeighbourOrder closed = Record(sim, Human);
        Assert.Equal(order.Closed(), closed);
        Assert.False(closed.IsOpen);
        Assert.Null(FactionsView.Build(sim).Single(f => f.Faction == Human).Order);

        // Again, and for a faction without an order or an unknown name: no order.
        foreach (string faction in new[] { "human", "orc", "nobody", "player" })
        {
            sim.Enqueue(new OrderDeliverCommand(faction));
            sim.Step();
            Assert.Equal((OrderDeliverCommand.KindName, OrderRules.NoOrder), (LastRejection(sim).Name, LastRejection(sim).Reason));
        }

        Assert.Equal(OrderDeliverCommand.KindName, new OrderDeliverCommand("human").Kind);
        Assert.Equal(0, OrderRules.RewardGold(sim.Content, closed));

        // The next order comes its interval after the first was given.
        NeighbourOrder second = StepUntilOpen(sim, Human, 2 * TicksPerDay);
        Assert.Equal((2, order.IssuedTick + TicksPerDay), (second.Number, second.IssuedTick));
    }

    // An order not done by its deadline closes in that tick with −3 about its number and an event; a command in that tick finds it
    // expired; the next interval still counts from the tick it was given (here one day: the next order comes in the same pass).
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void AnOrderNotDoneByItsDeadlineCostsTheRelation()
    {
        (Simulation sim, EntityId storage, int village) = NewTown(_dailyGoods.Value);
        GameWorld world = sim.World!;
        NeighbourOrder order = StepUntilOpen(sim, Human, 2 * TicksPerDay);
        JobTestWorld.Fill(sim, storage, sim.Content.Get(order.Item).Id, order.Amount);
        sim.Step((int)(order.DueTick - sim.Tick - 1));
        Assert.Equal(order.DueTick - 1, sim.Tick);
        Assert.Equal(1, FactionsView.Build(sim).Single(f => f.Faction == Human).Order!.DaysLeft);
        Assert.Null(OrderRules.WhyNotDeliver(sim, Human));
        int relation = RelationRules.Get(sim, FactionIds.Player, Human);

        sim.Enqueue(new OrderDeliverCommand("human"));
        sim.Step();
        Assert.Equal(order.DueTick, sim.Tick);
        Assert.Equal((OrderDeliverCommand.KindName, OrderRules.Expired), (LastRejection(sim).Name, LastRejection(sim).Reason));
        FactionEvent failed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.OrderFailed);
        Assert.Equal((Human, village, Rules.FailedReason, -3, 1, order.DueTick), (failed.Faction, failed.Settlement, failed.Reason, failed.Shift, failed.Total, failed.Tick));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human), p => p.Reason == Rules.FailedReason);
        Assert.Equal((-3, 1), (part.Delta, part.Param));
        Assert.Equal(relation - 3, RelationRules.Get(sim, FactionIds.Player, Human));
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.OrderDone);

        NeighbourOrder next = Record(sim, Human);
        Assert.Equal((2, order.DueTick), (next.Number, next.IssuedTick));
        Assert.True(next.IsOpen);
        Assert.Equal(2, world.FactionEvents.Count(e => e.Kind == FactionEventKind.OrderGiven));
    }

    // A lair order names the nearest untaken lair within the radius of the giver; taking it does the order in that tick (the lair's gold,
    // the fame, +10); a lair order cannot be delivered; with every lair taken the next order asks for goods.
    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-WORLD-07")]
    public void ALairOrderIsDoneWhenItsLairIsTakenAndFallsBackToGoods()
    {
        ContentCatalog content = _dailyLairs.Value;
        Simulation sim = Simulation.CreateNewGame(BuildingTestWorld.WithoutAutoWants(content),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        BuildingTestWorld.Build(sim, "campfire");
        GameWorld world = sim.World!;
        EndGrace(sim);
        (int hx, int hy) = HeroTestWorld.HeroTile(sim);
        int near = LairSites.All(sim).OrderBy(p => Math.Max(Math.Abs(world.Pois.Get(p).X - hx), Math.Abs(world.Pois.Get(p).Y - hy))).First();
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            if (settlements[i].Faction == Human)
            {
                settlements[i] = settlements[i] with { X = world.Pois.Get(near).X + 4 + i, Y = world.Pois.Get(near).Y };
            }
        }

        NeighbourOrder order = StepUntilOpen(sim, Human, 2 * TicksPerDay);
        Assert.Equal(NeighbourOrderKind.ClearLair, order.Kind);
        Assert.True(OrderRules.TryGetGiver(world, Human, out SettlementRecord giver));
        long radius = Rules.ClearLair.RadiusTiles;
        long Distance(int p) => ((long)(world.Pois.Get(p).X - giver.X) * (world.Pois.Get(p).X - giver.X)) + ((long)(world.Pois.Get(p).Y - giver.Y) * (world.Pois.Get(p).Y - giver.Y));
        int expected = LairSites.All(sim).Where(p => !world.Pois.IsOpened(p) && Distance(p) <= radius * radius).OrderBy(Distance).ThenBy(p => p).First();
        Assert.Equal(expected, order.Point);
        Assert.Equal(OrderRules.NotGoods, OrderRules.WhyNotDeliver(sim, Human));
        FactionOrderView view = FactionsView.Build(sim).Single(f => f.Faction == Human).Order!;
        PointOfInterest lair = world.Pois.Get(order.Point);
        Assert.Equal(("clear_lair", string.Empty, 0, LairSites.KindOf(sim, order.Point).Id, lair.X, lair.Y, Rules.Rewards.ClearLairGold, OrderRules.NotGoods),
            (view.Kind, view.Item, view.Have, view.LairKind, view.LairX, view.LairY, view.Gold, view.DeliverRefusal));
        Assert.Null(OrderRules.CheckOnLoad(sim));

        // Taking the lair.
        LootTestWorld.PlaceHeroNear(sim, lair.X, lair.Y, 6);
        HeroTestWorld.StepUntil(sim, () => LairSites.OccupantsOf(sim, order.Point).Count > 0, 50);
        int relation = RelationRules.Get(sim, FactionIds.Player, Human);
        foreach (EntityId fighter in LairSites.OccupantsOf(sim, order.Point))
        {
            CombatRules.Damage(sim, fighter, 100_000, HeroTestWorld.Hero(sim));
        }

        Assert.True(Treasury.TryGetGold(sim.Content, out DefId gold));
        sim.Step();
        Assert.True(world.Pois.IsOpened(order.Point));
        Assert.False(Record(sim, Human).IsOpen);
        FactionEvent done = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.OrderDone);
        Assert.Equal((Rules.DoneReason, 10, Rules.Rewards.ClearLairGold), (done.Reason, done.Shift, done.Total));
        Assert.Equal(Rules.Rewards.ClearLairGold, world.Ledger.Get(LedgerFlow.Order, gold));
        Assert.Equal(relation + 10, RelationRules.Get(sim, FactionIds.Player, Human));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.Order);

        // Every lair taken: the next order (one day after the first) asks for goods though the data ask for a lair.
        foreach (int p in LairSites.All(sim))
        {
            world.Pois.MarkOpened(p);
        }

        NeighbourOrder fallback = StepUntilOpen(sim, Human, 2 * TicksPerDay);
        Assert.Equal((2, NeighbourOrderKind.Goods, -1), (fallback.Number, fallback.Kind, fallback.Point));
        Assert.Contains(Rules.Goods, g => g.Item == sim.Content.Get(fallback.Item).Id);
    }

    // Two runs give the same orders and hash alike; a save with an open order loads, saves the same bytes and goes on tick for tick through
    // a delivery, the next order and its failure.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void OrdersAreDeterministicAndASaveMidOrderGoesOnAlike()
    {
        (Simulation a, EntityId storage, _) = NewTown(_dailyGoods.Value);
        (Simulation b, _, _) = NewTown(_dailyGoods.Value);
        NeighbourOrder order = StepUntilOpen(a, Human, 2 * TicksPerDay);
        StepUntilOpen(b, Human, 2 * TicksPerDay);
        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.World!.Factions.Orders, b.World!.Factions.Orders);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));

        JobTestWorld.Fill(a, storage, a.Content.Get(order.Item).Id, order.Amount);
        a.Step(100);
        byte[] bytes = SaveGame.ToBytes(a);
        Assert.Contains("\"orders\"", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(a, new SaveWriteOptions(Indented: true))), StringComparison.Ordinal);
        SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(a.World.Factions.CaptureState(), copy.World!.Factions.CaptureState());

        long deliver = a.Tick + 300;
        long end = order.IssuedTick + TicksPerDay + ((long)Rules.DurationDays * TicksPerDay) + FactionTestWorld.TicksPerHour;
        while (a.Tick < end)
        {
            foreach (Simulation sim in new[] { a, copy })
            {
                if (sim.Tick == deliver)
                {
                    sim.Enqueue(new OrderDeliverCommand("human"));
                }

                sim.Step();
            }

            if (a.Tick % 500 == 0 || a.Tick <= deliver + 2 || a.World.FactionEvents.Count != copy.World.FactionEvents.Count)
            {
                Assert.True(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {a.Tick}: {a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes())} differs after the load.");
            }
        }

        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.OrderDone);
        Assert.Contains(a.World.FactionEvents, e => e.Kind == FactionEventKind.OrderFailed);
        Assert.True(Record(a, Human).Number >= 3);
        Assert.Equal(a.World.Factions.CaptureState(), copy.World.Factions.CaptureState());
        Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    // A game without orders writes no orders and hashes without their block (a closed record changes the hash, removing it gives the old
    // one back); the chief's slice of the save tests loads without orders; a file with an inconsistent order or a lair order on no lair
    // is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AGameWithoutOrdersSavesAsBeforeAndBadOrdersAreRefused()
    {
        SaveLoadResult sample = SaveGame.Read(SaveGame.ToBytes(Core.Tests.Save.SaveTestData.BuildChiefSlice()), SimTestData.Real);
        Assert.True(sample.Succeeded, sample.Error?.Message);
        Assert.Empty(sample.Simulation!.World!.Factions.Orders);
        Assert.DoesNotContain("\"orders\"", System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sample.Simulation, new SaveWriteOptions(Indented: true))),
            StringComparison.Ordinal);

        (Simulation sim, _, int village) = NewTown(_dailyGoods.Value);
        GameWorld world = sim.World!;
        ulong before = FactionsHash(sim);
        world.Factions.OrdersList.Add(new NeighbourOrder(Human, 1, NeighbourOrderKind.None, 0, default, 0, -1, 0, FactionTable.Never));
        Assert.NotEqual(before, FactionsHash(sim));
        world.Factions.OrdersList.Clear();
        Assert.Equal(before, FactionsHash(sim));

        StepUntilOpen(sim, Human, 2 * TicksPerDay);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        string Edit(string pattern, string replacement) => InOrders(json, pattern, replacement);

        SaveLoadResult same = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(json), sim.Content);
        Assert.True(same.Succeeded, same.Error?.Message);

        // A lair order with the goods' fields, a closed one with a deadline, a goods order of another faction's settlement: refused.
        foreach (string bad in new[]
        {
            Edit("\"kind\": \"goods\"", "\"kind\": \"clear_lair\""),
            Edit("\"kind\": \"goods\"", "\"kind\": \"none\""),
            Edit($"\"settlement\": {village}", "\"settlement\": " + world.Factions.Settlements.First(s => s.Faction == Orc).Id),
            Edit("\"number\": 1", "\"number\": 0"),
        })
        {
            SaveLoadResult result = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(bad), sim.Content);
            Assert.False(result.Succeeded);
            Assert.Contains(nameof(NeighbourOrder), result.Error!.Message, StringComparison.Ordinal);
        }

        // A lair order whose point is no lair.
        string noLair = Edit("\"kind\": \"goods\"", "\"kind\": \"clear_lair\"");
        noLair = InOrders(noLair, "\"item\": \"[a-z_]+\"", "\"item\": \"\"");
        noLair = InOrders(noLair, "\"amount\": \\d+", "\"amount\": 0");
        noLair = InOrders(noLair, "\"point\": -1", "\"point\": " + world.Pois.Count);
        SaveLoadResult refused = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(noLair), sim.Content);
        Assert.False(refused.Succeeded);
        Assert.Contains("no lair", refused.Error!.Message, StringComparison.Ordinal);
    }
}
