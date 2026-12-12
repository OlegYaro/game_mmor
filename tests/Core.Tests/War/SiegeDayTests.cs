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
/// Concept rework step 4, wave 4.11 (A3-05): the days of the siege — once a siege day the field camp gets its order (bombard, blockade, mine,
/// parley); the blockade takes a share of the garrison, the bombardment sends the guns with their crews to the walls, the mine brings the wall
/// down unless the garrison finds it, the envoys take the camp's surrender; the limit of the siege; the save in the middle.
/// </summary>
public sealed class SiegeDayTests(ITestOutputHelper output)
{
    private const int WarCamp = 1;

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheDataHasThePlansNumbers()
    {
        CampaignSiegeDef rules = Assert.IsType<CampaignSiegeDef>(Core.Tests.Sim.SimTestData.Real.Campaign.Siege);
        Assert.Equal((8, 50, 2, 3, 40), (rules.SiegeDayHour, rules.BlockadePermillePerDay, rules.MineDays, rules.MineTiles, rules.MineStock));
        Assert.Equal((300, 2000, 7), (rules.ParleyMoraleBelow, rules.ParleyPowerRatio, rules.MaxSiegeDays));
        Assert.Empty(rules.CheckConsistency());
        Assert.NotEmpty((rules with { MineDays = 7 }).CheckConsistency());
        Assert.Equal(["none", "bombard", "blockade", "mine", "parley"], SiegeDayRules.Names);
        Assert.All(SiegeDayRules.Names.Skip(1), n => Assert.Contains(n, CampaignRules.Orders));
        Assert.False(SiegeDayRules.TryParse("storm", out _));
        Assert.Equal("none", SiegeDayRules.NameOf((SiegeOrder)99));
    }

