using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Food and tax (FR-ECO-10, FR-ECO-06, A5): the daily meal from the storages, the warning, the shortage that slows the
/// work and sends residents away one by one, and the daily tax in gold.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class FoodAndTaxTests
{
    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void TheDailyMealEatsFoodItemsInIdOrderFromTheStoragesOnlyAndWarnsWhenLittleIsLeft()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        for (int i = 0; i < 3; i++)
        {
            SpawnIdle(sim, "blacksmith"); // no job: the stock changes only by eating
        }

        Fill(sim, storage, "vegetable", 20);
        Fill(sim, storage, "berries", 4);
        Give(sim, "berries", 10); // the hero's own
        Assert.True(string.CompareOrdinal("berries", "vegetable") < 0);
        Assert.Equal(4, sim.Content.Economy.FoodPerResidentPerDay);
        Assert.Equal(12, FoodSupply.DailyNeed(sim));
        Assert.Equal(24, FoodSupply.Stored(sim));
        Assert.Equal(2, FoodSupply.DaysLeft(sim));

        StepToDay(sim, 1);

        Assert.Equal(0, Stored(sim, storage, "berries")); // berries first, then eight vegetables
        Assert.Equal(12, Stored(sim, storage, "vegetable"));
        Assert.Equal(10, BackpackCount(sim, "berries"));
        Assert.Equal(0, sim.World!.DaysWithoutFood);
        EconomyEvent low = sim.World.EconomyEvents.Single(e => e.Kind == EconomyEventKind.FoodLow);
        Assert.Equal((sim.Tick, 12, 0, 1), (low.Tick, low.Amount, low.Lost, low.DaysLeft));

        // A day with plenty: no warning.
        Fill(sim, storage, "vegetable", 50);
        StepToDay(sim, 2);
        Assert.DoesNotContain(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.FoodLow && e.Tick == sim.Tick);
        Assert.Equal(50, Stored(sim, storage, "vegetable"));
    }

    /// <summary>
    /// Owner's target of 27.10.2026: one farmer on one field feeds about 6 residents (fields are for farmers only). A farmer
    /// alone on a field next to the storage, without any skill and with the best skill a newcomer can have, harvests 5 to 7
    /// residents' daily food a day over three days (walks to the storage and back included).
    /// </summary>
    [Theory]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-NPC-06")]
    [InlineData(false)]
    [InlineData(true)]
    public void OneFarmerOnOneFieldFeedsAboutSixResidents(bool skilled)
    {
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field");
        EntityId farmer = Spawn(sim, "farmer");
        SetPriorities(sim, farmer, (JobKind.Farm, 1));
        sim.Enqueue(new SetStockLimitCommand("food", -1)); // a full day's harvest, not the stock limit (wave 1b)
        sim.Step();
        int farming = SkillNames.All.ToList().IndexOf("farming");
        ref Resident r = ref sim.World!.Residents.Get(farmer);
        int[] skills = r.Skills.ToArray();
        skills[farming] = skilled ? sim.Content.Economy.InitialSkillMax : 0;
        r = r with { Skills = SkillSet.From(skills) };
        DefId vegetable = Item(sim, "vegetable");

        StepToDay(sim, 1);
        long before = sim.World.Ledger.Get(LedgerFlow.Harvested, vegetable);
        StepToDay(sim, 4);
        long perDay = (sim.World.Ledger.Get(LedgerFlow.Harvested, vegetable) - before) / 3;

        long residentsPermille = perDay * 1000 / sim.Content.Economy.FoodPerResidentPerDay;
        Assert.InRange(residentsPermille, 5000, 7000);
        Assert.Equal(0, sim.World.DaysWithoutFood);
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-ECO-02")]
    public void BreadIsFoodASettlementLivingOnBreadAloneDoesNotGoHungry()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Assert.True(sim.Content.TryGet("bread", out ItemDef bread));
        Assert.Equal((ItemCategories.Food, 2), (bread.Category, bread.FoodValue)); // from the data: wave 3 (V3 = A), bread feeds twice
        Assert.False(bread.Perishable); // and keeps all winter
        Assert.True(sim.Content.TryGet("flour", out ItemDef flour));
        Assert.Equal(0, flour.FoodValue); // flour is not eaten
        EntityId[] residents = [SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith")];
        Fill(sim, storage, "bread", 20);
        Fill(sim, storage, "flour", 10);
        Assert.Equal(40, FoodSupply.Stored(sim));

        for (long day = 1; day <= 3; day++)
        {
            StepToDay(sim, day);
            Assert.Equal(0, sim.World!.DaysWithoutFood);
            Assert.Equal(20 - (int)(day * 3 * sim.Content.Economy.FoodPerResidentPerDay / 2), Stored(sim, storage, "bread"));
        }

        Assert.Equal(10, Stored(sim, storage, "flour"));
        Assert.All(residents, r => Assert.NotEqual(ResidentState.Leaving, sim.World!.Residents.Get(r).State));
        Assert.DoesNotContain(sim.World!.EconomyEvents, e => e.Kind == EconomyEventKind.FoodShortage);
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void AShortageSlowsTheWorkThenResidentsLeaveOneByOneAndAFullMealEndsIt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId house = Build(sim, "house");
        EntityId[] residents = [SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith")];
        EconomyBalanceDef economy = sim.Content.Economy;
        Assert.Equal(2, economy.DaysWithoutFoodUntilFirstLeaves);
        Assert.Equal(1, economy.LeaveIntervalDays);
        Resident first = sim.World!.Residents.Get(residents[0]);
        Assert.Equal(house, first.Home);

        StepToDay(sim, 1);
        Assert.Equal(1, sim.World.DaysWithoutFood);
        EconomyEvent shortage = sim.World.EconomyEvents.Single(e => e.Kind == EconomyEventKind.FoodShortage);
        Assert.Equal((0, 3 * economy.FoodPerResidentPerDay, 1), (shortage.Amount, shortage.Lost, shortage.DaysLeft));
        Assert.Equal(1000 * economy.ShortageSlowdownPermille / 1000, JobBoard.WorkSpeedPermille(sim, first with { Skills = default }, JobKind.Chop));
        Assert.All(residents, r => Assert.NotEqual(ResidentState.Leaving, sim.World.Residents.Get(r).State));

        StepToDay(sim, 2);
        Assert.Equal(2, sim.World.DaysWithoutFood);
        Assert.Equal(2, sim.World.LastLeaveDay);
        Assert.Equal(ResidentState.Leaving, sim.World.Residents.Get(residents[0]).State); // the lowest id goes first
        Assert.Equal(EntityId.None, sim.World.Residents.Get(residents[0]).Home);
        Assert.Equal(house, sim.World.Residents.Get(residents[2]).Home); // the homeless one took the freed place at once
        Assert.Equal(0, Housing.CountHomeless(sim.World)); // a leaving resident wants no place
        Assert.Equal(2, FoodSupply.Eaters(sim.World));
        ResidentEvent left = sim.World.ResidentEvents.Single(e => e.Kind == ResidentEventKind.LeftHungry);
        Assert.Equal(residents[0], left.Resident);
        Assert.True(sim.World.Movers.Get(residents[0]).IsMoving);

        // It walks away and is gone.
        StepUntil(sim, () => !sim.World.Residents.Has(residents[0]), 9000);
        Assert.False(sim.Entities.IsAlive(residents[0]));
        Assert.Contains(sim.World.ResidentEvents, e => e.Kind == ResidentEventKind.Left && e.Resident == residents[0]);
        Assert.Equal(2, sim.World.Residents.Count);

        StepToDay(sim, 3);
        Assert.Equal(ResidentState.Leaving, sim.World.Residents.Get(residents[1]).State); // the next one a day later
        Assert.Equal(3, sim.World.LastLeaveDay);

        // Enough food for everyone: the shortage ends.
        Fill(sim, storage, "vegetable", 30);
        StepToDay(sim, 4);
        Assert.Equal(0, sim.World.DaysWithoutFood);
        Assert.Equal(GameWorld.NoLeaveDay, sim.World.LastLeaveDay);
        Assert.NotEqual(ResidentState.Leaving, sim.World.Residents.Get(residents[2]).State);
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void ALeavingResidentGivesItsLoadToTheStorage()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        StepUntil(sim, () => JobOf(sim, lumberjack).CarryCount > 0);
        int carried = JobOf(sim, lumberjack).CarryCount;

        ResidentRules.Leave(sim, lumberjack);

        Assert.Equal(carried, Stored(sim, storage, "wood"));
        Assert.Equal(ResidentJob.Idle(sim.Tick), JobOf(sim, lumberjack));
        Assert.Empty(sim.World!.Reservations.Reservations);
        while (sim.World.Residents.Has(lumberjack))
        {
            Assert.Equal(JobKind.None, JobOf(sim, lumberjack).Kind); // a leaving resident takes no job
            sim.Step();
        }
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    public void TheTaxIsPaidEveryDayInGoldIntoTheTreasury()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        for (int i = 0; i < 3; i++)
        {
            SpawnIdle(sim, "blacksmith");
        }

        Fill(sim, storage, "vegetable", 100);
        Assert.Equal(1, FoodSupply.CenterLevel(sim));
        int tax = sim.Content.Economy.TaxPerResidentPerDay * 3 * 1;
        Assert.Equal(tax, FoodSupply.TaxPerDay(sim));

        StepToDay(sim, 1);
        Assert.Equal(tax, sim.World!.Treasury);
        Assert.Equal(0, sim.World.Inventories.Get(storage).Count(Item(sim, FoodSupply.TaxItem)));
        EconomyEvent paid = sim.World.EconomyEvents.Single(e => e.Kind == EconomyEventKind.Tax);
        Assert.Equal((FoodSupply.TaxItem, tax, 0), (paid.Item, paid.Amount, paid.Lost));

        // Wave 1b (ECO-012): a full storage, or one that refuses everything, loses no tax: it goes to the treasury.
        Fill(sim, storage, "stone", 50 * 19);
        sim.Enqueue(new SetStorageFilterCommand(storage, 0));
        StepToDay(sim, 2);
        EconomyEvent again = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Tax);
        Assert.Equal((tax, 0), (again.Amount, again.Lost));
        Assert.Equal(2 * tax, sim.World.Treasury);
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    [Trait("Req", "FR-ECO-10")]
    public void WithoutResidentsNobodyEatsOrPaysAndAGameWithoutAWorldHasNoFood()
    {
        (Simulation sim, _) = NewSettlement();
        StepToDay(sim, 1);
        Assert.Empty(sim.World!.EconomyEvents);
        Assert.Equal(-1, FoodSupply.DaysLeft(sim));
        Assert.Equal(0, FoodSupply.TaxPerDay(sim));

        var core = new Simulation(1, Core.Tests.Sim.SimTestData.Real);
        core.Step(9001);
        Assert.Equal(0, FoodSupply.Stored(core));
        Assert.Equal(0, FoodSupply.DailyNeed(core));
        Assert.Equal(0, FoodSupply.CenterLevel(core));
        Assert.Equal(0, FoodSupply.TaxPerDay(core));
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    public void ACenterUnderConstructionPaysNoTax()
    {
        Simulation sim = NewGame(Quiet);
        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        EntityId center = Place(sim, "campfire", x, y, give: false);
        Assert.Equal(BuildingState.Constructing, BuildingOf(sim, center).State);
        Assert.Equal(0, FoodSupply.CenterLevel(sim));
    }
}
