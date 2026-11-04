using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The army's upkeep and the gold sinks (wave 3, К8, К13, К35): a soldier eats twice, pays no tax and is paid 1 gold plus 1 per
/// center level, so it never brings in gold; unpaid, one soldier a day leaves. Gold costs of buildings come out of the treasury
/// and go back into it; the luxury buildings draw newcomers and feast once a week for gold.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class UpkeepTests
{
    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-ECO-10")]
    public void ASoldierEatsTwicePaysTaxAndIsPaidMoreThanItPays()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ArmyUpkeepDef army = sim.Content.Economy.Army!;
        SpawnIdle(sim, "farmer");
        SpawnIdle(sim, "farmer");
        SpawnIdle(sim, "guard");
        SpawnIdle(sim, "archer");
        Assert.Equal(2, FoodSupply.Soldiers(sim));
        Assert.Equal((4L * 4) + (2L * army.ExtraFoodPerDay), FoodSupply.DailyNeed(sim));
        Assert.Equal(2L * army.ExtraFoodPerDay, FoodSupply.ArmyFoodPerDay(sim));
        Assert.Equal(1, FoodSupply.CenterLevel(sim)); // the campfire
        Assert.Equal(4 * sim.Content.Economy.TaxPerResidentPerDay, FoodSupply.TaxPerDay(sim)); // wave 3 (AO14): the soldiers pay too
        Assert.Equal(army.WageBase + army.WagePerCenterLevel, FoodSupply.WagePerSoldier(sim));
        Assert.Equal(2 * (army.WageBase + army.WagePerCenterLevel), FoodSupply.WagesPerDay(sim));

        // К8: at every center level a soldier's wage is more than the tax it pays — it never brings income.
        Assert.True(army.PaysTax);
        for (int level = 1; level <= 3; level++)
        {
            Assert.True(army.WageAt(level) > sim.Content.Economy.TaxPerResidentPerDay * level);
        }

        // The day's start: tax in, wages out.
        Fill(sim, storage, "bread", 100);
        sim.World!.Treasury = 10;
        StepToDay(sim, 1);
        Assert.Equal(10 + (4 * sim.Content.Economy.TaxPerResidentPerDay) - 4, sim.World.Treasury);
        EconomyEvent wages = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Wages);
        Assert.Equal((4, 0, 2), (wages.Amount, wages.Lost, wages.DaysLeft));
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    public void TheDailyBalanceIsTaxLessWagesLessTheFeastsShare()
    {
        (Simulation sim, _) = NewSettlement();
        for (int i = 0; i < 6; i++)
        {
            SpawnIdle(sim, "farmer");
        }

        SpawnIdle(sim, "guard");
        DailyBalance none = DailyBalance.Of(sim);
        Assert.Equal((7, 2, 1, 0), (none.Tax, none.Wages, none.Soldiers, none.FeastsPerWeek)); // the guard pays its tax too
        Assert.Equal(5, none.Net);
        Assert.Equal(sim.Content.Economy.Army!.ExtraFoodPerDay, none.ArmyFood);
        Assert.Equal(21, none.DaysToWinter);
        Assert.Equal(4, none.Firewood); // 7 × 500 ‰, rounded up

        Core.Tests.Buildings.BuildingTestWorld.UnlockEraOf(sim, "tavern");
        sim.World!.Treasury = 100;
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "tavern");
        DailyBalance feasting = DailyBalance.Of(sim);
        Assert.Equal(7 * 3, feasting.FeastsPerWeek);
        Assert.Equal(7 - 2 - 3, feasting.Net);
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-WAR-01")]
    public void UnpaidSoldiersGrumbleAndStayUntilTheGoldComes()
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 1);
        EntityId farmer = sim.World!.Residents.Entities[0];
        EntityId guard = SpawnIdle(sim, "guard");
        EntityId archer = SpawnIdle(sim, "archer");
        ArmyUpkeepDef army = sim.Content.Economy.Army!;
        int wages = FoodSupply.WagesPerDay(sim);
        int tax = FoodSupply.TaxPerDay(sim);
        Assert.Equal((4, 3), (wages, tax)); // two soldiers at 1 + 1 a day; everyone pays the tax of 1 (AO14)
        sim.World.Treasury = 1000;
        StepToDay(sim, 1); // the first payday: before it nobody has missed a wage
        sim.World.Treasury = 4;
        sim.Step();
        Assert.False(ArmyMorale.IsGrumbling(sim));
        Assert.Equal(4, ArmyMorale.DaysUntilUnpaid(sim)); // 4 + 3 − 4 − 1 × 3 days: the warning starts WarnDays ahead

        // A morning without the wages: the soldiers stay (P-78), they grumble — the event, no own raid, weaker in a fight.
        sim.World.Treasury = 0;
        sim.Step();
        Assert.True(ArmyMorale.IsGrumbling(sim));
        Assert.Equal(0, ArmyMorale.DaysUntilUnpaid(sim));
        Core.Combat.FighterStats paid = StatsWithMorale(sim, farmer);
        StepToDay(sim, 2);
        EconomyEvent unpaid = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Wages);
        Assert.Equal((tax, wages - tax), (unpaid.Amount, unpaid.Lost)); // the morning's tax paid what it could
        Assert.Contains(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.Grumbling && e.Amount == 2);
        Assert.All(new[] { guard, archer }, s => Assert.NotEqual(ResidentState.Leaving, sim.World.Residents.Get(s).State));
        Assert.True(ArmyMorale.IsGrumblingSoldier(sim, guard));
        Assert.False(ArmyMorale.IsGrumblingSoldier(sim, farmer));
        Assert.Equal(Core.Raids.PlayerRaidRules.Unpaid, Core.Raids.PlayerRaidRules.WhyNot(sim, OrcCamp(sim), Core.Factions.AssaultMode.Plunder));
        Core.Combat.FighterStats grumbling = StatsWithMorale(sim, guard);
        Assert.Equal((army.GrumbleAttackMalus, army.GrumbleDefenseMalus), (FullStats(sim, guard).Attack - grumbling.Attack, FullStats(sim, guard).Defense - grumbling.Defense));
        Assert.Equal(paid, StatsWithMorale(sim, farmer)); // a villager does not grumble

        // The gold comes (a sale, the tax): the grumbling ends at once, nobody went.
        sim.World.Treasury = 100;
        sim.Step();
        Assert.False(ArmyMorale.IsGrumbling(sim));
        Assert.NotEqual(Core.Raids.PlayerRaidRules.Unpaid, Core.Raids.PlayerRaidRules.WhyNot(sim, OrcCamp(sim), Core.Factions.AssaultMode.Plunder));

        // No food grumbles too.
        sim.World.DaysWithoutFood = 1;
        sim.Step();
        Assert.True(ArmyMorale.IsGrumbling(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-03")]
    public void GrumblingSoldiersTakeNoAlarmPost()
    {
        (Simulation sim, _) = Core.Tests.War.RaidTestWorld.NewTown(villagers: 0);
        EntityId guard = SpawnIdle(sim, "guard");
        sim.World!.Treasury = 100;
        StepToDay(sim, 1);
        sim.World.Treasury = 0;
        sim.Step();
        Assert.True(ArmyMorale.IsGrumbling(sim)); // the guard's own tax of 1 does not pay its wage of 2
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.Equal(ResidentState.Defending, sim.World.Residents.Get(guard).State);
        Assert.False(sim.World.CombatOrders.Has(guard));

        // Paid: the guard goes to its post.
        sim.World.Treasury = 500;
        sim.Step(3);
        Assert.True(sim.World.CombatOrders.Has(guard));
    }

    private static Core.Combat.FighterStats StatsWithMorale(Simulation sim, EntityId entity) =>
        Core.Combat.WeaponTiers.StatsOf(sim, entity, sim.World!.Combatants.Get(entity), 0);

    // The stats the soldier would have paid: the same with gold in the treasury for this tick's question.
    private static Core.Combat.FighterStats FullStats(Simulation sim, EntityId entity)
    {
        int treasury = sim.World!.Treasury;
        int days = sim.World.DaysWithoutFood;
        sim.World.Treasury = 100_000;
        sim.World.DaysWithoutFood = 0;
        sim.World.GrumbleTick = -1;
        Core.Combat.FighterStats stats = StatsWithMorale(sim, entity);
        sim.World.Treasury = treasury;
        sim.World.DaysWithoutFood = days;
        sim.World.GrumbleTick = -1;
        return stats;
    }

    private static int OrcCamp(Simulation sim) =>
        sim.World!.Factions.Settlements.First(s => Core.Factions.FactionIds.RaceOf(sim.Content, s.Faction).Raids).Id;

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    [Trait("Req", "FR-ECO-06")]
    public void AGoldCostIsPaidOutOfTheTreasuryAndRefundedIntoIt()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "sawmill");
        Core.Tests.Buildings.BuildingTestWorld.UnlockEraOf(sim, "barracks"); // the village opens the sawmill II
        Assert.True(sim.Content.TryGetId("gold", out DefId gold));
        Assert.Equal(new ItemAmountDef("gold", 60), sim.Content.Get<BuildingDef>(sim.World!.Buildings.Get(sawmill).Def).Levels[1].Cost.Single(c => c.Item == "gold"));

        Core.Tests.Buildings.BuildingTestWorld.Give(sim, "lumber", 25);
        Core.Tests.Buildings.BuildingTestWorld.Give(sim, "stone", 15);
        sim.World.Treasury = 59;
        Assert.Equal(59, Construction.CountAvailable(sim, gold));
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckUpgrade(sim, sawmill));
        sim.World.Treasury = 100;
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new UpgradeBuildingCommand(sawmill)).Result);
        Assert.Equal(40, sim.World.Treasury);
        Assert.Equal(0, Core.Tests.Buildings.BuildingTestWorld.BackpackCount(sim, "gold")); // never into a pack or a storage

        // Cancelled, the gold comes back into the treasury.
        Assert.Equal(BuildResult.Ok, Core.Tests.Buildings.BuildingTestWorld.Order(sim, new CancelBuildingCommand(sawmill)).Result);
        Assert.Equal(100, sim.World.Treasury);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-ECO-06")]
    public void ATavernDrawsWanderersAndFeastsOnceAWeekForGold()
    {
        Simulation sim = Residents.ResidentTestWorld.NewResidentGame();
        Residents.ResidentTestWorld.Settle(sim, houses: 3);
        for (int i = 0; i < 3; i++)
        {
            Residents.ResidentTestWorld.Spawn(sim);
        }

        Core.Tests.Buildings.BuildingTestWorld.UnlockEraOf(sim, "tavern");
        sim.World!.Treasury = 50;
        EntityId tavern = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "tavern");
        LuxuryDef luxury = sim.Content.Get<BuildingDef>(sim.World.Buildings.Get(tavern).Def).Levels[0].Luxury!;
        Assert.Equal(luxury.ArrivalPoints, Arrivals.ComputeOdds(sim).LuxuryPoints);
        Assert.Equal(luxury.FeastGoldPerResident * 3, Luxury.FeastCost(sim, luxury));

        // The feast day's second roll: the feast is paid and opens the roll (three residents, chance or not).
        long feastDay = sim.Now.Day + Luxury.DaysToFeast(sim, luxury);
        Assert.True(Luxury.IsFeastDay(sim, luxury, feastDay));
        Assert.True(Luxury.FeastDue(sim, feastDay));
        long roll = sim.Calendar.FirstTickOf(feastDay, sim.Content.Economy.ArrivalExtraHour);
        Residents.ResidentTestWorld.StepTo(sim, roll - 1);
        int cost = Luxury.FeastCost(sim, luxury);
        sim.World.Treasury = 1000;
        Residents.ResidentTestWorld.StepTo(sim, roll + 1);
        EconomyEvent feast = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Feast);
        Assert.Equal(("tavern", cost, luxury.FeastArrivalPoints, tavern), (feast.Item, feast.Amount, feast.DaysLeft, feast.Building));
        Assert.Equal(1000 - cost, sim.World.Treasury);

        // Without the gold there is no feast (and nothing is paid).
        long next = sim.Calendar.FirstTickOf(feastDay + sim.Content.Time.DaysPerWeek, sim.Content.Economy.ArrivalExtraHour);
        Residents.ResidentTestWorld.StepTo(sim, next - 1);
        cost = Luxury.FeastCost(sim, luxury);
        sim.World.Treasury = cost - 1;
        Residents.ResidentTestWorld.StepTo(sim, next + 1);
        EconomyEvent none = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Feast);
        Assert.Equal((0, cost), (none.Amount, none.Lost));
        Assert.Equal(cost - 1, sim.World.Treasury);
    }

    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-09")]
    public void EachEraAllowsOnlySoManyOfABuildingAndTheNextRaisesIt()
    {
        (Simulation sim, _) = NewSettlement();
        Assert.True(sim.Content.TryGet("house", out BuildingDef house));
        Assert.Equal(4, Construction.EraLimitOf(sim, house));
        for (int i = Construction.CountOwned(sim, "house"); i < 4; i++)
        {
            Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
            (int x, int y) = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
            Core.Tests.Buildings.BuildingTestWorld.Place(sim, "house", x, y, give: false); // unfinished ones count too
        }

        Core.Tests.Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
        (int fx, int fy) = FreeTile(sim);
        Assert.Equal(BuildResult.EraLimit, Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason);
        Assert.Equal("era_limit", Construction.NameOf(BuildResult.EraLimit));
        Assert.Equal("village", Construction.EraRaisingLimit(sim.Content, house, 4)!.Id);
        Assert.Null(Construction.EraRaisingLimit(sim.Content, house, 50));

        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        Assert.Equal(10, Construction.EraLimitOf(sim, house));
        Assert.NotEqual(BuildResult.EraLimit, Construction.CheckPlacement(sim, "house", fx, fy, 0).Reason);
    }

    // A tile where a house could stand but for its era limit (searched with the limit lifted for a moment).
    private static (int X, int Y) FreeTile(Simulation sim)
    {
        DefId reached = sim.World!.ReachedEra;
        Assert.True(sim.Content.TryGetId("fortress", out DefId fortress));
        sim.World.ReachedEra = fortress;
        (int x, int y) spot = Core.Tests.Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
        sim.World.ReachedEra = reached;
        return spot;
    }
}
