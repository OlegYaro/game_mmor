using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.CampaignTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.10 (A3-19): the wagon train of the campaign — the size's days of food and siege stock leave the storages, the
/// stripes of the banner, the night camps of the march, the hunger by steps and the desertion, the plunder that feeds the army again, the
/// wagons of the field camp and the share lost with one, the catapult's shots and the ladders paid out of the stock, the save in the middle.
/// A campaign without a train is the one of before.
/// </summary>
public sealed class WagonTests(ITestOutputHelper output)
{
    private const int Guards = 13; // 13 fighters: two wagons at 12 a wagon

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheDataHasTheThreeSizesOfThePlan()
    {
        ContentCatalog content = Core.Tests.Sim.SimTestData.Real;
        CampaignWagonDef rules = Assert.IsType<CampaignWagonDef>(content.Campaign.Wagon);
        Assert.Equal(["small", "medium", "large"], rules.Sizes.Select(s => s.Id));
        Assert.Equal([3, 6, 10], rules.Sizes.Select(s => s.FoodDays));
        Assert.Equal([40, 100, 200], rules.Sizes.Select(s => s.Stock));
        Assert.Equal([("stone", 1), ("wood", 1), ("lumber", 2)], rules.StockItems.Select(s => (s.Item, s.Units)));
        Assert.Equal((6, 50), (rules.MarchCampHours, rules.MarchCampMoralePermille)); // STEP4-PLAN §5 #18
        Assert.Equal([150, 300], rules.Hunger.Select(h => h.MoralePermille)); // GDD scale D §4.4: −15 %, then −30 %, then desertion
        Assert.True(rules.DesertFromHours > rules.Hunger[^1].Hours && rules.DesertFromHours < content.Campaign.HungerWithdrawHours);
        UnitDef wagon = content.Units.Single(u => u.Id == rules.Unit);
        Assert.True(wagon is { Flees: true, Engine: "wagon", Power: 0, Attack: 0 }); // it fights nobody, nobody orders it
        Assert.True(WagonRules.IsWagon(content, wagon));
        Assert.False(WagonRules.IsWagon(content, content.Units.Single(u => u.Id == "siege_catapult")));
    }