    // An order of the day only in the field camp, once a siege day; the next siege day takes a new one.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AnOrderOfTheDayIsGivenInTheFieldCampOnceASiegeDay()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 1200);
        Assert.Equal(CampaignRules.NoCampaign, SiegeDayRules.WhyNot(sim, "blockade"));
        Assert.Null(SiegeDayRules.Of(sim));
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.March);
        Assert.Equal(CampaignRules.NotNow, CampaignRules.WhyNotOrder(sim, "blockade", -1));
        Assert.Equal(CampaignRules.UnknownOrder, SiegeDayRules.WhyNot(sim, "none"));
        StepUntil(sim, CampaignPhase.Camp, 8000);
        SiegeView view = Assert.IsType<SiegeView>(SiegeDayRules.Of(sim));
        Assert.Equal((0, SiegeOrder.None, 1000, 7), (view.Day, view.Order, view.Morale, view.MaxDays));
        Assert.True(view.TicksToNextDay > 0 && view.TicksToNextDay <= sim.Calendar.TicksPerDay);

        Order(sim, "blockade");
        Assert.Equal(SiegeOrder.Blockade, SiegeDayRules.Of(sim)!.Order);
        Assert.Contains(sim.World!.CampaignEvents, e => e.Kind == CampaignEventKind.SiegeOrder && e.Reason == "blockade");
        Assert.Equal(SiegeDayRules.OrderedToday, CampaignRules.WhyNotOrder(sim, "mine", -1));
        Order(sim, "parley");
        Assert.Equal(SiegeDayRules.OrderedToday, LastRefusal(sim));

        CombatTestWorld.StepUntil(sim, () => SiegeDayRules.Of(sim)!.Day >= 1, (int)sim.Calendar.TicksPerDay + 10);
        Assert.Equal(SiegeOrder.None, SiegeDayRules.Of(sim)!.Order);
        Assert.Equal(1, Party(sim).Siege!.Days);
        Assert.Null(CampaignRules.WhyNotOrder(sim, "blockade", -1));

        Order(sim, CampaignRules.AssaultOrder);
        Assert.Equal(CampaignRules.NotNow, SiegeDayRules.WhyNot(sim, "blockade")); // in the storm no order of the day
    }

    // A day of blockade takes a twentieth of the garrison on the map (rounded up) and of its points kept, and lowers its morale.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ADayOfBlockadeTakesAShareOfTheGarrisonAndItsMorale()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 1200);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        CampaignSiegeDef rules = sim.Content.Campaign.Siege!;
        int before = SiegeDayRules.Of(sim)!.Garrison;
        int kept = PlayerRaidTestWorld.Record(sim, camp.Id).Garrison;
        Order(sim, "blockade");
        Assert.Equal(before, Party(sim).Siege!.Garrison);
        CombatTestWorld.StepUntil(sim, () => SiegeDayRules.Of(sim)!.Day >= 1, (int)sim.Calendar.TicksPerDay + 10);

        int took = (int)(((long)before * rules.BlockadePermillePerDay) + 999) / 1000;
        SiegeDays siege = Party(sim).Siege!;
        output.WriteLine($"garrison {before} → {SiegeDayRules.Of(sim)!.Garrison}, kept {kept} → {PlayerRaidTestWorld.Record(sim, camp.Id).Garrison}, morale {SiegeDayRules.Of(sim)!.Morale}");
        Assert.Equal(took, siege.Starved);
        Assert.True(SiegeDayRules.Of(sim)!.Garrison <= before - took);
        Assert.Equal(kept - (int)((long)kept * rules.BlockadePermillePerDay / 1000), PlayerRaidTestWorld.Record(sim, camp.Id).Garrison);
        Assert.Equal(1000 - rules.BlockadeMoralePerDay, siege.Morale);
        Assert.True(SiegeDayRules.Of(sim)!.Morale <= siege.Morale - (took * 1000 / before));
        CampaignEvent day = sim.World!.CampaignEvents.Last(e => e.Kind == CampaignEventKind.SiegeDay);
        Assert.Equal(("blockade", took), (day.Reason, day.Tile));
    }

    // Bombard needs a gun that harms walls; with one, the catapult and its crew go up to the wall and shoot it all day, and come back after.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    public void ADayOfBombardmentSendsTheCatapultWithItsCrewAndTheWallsKeepTheDamage()
    {
        (Simulation bare, _, SettlementRecord bareCamp, _) = NewGame(8, food: 1200);
        Start(bare, bareCamp.Id);
        StepUntil(bare, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegeDayRules.NoGuns, SiegeDayRules.WhyNot(bare, "bombard"));

        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        GameWorld world = sim.World!;
        SetLevel(sim, camp.Id, WarCamp);
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        (int x, int y) = CombatTestWorld.PassableNear(sim, hx - 3, hy + 3);
        EntityId catapult = CombatTestWorld.Spawn(sim, "siege_catapult", FactionIds.Player, x, y);
        JobTestWorld.Fill(sim, storage, "stone", 60);
        Start(sim, camp.Id, wagon: WagonSize.Medium);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Assert.Null(SiegeDayRules.WhyNot(sim, "bombard"));
        Order(sim, "bombard");
        long seen = world.CombatEvents.Count == 0 ? 0 : world.CombatEvents[^1].Sequence;
        int shots = 0;
        CombatTestWorld.StepUntil(sim, () =>
        {
            foreach (CombatEvent e in world.CombatEvents.Where(e => e.Sequence > seen))
            {
                seen = e.Sequence;
                shots += e.Kind == CombatEventKind.EngineFired ? 1 : 0;
            }

            return SiegeDayRules.Of(sim)!.Day >= 1;
        }, (int)sim.Calendar.TicksPerDay + 10);

        int damaged = SettlementMaterializer.BuildingsOf(world, camp.Id).Count(b => world.Durabilities.TryGet(b, out Core.Siege.Durability d) && d.Hp < Core.Siege.Fortifications.MaxHp(sim, b));
        output.WriteLine($"{shots} shots, {damaged} buildings of the camp damaged, morale {SiegeDayRules.Of(sim)!.Morale}");
        Assert.True(shots > 0, "the catapult never shot on its day of bombardment");
        Assert.True(damaged > 0, "no building of the camp keeps a wound");
        Assert.True(!world.CombatOrders.TryGet(catapult, out CombatOrder order) || order.Kind == CombatOrderKind.Follow, "the catapult stayed at its post after the day");
        Assert.True(SiegeDayRules.Of(sim)!.Morale <= 1000 - sim.Content.Campaign.Siege!.BombardMoralePerDay);
    }

    // A mine costs the train's stock; each day of digging the garrison may find it (a roll by hash); after mineDays it brings mineTiles walls down.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    public void AMineIsFoundOrBringsTheWallDownByTheRoll()
    {
        (Simulation none, _, SettlementRecord noneCamp, _) = NewGame(8, food: 1200);
        SetLevel(none, noneCamp.Id, WarCamp);
        Start(none, noneCamp.Id);
        StepUntil(none, CampaignPhase.Camp, 8000);
        Assert.Equal(SiegeDayRules.NoStock, SiegeDayRules.WhyNot(none, "mine")); // no train, no timbering

        (Simulation sim, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        SetLevel(sim, camp.Id, WarCamp);
        JobTestWorld.Fill(sim, storage, "stone", 200);
        Start(sim, camp.Id, wagon: WagonSize.Large);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        CampaignSiegeDef rules = sim.Content.Campaign.Siege!;
        GameWorld world = sim.World!;
        int stock = WagonRules.StockLeft(sim.Content, Party(sim));
        int spotted = 0;
        int collapsed = 0;
        for (int day = 0; day < rules.MaxSiegeDays - 1 && (spotted == 0 || collapsed == 0); day++)
        {
            int dug = Party(sim).Siege?.Mine ?? 0;
            Assert.Null(SiegeDayRules.WhyNot(sim, "mine"));
            Order(sim, "mine");
            Assert.Equal(dug == 0 ? stock - rules.MineStock : stock, WagonRules.StockLeft(sim.Content, Party(sim)));
            stock = WagonRules.StockLeft(sim.Content, Party(sim));
            int orderDay = Party(sim).Siege!.OrderDay;
            int walls = Walls(sim, camp.Id);
            CombatTestWorld.StepUntil(sim, () => SiegeDayRules.Of(sim)!.Day > orderDay, (int)sim.Calendar.TicksPerDay + 10);
            bool found = SiegeDayRules.MineRoll(sim, Party(sim).Id, orderDay) < rules.MineSpottedPermille;
            output.WriteLine($"day {orderDay}: dug {dug}, found {found}, walls {walls} → {Walls(sim, camp.Id)}");
            if (found)
            {
                spotted++;
                Assert.Equal((0, spotted), (Party(sim).Siege!.Mine, Party(sim).Siege!.Spotted));
                Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.MineSpotted);
            }
            else if (dug + 1 >= rules.MineDays)
            {
                collapsed++;
                Assert.Equal(walls - rules.MineTiles, Walls(sim, camp.Id));
                Assert.Equal(rules.MineTiles, world.CampaignEvents.Last(e => e.Kind == CampaignEventKind.MineCollapsed).Ticks);
                Assert.Equal(0, Party(sim).Siege!.Mine);
            }
            else
            {
                Assert.Equal(dug + 1, Party(sim).Siege!.Mine);
                Assert.Equal(walls, Walls(sim, camp.Id));
            }
        }

        Assert.True(collapsed >= 1, "the mine never brought the wall down");
        Assert.True(spotted >= 1, "the garrison never found the mine");
    }

    // The envoys: refused while the garrison's morale holds, or while the army is not twice the garrison; taken, the camp is plundered without a storm.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheGarrisonSurrendersOnlyBrokenAndToAStrongArmy()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(30, food: 2400);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        GameWorld world = sim.World!;
        Order(sim, "parley");
        CampaignEvent refused = world.CampaignEvents.Last(e => e.Kind == CampaignEventKind.ParleyRefused);
        Assert.Equal((SiegeDayRules.MoraleHolds, 1000L), (refused.Reason, refused.Ticks));

        // The morale broken (as after days of blockade and bombardment): the envoys of a strong army are heard.
        CombatTestWorld.StepUntil(sim, () => SiegeDayRules.Of(sim)!.Day >= 1, (int)sim.Calendar.TicksPerDay + 10);
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Siege = Party(sim).Siege! with { Morale = 100 } };
        Order(sim, "parley");
        Assert.Contains(world.CampaignEvents, e => e.Kind == CampaignEventKind.Surrendered && e.Reason == "plunder");
        Assert.Equal(CampaignPhase.Withdraw, Party(sim).Phase);
        Assert.True(Party(sim).Siege!.Surrendered);
        Assert.Equal(AssaultMode.None, PlayerRaidTestWorld.Record(sim, camp.Id).AssaultMode);
        Assert.Empty(SettlementMaterializer.GarrisonOf(sim, world, PlayerRaidTestWorld.Record(sim, camp.Id)));
        CampaignReport report = StepUntilHome(sim, 30000);
        Assert.Equal((CampaignRules.NameOf(CampaignOutcome.Plundered), true, 2), (report.Outcome, report.Surrendered, report.SiegeDays));
    }

    // A weak army: the garrison's morale broken, its envoys are still sent away for the power.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AWeakArmysEnvoysAreSentAway()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(3, food: 1200);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        GameWorld world = sim.World!;
        Order(sim, "blockade");
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        world.Factions.PartiesList[index] = Party(sim) with { Siege = Party(sim).Siege! with { Morale = 0 } };
        CombatTestWorld.StepUntil(sim, () => SiegeDayRules.Of(sim)!.Day >= 1, (int)sim.Calendar.TicksPerDay + 10);
        Order(sim, "parley");
        Assert.Equal(SiegeDayRules.TooWeak, world.CampaignEvents.Last(e => e.Kind == CampaignEventKind.ParleyRefused).Reason);
        Assert.Equal(CampaignPhase.Camp, Party(sim).Phase);
    }

    // An army that stands maxSiegeDays siege days before the camp without a storm goes home.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AfterTheLimitOfTheSiegeTheArmyGoesHome()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(8, food: 2400);
        Start(sim, camp.Id, wagon: WagonSize.Large); // ten days of food: the hunger sends it home no sooner
        StepUntil(sim, CampaignPhase.Camp, 8000);
        int limit = sim.Content.Campaign.Siege!.MaxSiegeDays;
        CombatTestWorld.StepUntil(sim, () => Phase(sim) != CampaignPhase.Camp, (int)sim.Calendar.TicksPerDay * (limit + 1));
        Assert.Equal((CampaignPhase.Withdraw, CampaignOutcome.TimedOut), (Party(sim).Phase, Party(sim).Outcome));
        Assert.Equal(limit, SiegeDayRules.DayOf(sim, Party(sim)));
    }

    // The save in the middle of a siege — the record of its days, an order of the day running — goes on tick for tick.
    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("blockade")]
    [InlineData("bombard")]
    public void ASaveInTheMiddleOfTheSiegeGoesOnAlike(string order)
    {
        (Simulation first, EntityId storage, SettlementRecord camp, _) = NewGame(8, food: 1200);
        (int hx, int hy) = CombatTestWorld.TileOf(first, first.World!.HeroEntity);
        (int x, int y) = CombatTestWorld.PassableNear(first, hx - 3, hy + 3);
        CombatTestWorld.Spawn(first, "siege_catapult", FactionIds.Player, x, y);
        JobTestWorld.Fill(first, storage, "stone", 40);
        Start(first, camp.Id, wagon: WagonSize.Medium);
        StepUntil(first, CampaignPhase.Camp, 8000);
        Order(first, order);
        first.Step(50);
        Simulation copy = SiegeWorksTests.RoundTrip(first);
        Assert.Equal(Party(first).Siege, Party(copy).Siege);
        Assert.NotNull(Party(copy).Siege);
        for (int i = 0; i < 300; i++)
        {
            first.Step();
            copy.Step();
            Assert.True(first.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {first.Tick} differs after the load ({order}).");
        }
    }

    // A loaded siege on a party that is no campaign that set out, or with a morale out of thousandths, is refused.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AStrangeSiegeIsRefusedOnLoad()
    {
        (Simulation sim, _, SettlementRecord camp, _) = NewGame(4, food: 1200);
        Start(sim, camp.Id);
        StepUntil(sim, CampaignPhase.Camp, 8000);
        Order(sim, "blockade");
        GameWorld world = sim.World!;
        Assert.Null(FactionTable.Check(world.Factions.CaptureState(), sim.Content, world.Size));
        int index = world.Factions.PartiesList.FindIndex(p => p.IsCampaign);
        PartyRecord good = world.Factions.PartiesList[index];
        world.Factions.PartiesList[index] = good with { Siege = good.Siege! with { Morale = 1001 } };
        Assert.NotNull(FactionTable.Check(world.Factions.CaptureState(), sim.Content, world.Size));
        world.Factions.PartiesList[index] = good with { Siege = good.Siege! with { Order = (SiegeOrder)9 } };
        Assert.NotNull(FactionTable.Check(world.Factions.CaptureState(), sim.Content, world.Size));
        world.Factions.PartiesList[index] = good;
    }

    private static void SetLevel(Simulation sim, int camp, int level)
    {
        GameWorld world = sim.World!;
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { Level = level };
    }

    // The whole walls of the camp on the map.
    private static int Walls(Simulation sim, int camp)
    {
        GameWorld world = sim.World!;
        return SettlementMaterializer.BuildingsOf(world, camp).Count(b => Core.Siege.SiegeHooks.WorkingLevel(sim.Content, world.Buildings.Get(b))?.Defense is { Kind: "wall" }
            && world.Durabilities.TryGet(b, out Core.Siege.Durability d) && d.Hp > 0);
    }
}