    // A medium train takes six days of food for the army and up to 100 units of stock, stone first, then wood, then lumber at two a piece; two wagons
    // for 13 fighters; the stripes show it.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-ECO-10")]
    public void AMediumTrainLoadsSixDaysOfFoodAndTheStockAndCountsItsWagons()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, List<EntityId> soldiers) = NewGame(Guards, food: 1200);
        JobTestWorld.Fill(sim, storage, "stone", 30);
        JobTestWorld.Fill(sim, storage, "wood", 50);
        JobTestWorld.Fill(sim, storage, "lumber", 40);
        PartyRecord party = Start(sim, camp.Id, wagon: WagonSize.Medium);
        Assert.Equal(new WagonTrain(WagonSize.Medium, 0, 0, 6, 0), party.Train);
        Assert.Equal(new WagonStripes(WagonSize.Medium, 0, 60, 6, 100, 100, -1), WagonRules.StripesOf(sim));

        StepUntil(sim, CampaignPhase.March);
        party = Party(sim);
        int perDay = sim.Content.Campaign.FoodPerFighterPerDay;
        Assert.Equal(soldiers.Count * perDay * 6, party.FoodTaken);
        WagonTrain train = Assert.IsType<WagonTrain>(party.Train);
        int hp = sim.Content.Units.Single(u => u.Id == sim.Content.Campaign.Wagon!.Unit).Hp;
        Assert.Equal((2, 2 * hp, 100), (train.Wagons, train.Hp, train.SiegeStock));
        Assert.Equal(100, WagonRules.StockLeft(sim.Content, party));
        Assert.Equal((0, 0, 30), (JobTestWorld.StoredEverywhere(sim, "stone"), JobTestWorld.StoredEverywhere(sim, "wood"), JobTestWorld.StoredEverywhere(sim, "lumber")));
        WagonStripes stripes = Assert.IsType<WagonStripes>(WagonRules.StripesOf(sim));
        Assert.True(stripes.FoodTenths >= 60 && stripes.FoodDays == 6 && stripes.Stock == 100 && stripes.StockMax == 100 && stripes.HungryHours == -1, stripes.ToString());
    }

    // Without the field the campaign is the one of before: supplyDays of food, no stock, no night camps, no stripes.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void WithoutATrainTheCampaignIsTheOneOfBefore()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, List<EntityId> soldiers) = NewGame(Guards, food: 1200);
        JobTestWorld.Fill(sim, storage, "stone", 30);
        PartyRecord party = Start(sim, camp.Id);
        Assert.Null(party.Train);
        Assert.Null(WagonRules.StripesOf(sim));
        StepUntil(sim, CampaignPhase.March);
        Assert.Equal(soldiers.Count * sim.Content.Campaign.FoodPerFighterPerDay * sim.Content.Campaign.SupplyDays, Party(sim).FoodTaken);
        Assert.Equal(30, JobTestWorld.StoredEverywhere(sim, "stone"));
        Assert.Null(WagonRules.TryPay(sim, soldiers[0], [new ItemAmountDef("stone", 1)], spend: false));
        Assert.Equal(0, WagonRules.MoralePermille(sim, soldiers[0]));
        Assert.DoesNotContain(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.NightCamps);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AnUnknownSizeIsRefused()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 2);
        sim.Enqueue(new CampaignSetCommand(camp.Id, "plunder", default, Wagon: (WagonSize)9));
        sim.Step();
        Assert.Equal(WagonRules.UnknownSize, LastRefusal(sim));
        Assert.False(CampaignRules.TryGet(sim.World!, out _));
        Assert.Equal(WagonSize.None, WagonRules.Parse("huge"));
        Assert.Equal(WagonSize.Large, WagonRules.Parse(WagonRules.NameOf(WagonSize.Large)));
    }

    // STEP4-PLAN §5 #18: a night camp of six hours for every day of the march; none for a march shorter than a day of marching, none without a train.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheMarchStopsForANightCampEveryDay()
    {
        (Simulation sim, _, _, _) = NewGame(guards: 1);
        long day = sim.Calendar.TicksPerDay;
        long stop = 6 * (day / Calendar.HoursPerDay);
        var train = new WagonTrain(WagonSize.Small, 1, 100, 3, 40);
        Assert.Equal((0, 0L), WagonRules.NightCamps(sim, null, 3 * day));
        Assert.Equal((0, 0L), WagonRules.NightCamps(sim, train, day - stop - 1));
        Assert.Equal((1, stop), WagonRules.NightCamps(sim, train, day - stop));
        Assert.Equal((3, 3 * stop), WagonRules.NightCamps(sim, train, 3 * (day - stop) + 5));
    }

    // The march of the test map is shorter than a day: no night camp, the trip as long as without a train. A fed army after a night camp starts
    // higher; a hungry one lower, by the steps.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheNightCampsRaiseAndTheHungerLowersTheStartOfTheRegiments()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        GameWorld world = sim.World!;
        EntityId leader = Fighters(sim)[0];
        Assert.Equal(0, WagonRules.MoralePermille(sim, leader));

        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Train = Party(sim).Train! with { Nights = 1 } };
        Assert.Equal(-50, WagonRules.MoralePermille(sim, leader));
        Assert.Equal(-50, Squads.CampaignPenalty(sim, leader, 1000));

        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        world.Factions.PartiesList[index] = Party(sim) with { Supplies = [], HungryTick = sim.Tick };
        Assert.Equal(0, WagonRules.MoralePermille(sim, leader));
        world.Factions.PartiesList[index] = Party(sim) with { HungryTick = sim.Tick - hour };
        Assert.Equal(150, WagonRules.MoralePermille(sim, leader));
        world.Factions.PartiesList[index] = Party(sim) with { HungryTick = sim.Tick - (8 * hour) };
        Assert.Equal(300, WagonRules.MoralePermille(sim, leader));
        Assert.Equal(0, WagonRules.MoralePermille(sim, EntityId.None)); // nobody of the campaign

        // The regiments lose heart at once, down to their start less the hunger's share.
        MoraleDef morale = sim.Content.Combat.MoraleRules;
        sim.Step((morale.SlowTicks * 2) + morale.RecalcTicks);
        List<SquadRecord> squads = [.. world.Combat.SquadsList.Where(s => s.Members.Any(m => world.PartyMembers.Has(m)))];
        Assert.NotEmpty(squads);
        Assert.All(squads, s => Assert.True(s.Morale <= MoraleDef.Max * 7 / 10, $"squad {s.Id}: {s.Morale}"));
    }

    // From the 16th hour of hunger a fighter deserts every two hours: out of the party, home to the meeting place.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AHungryArmyDeserts()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        GameWorld world = sim.World!;
        List<EntityId> before = Fighters(sim);
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Supplies = [], HungryTick = sim.Tick - (16 * hour) + 5 };
        sim.Step(10);

        Assert.Equal(1, Party(sim).Train!.Deserted);
        EntityId deserter = Assert.Single(before.Except(Fighters(sim)));
        Assert.False(world.PartyMembers.Has(deserter));
        Assert.True(CombatRules.IsAlive(sim, deserter));
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.Deserted);
        (int mx, int my) = CombatTestWorld.MeetingTile(sim);
        (int dx, int dy) = CombatTestWorld.TileOf(sim, deserter);
        Assert.True(Math.Max(Math.Abs(dx - mx), Math.Abs(dy - my)) <= sim.Content.Travel.PlaceRadiusTiles + 2, $"{dx},{dy} far from {mx},{my}");

        sim.Step((int)(2 * hour));
        Assert.Equal(2, Party(sim).Train!.Deserted);
    }

    // The plunder loads two days of food for the army onto the train (never more than it was loaded with) and the army is fed again.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ThePlunderFeedsTheArmyAgain()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(guards: 4, food: 800);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        long full = CampaignRules.FoodLeft(sim.Content, Party(sim));
        WagonRules.OnPlundered(sim, world);
        Assert.Equal(full, CampaignRules.FoodLeft(sim.Content, Party(sim))); // full: nothing more

        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Supplies = [], HungryTick = sim.Tick - 100 };
        WagonRules.OnPlundered(sim, world);
        long perDay = (long)soldiers.Count * sim.Content.Campaign.FoodPerFighterPerDay;
        long fed = CampaignRules.FoodLeft(sim.Content, Party(sim));
        Assert.InRange(fed, perDay * sim.Content.Campaign.Wagon!.PlunderFoodDays, (perDay * sim.Content.Campaign.Wagon.PlunderFoodDays) + 20);
        Assert.Equal(FactionTable.Never, Party(sim).HungryTick);
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.Resupplied);
    }

    // The wagons stand in the field camp; one burnt takes its share of the food and the stock; the rest leave with the army, the report counts it.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AWagonLostTakesItsShareAndTheReportCountsIt()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(Guards, food: 1200);
        JobTestWorld.Fill(sim, storage, "stone", 40);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        WagonTrain train = Party(sim).Train!;
        Assert.Equal(2, train.CartList.Count);
        int hp = sim.Content.Units.Single(u => u.Id == sim.Content.Campaign.Wagon!.Unit).Hp;
        Assert.All(train.CartList, c =>
        {
            Assert.True(CombatRules.IsAlive(sim, c));
            Assert.Equal(hp, world.Combatants.Get(c).Hp);
            Assert.Equal(FactionIds.Player, world.Combatants.Get(c).Faction);
            Assert.False(world.PartyMembers.Has(c));
            Assert.True(Within(sim, c, Party(sim).CampTile, sim.Content.Travel.PlaceRadiusTiles + 1));
            Assert.NotNull(CommandOrders.WhyNot(sim, world, c)); // nobody orders a wagon
        });

        long food = CampaignRules.FoodLeft(sim.Content, Party(sim));
        int stock = WagonRules.StockLeft(sim.Content, Party(sim));
        Assert.Equal(40, stock);
        EntityId burnt = train.CartList[0];
        CombatRules.Damage(sim, burnt, 100000, EntityId.None);
        Assert.False(CombatRules.IsAlive(sim, burnt));
        train = Party(sim).Train!;
        Assert.Equal((1, 1, 1), (train.Wagons, train.Lost, train.CartList.Count));
        Assert.InRange(CampaignRules.FoodLeft(sim.Content, Party(sim)), (food / 2) - 20, (food / 2) + 20);
        Assert.Equal(20, WagonRules.StockLeft(sim.Content, Party(sim)));
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.WagonLost && e.Ticks == 1);
        EntityId left = train.CartList[0];

        Order(sim, CampaignRules.WithdrawOrder);
        CampaignReport report = StepUntilHome(sim, 30000);
        Assert.Equal(1, report.WagonsLost);
        Assert.True(report.FoodDaysLeft > 0, report.ToString());
        Assert.False(report.Hungry);
        Assert.False(sim.Entities.IsAlive(left)); // the wagon left the map with the army
        Assert.Equal(20, JobTestWorld.StoredEverywhere(sim, "stone")); // the stock left came home
    }

    // The stock pays a member's cost (a shot, a ladder) instead of the storages; a fighter of no campaign with a train pays from the storages.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheStockPaysForTheMembersOfTheCampaign()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        JobTestWorld.Fill(sim, storage, "wood", 10);
        JobTestWorld.Fill(sim, storage, "lumber", 20);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        EntityId member = Fighters(sim)[0];
        Assert.Equal(40, WagonRules.StockLeft(sim.Content, Party(sim))); // 10 wood, 15 lumber at two
        IReadOnlyList<ItemAmountDef> ladder = sim.Content.Siege.LadderCost!;
        int cost = WagonRules.StockCost(sim, ladder);
        Assert.True(WagonRules.TryPay(sim, member, ladder, spend: false));
        Assert.Equal(40, WagonRules.StockLeft(sim.Content, Party(sim)));
        long spentBefore = SpentOfStock(sim);
        Assert.True(WagonRules.TryPay(sim, member, ladder, spend: true));
        Assert.InRange(WagonRules.StockLeft(sim.Content, Party(sim)), 40 - cost - 1, 40 - cost);
        Assert.True(SpentOfStock(sim) > spentBefore, "the stock spent goes into the economy's ledger");
        Assert.False(WagonRules.TryPay(sim, member, [new ItemAmountDef("wood", 500)], spend: false));
        Assert.True(WagonRules.PaysFor(sim, [member]));
        Assert.Null(WagonRules.TryPay(sim, PlayerRaidTestWorld.Garrison(sim, camp.Id)[0], ladder, spend: false));
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, "wood"));
    }

    private static long SpentOfStock(Simulation sim)
    {
        sim.Content.TryGetId("wood", out DefId wood);
        sim.Content.TryGetId("lumber", out DefId lumber);
        return sim.World!.Ledger.Get(Core.Economy.LedgerFlow.Spent, wood) + sim.World.Ledger.Get(Core.Economy.LedgerFlow.Spent, lumber);
    }

    // The save in the middle — on the trip, in the field camp with the wagons, on the way home — goes on tick for tick.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("trip")]
    [InlineData("camp")]
    [InlineData("home")]
    public void ASaveWithATrainGoesOnAlike(string phase)
    {
        Simulation first = Run(phase);
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        Assert.Equal(Party(first).Train, Party(copy).Train);
        for (int i = 0; i < 300; i++)
        {
            first.Step();
            copy.Step();
            Assert.True(first.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {first.Tick} differs after the load in {phase}.");
        }

        static Simulation Run(string phase)
        {
            (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(Guards, food: 1200);
            JobTestWorld.Fill(sim, storage, "stone", 40);
            Start(sim, camp.Id, wagon: WagonSize.Medium);
            StepUntil(sim, CampaignPhase.March);
            sim.Step(20);
            if (phase == "trip")
            {
                return sim;
            }

            StepUntil(sim, CampaignPhase.Camp, 6000);
            sim.Step(10);
            if (phase == "camp")
            {
                Assert.NotEmpty(Party(sim).Train!.CartList);
                return sim;
            }

            Order(sim, CampaignRules.WithdrawOrder);
            CombatTestWorld.StepUntil(sim, () => Party(sim).ReturnTick != FactionTable.Never, 3000);
            sim.Step(10);
            return sim;
        }
    }

    // A loaded game whose wagon is no wagon of the player is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ALoadedTrainWithAStrangeWagonIsRefused()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = NewGame(Guards, food: 1200);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp);
        GameWorld world = sim.World!;
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        Assert.Null(WagonRules.CheckOnLoad(sim, Party(sim)));
        PartyRecord bad = Party(sim) with { Train = Party(sim).Train! with { Carts = [soldiers[0]] } };
        Assert.NotNull(WagonRules.CheckOnLoad(sim, bad));
        _ = index;
    }

    // The step's criterion (A3-19): a campaign with a catapult and a train arrives — the catapult comes within its reach of a whole wall of the war
    // camp — and the train's stock, not the storages, is what it would shoot (the storages do not change while the army is out; what is left
    // comes home). Step 4, wave 4.11 (AX75): its crew now stands by it at its post (Batteries), so it shoots in the storm, paid from the stock.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void ACatapultOfTheCampaignArrivesWithTheTrainsStock()
    {
        var stand = new CampaignStand(CampaignStandTactic.Storm, 0, guards: 18, archers: 6, garrisonPoints: 480, rams: 1, catapults: 1, campLevel: 1, era: "town",
            wagon: WagonSize.Medium, stone: 60);
        Simulation sim = stand.Sim;
        int loaded = -1;
        int left = -1;
        int home = -1;
        int shots = 0;
        bool steady = true;
        EntityId catapult = EntityId.None;
        int wallClosest = int.MaxValue;
        long seen = sim.World!.CombatEvents.Count == 0 ? 0 : sim.World.CombatEvents[^1].Sequence;
        stand.OnStep = () =>
        {
            foreach (CombatEvent e in sim.World.CombatEvents.Where(e => e.Sequence > seen))
            {
                seen = e.Sequence;
                shots += e.Kind == CombatEventKind.EngineFired && e.Name == "siege_catapult" ? 1 : 0;
            }

            if (catapult == EntityId.None)
            {
                catapult = sim.World.Combatants.Entities.ToArray().FirstOrDefault(e => sim.Content.Get(sim.World.Combatants.Get(e).Unit).Id == "siege_catapult");
            }

            if (CampaignRules.TryGet(sim.World!, out PartyRecord p0) && p0.Phase == CampaignPhase.Assault && CombatRules.IsAlive(sim, catapult) && sim.Positions.Has(catapult))
            {
                (int x, int y) = CombatTestWorld.TileOf(sim, catapult);
                foreach (EntityId b in SettlementMaterializer.BuildingsOf(sim.World, stand.CampId))
                {
                    Core.Buildings.Building bb = sim.World.Buildings.Get(b);
                    if (Core.Siege.SiegeHooks.WorkingLevel(sim.Content, bb)?.Defense?.Kind is "wall" or "gate" or "tower"
                        && sim.World.Durabilities.TryGet(b, out Core.Siege.Durability dur) && dur.Hp > 0)
                    {
                        wallClosest = Math.Min(wallClosest, Core.Siege.Engines.EngineRules.Nearest(sim, bb, x, y, sim.World.Size).Distance);
                    }
                }

            }

            if (CampaignRules.TryGet(sim.World!, out PartyRecord party) && party.Train is { Wagons: > 0 } train)
            {
                int stored = JobTestWorld.StoredEverywhere(sim, "stone") + JobTestWorld.StoredEverywhere(sim, "wood");
                loaded = loaded < 0 ? train.SiegeStock : loaded;
                left = WagonRules.StockLeft(sim.Content, party);
                home = home < 0 ? stored : home;
                steady &= stored >= home; // the storages pay nothing while the army is out (the plunder may bring some)
            }
        };

        CampaignStandOutcome outcome = stand.Run();
        output.WriteLine($"{outcome.Report.Outcome} in {outcome.Ticks} ticks, out {outcome.Report.Out}, the catapult came within {wallClosest} tiles of a wall, "
            + $"shot {shots} times, stock {loaded} → {left}");
        int reach = sim.Content.Units.Single(u => u.Id == "siege_catapult").Range;
        Assert.True(wallClosest <= reach, $"the catapult came no nearer than {wallClosest} tiles to a whole wall (reach {reach})");
        Assert.Equal(100, loaded); // 60 stone, then 40 of the stand's wood
        Assert.True(shots > 0, "the catapult of the campaign never shot (AX75)");
        Assert.True(left <= loaded - shots, $"{shots} shots, the stock went from {loaded} to {left}");
        Assert.True(steady, "the storages paid while the army was out");
        Assert.True(home + left <= JobTestWorld.StoredEverywhere(sim, "stone") + JobTestWorld.StoredEverywhere(sim, "wood"), "what was not spent did not come home");
    }

    // A shot of the campaign's catapult is paid out of the train's stock (EngineRules.OnShot), the storages keep their stone.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    public void TheCampaignsCatapultShootsOutOfTheStock()
    {
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(guards: 4, food: 800);
        (int hx, int hy) = CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);
        (int cx, int cy) = CombatTestWorld.PassableNear(sim, hx - 3, hy + 3);
        EntityId catapult = CombatTestWorld.Spawn(sim, "siege_catapult", FactionIds.Player, cx, cy);
        JobTestWorld.Fill(sim, storage, "stone", 50);
        Start(sim, camp.Id, wagon: WagonSize.Small);
        StepUntil(sim, CampaignPhase.Camp, 30000);
        GameWorld world = sim.World;
        Assert.True(world.PartyMembers.Has(catapult), "the catapult went along");
        Assert.Equal(40, WagonRules.StockLeft(sim.Content, Party(sim)));
        Assert.Equal(10, JobTestWorld.StoredEverywhere(sim, "stone"));
        UnitDef unit = sim.Content.Units.Single(u => u.Id == "siege_catapult");
        Core.Siege.Engines.EngineRules.OnShot(sim, world, catapult, unit, EntityId.None);
        Assert.Equal(39, WagonRules.StockLeft(sim.Content, Party(sim)));
        Assert.Equal(10, JobTestWorld.StoredEverywhere(sim, "stone"));
        Assert.Contains(Core.Siege.Engines.EngineRules.Diagnose(sim, catapult), d => d.Key == "engine.shot" && d.State == DiagnosisState.Ok);

        // The stock spent, the catapult may not shoot though the storages hold stone.
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Supplies = [.. Party(sim).SupplyList.Where(s => sim.Content.Get<ItemDef>(s.Item).FoodValue > 0)] };
        Assert.False(WagonRules.TryPay(sim, catapult, [new ItemAmountDef("stone", 1)], spend: false));
        Assert.Contains(Core.Siege.Engines.EngineRules.Diagnose(sim, catapult), d => d.Key == "engine.shot" && d.State == DiagnosisState.Fail);
    }
}
