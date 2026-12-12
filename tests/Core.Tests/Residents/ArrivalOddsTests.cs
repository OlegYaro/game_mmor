using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Residents;

/// <summary>
/// The newcomers' three reasons (FR-NPC-01; step 2, wave 2.3a) with the real numbers: a free place in a house below the era's limit,
/// food (the stock in the storages plus 3 days of harvest feeds the residents for 3 days, 4 a resident a day, soldiers 4 more), quiet
/// (no raid for a day); while all three hold the morning roll has 850 ‰ and brings 2 below 20 residents, one later, at most the room
/// and as many as the food feeds too (one at least).
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ArrivalOddsTests
{
    // The morning chance of the data (step 2, wave 2.3a, [предложение] P-261).
    private const int Chance = 850;

    // Wave 1a (ONB-003): the top bar names the next roll: 06:00 today while it is ahead, else 06:00 tomorrow.
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheNextRollIsTheArrivalHourOfTodayWhileItIsAheadElseTomorrows()
    {
        Simulation sim = NewResidentGame();
        long today = ArrivalTick(sim, 0);
        Assert.Equal(today, Arrivals.NextArrivalTick(sim));

        StepTo(sim, today);
        Assert.Equal(ArrivalTick(sim, 1), Arrivals.NextArrivalTick(sim));
        StepTo(sim, ArrivalTick(sim, 1) - 1);
        Assert.Equal(ArrivalTick(sim, 1), Arrivals.NextArrivalTick(sim));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void WithoutAWorldOrABuiltCenterNobodyComes()
    {
        ArrivalOdds core = Arrivals.ComputeOdds(new Simulation(1, SimTestData.Real));
        Assert.Equal((false, 0, 0, 0), (core.HasCenter, core.FreePlaces, core.People, core.ChancePermille));

        Simulation sim = NewResidentGame();
        ArrivalOdds noCenter = Arrivals.ComputeOdds(sim);
        Assert.False(noCenter.HasCenter);
        Assert.True(noCenter.Quiet);
        Assert.Equal((0, 0), (noCenter.People, noCenter.ChancePermille));

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        Place(sim, "campfire", x, y, give: false);
        Assert.False(Arrivals.ComputeOdds(sim).HasCenter); // still under construction
        Assert.Equal(0, Arrivals.ComputeOdds(sim).ChancePermille);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void WithoutAFreePlaceNobodyComes()
    {
        Simulation sim = NewResidentGame();
        Build(sim, "campfire");

        ArrivalOdds odds = Arrivals.ComputeOdds(sim);

        Assert.True(odds.HasCenter);
        Assert.Equal((0, 0), (odds.FreePlaces, odds.Room));
        Assert.Equal((0, 0), (odds.People, odds.ChancePermille));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void AllThreeReasonsBringAGroupWithTheMorningChance()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 2);
        EntityId storage = Build(sim, "storage");

        // An empty camp eats nothing: its first wanderer comes without a stock, one alone (the food feeds no newcomer).
        ArrivalOdds empty = Arrivals.ComputeOdds(sim);
        Assert.Equal(new ArrivalOdds(true, 0, 4, 4, 4, 0, 0, 0, 0, true, 0, true, 2, 0, 0, 1, Chance), empty);

        // One resident eats 12 in 3 days: without a stock nobody comes. Food in the hero's backpack is the hero's own.
        Spawn(sim);
        Give(sim, "berries", 50);
        ArrivalOdds hungry = Arrivals.ComputeOdds(sim);
        Assert.Equal((0L, 12L, false, 0, 0), (hungry.Food, hungry.FoodNeeded, hungry.Fed, hungry.People, hungry.ChancePermille));

        // 12 berries (food value 1) feed the resident: one comes; 24 feed one newcomer too, 36 both of the group.
        StoreFood(sim, storage, 11);
        Assert.False(Arrivals.ComputeOdds(sim).Fed);
        StoreFood(sim, storage, 1);
        ArrivalOdds fed = Arrivals.ComputeOdds(sim);
        Assert.Equal((12L, true, 0, 1, Chance + fed.ProsperityChancePermille), (fed.FoodHave, fed.Fed, fed.Feeds, fed.People, fed.ChancePermille)); // step 3a: prosperity's share
        StoreFood(sim, storage, 12);
        Assert.Equal((1, 1), (Arrivals.ComputeOdds(sim).Feeds, Arrivals.ComputeOdds(sim).People));
        StoreFood(sim, storage, 12);
        ArrivalOdds both = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 2, 2), (both.Wanted, both.Feeds, both.People));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void FromTheGroupsLimitOnTheyComeOneAtATime()
    {
        ContentCatalog content = WithEconomy(json => Groups(json)
            .Replace("\"arrivalGroupBelowResidents\": 20", "\"arrivalGroupBelowResidents\": 2", StringComparison.Ordinal));
        Simulation sim = NewResidentGame(content);
        Settle(sim, houses: 2);
        Spawn(sim);
        Assert.Equal((2, 2), (Arrivals.ComputeOdds(sim).Group, Arrivals.ComputeOdds(sim).People));

        Spawn(sim);
        ArrivalOdds grown = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 1, 1), (grown.Room, grown.Group, grown.People));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-BUILD-13")]
    public void TheRoomIsTheFreePlacesBelowTheErasLimit()
    {
        Simulation sim = NewResidentGame(CertainGroups());
        Settle(sim, houses: 3);
        for (int i = 0; i < 3; i++)
        {
            Spawn(sim);
        }

        // Three free places, but a camp holds four residents (wave 5a, К9): room for one.
        ArrivalOdds camp = Arrivals.ComputeOdds(sim);
        Assert.Equal((4, 3, 1, 1), (camp.Limit, camp.FreePlaces, camp.Room, camp.People));
        Spawn(sim);
        ArrivalOdds full = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 0, 0), (full.FreePlaces, full.Room, full.ChancePermille));

        // The village's center lifts the ceiling: the houses decide again.
        ReachVillage(sim);
        ArrivalOdds village = Arrivals.ComputeOdds(sim);
        Assert.Equal((30, 2, 2), (village.Limit, village.Room, village.People));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void HomelessResidentsUseUpFreePlaces()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 1);
        Spawn(sim);
        Spawn(sim);
        EntityId homeless = Spawn(sim);

        Assert.Equal(EntityId.None, ResidentOf(sim, homeless).Home);
        Assert.Equal(1, Housing.CountHomeless(sim.World!));
        Assert.Equal(0, Housing.TotalFreePlaces(sim));
        Assert.Equal((0, 0), (Arrivals.ComputeOdds(sim).FreePlaces, Arrivals.ComputeOdds(sim).ChancePermille));

        // A second house: two places, one goes to the homeless resident on the next tick, one is left.
        EntityId house = Build(sim, "house");
        Assert.Equal(house, ResidentOf(sim, homeless).Home);
        Assert.Equal(1, Arrivals.ComputeOdds(sim).FreePlaces);
    }

    /// <summary>
    /// The food reason counts the harvest of the coming days with the stock (one rule instead of the stock in the camp and the
    /// harvest gate past it): a farmer's field feeds the residents and two newcomers without a stock; soldiers eat more, and a
    /// stock opens the door again.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheStockAndTheHarvestOfTheFoodDaysFeedTheNewcomers()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 4);
        ReachVillage(sim);
        EntityId storage = Build(sim, "storage");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            Spawn(sim);
        }

        Spawn(sim, "farmer");

        // 4 vegetables every 1500 ticks are 24 a day: 72 in 3 days feed the four (48) and two newcomers (6 × 4 × 3 = 72).
        ArrivalOdds harvest = Arrivals.ComputeOdds(sim);
        Assert.Equal((0L, 24L, 72L, 48L), (harvest.Food, harvest.Harvest, harvest.FoodHave, harvest.FoodNeeded));
        Assert.Equal((true, 2, 2), (harvest.Fed, harvest.Feeds, harvest.People));

        // Two guards eat 4 more each: six residents need (6 × 4 + 8) × 3 = 96 > 72, nobody comes.
        Spawn(sim, "guard");
        Spawn(sim, "guard");
        ArrivalOdds soldiers = Arrivals.ComputeOdds(sim);
        Assert.Equal((96L, false, 0, 0), (soldiers.FoodNeeded, soldiers.Fed, soldiers.People, soldiers.ChancePermille));

        // Bread in the storage counts too: the stock opens the door again (no harvest gate any more).
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", 100);
        ArrivalOdds stocked = Arrivals.ComputeOdds(sim);
        Assert.Equal((true, 2), (stocked.Fed, stocked.People));
    }

    /// <summary>
    /// Step 2, wave 2.3a: no hidden gates. In a winter without firewood the houses are cold (slower work), but the wanderers still
    /// come while a place, the stock and quiet are there; the fields give no harvest then.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheColdIsNoGateAndInWinterOnlyTheStockFeeds()
    {
        Simulation sim = NewResidentGame(SimTestData.WinterFirst);
        Settle(sim, houses: 3);
        ReachVillage(sim);
        EntityId storage = Build(sim, "storage");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            Spawn(sim);
        }

        Spawn(sim, "farmer");
        Assert.True(Core.Economy.Seasons.IsWinter(sim));
        Assert.Equal(0, Arrivals.ComputeOdds(sim).Harvest);
        Assert.False(Arrivals.ComputeOdds(sim).Fed);

        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", 100);
        Assert.True(Core.Economy.Seasons.IsCold(sim));
        ArrivalOdds winter = Arrivals.ComputeOdds(sim);
        Assert.Equal((true, 2, Chance + winter.ProsperityChancePermille), (winter.Fed, winter.People, winter.ChancePermille)); // step 3a: prosperity's share
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheDecreesAndTalentsCallMorePeopleUpToTheRoom()
    {
        Simulation sim = NewResidentGame(CertainGroups());
        Settle(sim, houses: 2);
        sim.World!.Treasury = 100;
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Step();

        ArrivalOdds called = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 1, 0, 3), (called.Group, called.EdictPeople, called.TalentPeople, called.Wanted));
        Assert.Equal(3, called.People);

        Spawn(sim);
        Spawn(sim);
        Assert.Equal((2, 2), (Arrivals.ComputeOdds(sim).Room, Arrivals.ComputeOdds(sim).People)); // the room caps the call
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheCallOfWanderersBringsItsManOnlyEveryFewMornings()
    {
        // Step 4 wave 4.1 (AX29 (а), P-325): «Призыв странников» calls one wanderer every arrivalEveryDays mornings, not one a day.
        Simulation sim = NewResidentGame(CertainGroups());
        int every = sim.Content.Chief.EdictOf("call_wanderers")!.ArrivalEveryDays;
        Assert.InRange(every, 2, 3);
        Settle(sim, houses: 2);
        sim.World!.Treasury = 1000;
        sim.Enqueue(new SetEdictCommand("call_wanderers", true));
        sim.Step();

        var seen = new List<(long Day, int Edict, int Resting)>();
        for (int i = 0; i < every * 2; i++)
        {
            seen.Add((sim.Now.Day, Arrivals.ComputeOdds(sim).EdictPeople, Core.Heroes.ChiefRules.RestingEdictArrivals(sim)));
            sim.Step((int)sim.Calendar.TicksPerDay);
        }

        Assert.True(Core.Heroes.EdictRules.IsOn(sim, "call_wanderers"));
        Assert.All(seen, s => Assert.Equal(s.Day % every == 0 ? (1, 0) : (0, 1), (s.Edict, s.Resting)));
        Assert.Equal(2, seen.Count(s => s.Edict == 1));
        Assert.Equal(0, Core.Heroes.ChiefRules.RestingEdictArrivals(new Simulation(1, SimTestData.Real)));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "NFR-01")]
    public void AtTheResidentLimitNobodyComes()
    {
        ContentCatalog content = WithEconomy(json => Groups(json).Replace("\"maxResidents\": 100", "\"maxResidents\": 2", StringComparison.Ordinal));
        Simulation sim = NewResidentGame(content);
        Settle(sim, houses: 2);
        Spawn(sim);
        ArrivalOdds last = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 3, 1, 1), (last.Limit, last.FreePlaces, last.Room, last.People)); // room for one more
        Spawn(sim);

        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal((2, 0, 0), (odds.FreePlaces, odds.Room, odds.ChancePermille));

        sim.Enqueue(new SpawnResidentCommand());
        sim.Step();
        Assert.Equal(2, sim.World!.Residents.Count); // the console spawn respects the limit too
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-ECO-01")]
    public void FoodInBuiltStoragesCountsButNotInOnesUnderConstructionOrTheBackpack()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 1);
        EntityId storage = Build(sim, "storage");
        sim.Step();
        Assert.True(sim.Content.TryGetId("vegetable", out DefId vegetable));
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.AddPile(vegetable, 7);
        StoreFood(sim, storage, 5);
        Give(sim, "berries", 30); // the backpack does not count

        Assert.Equal((12L, true), (Arrivals.ComputeOdds(sim).Food, Arrivals.ComputeOdds(sim).Fed));

        GiveCost(sim, "storage", 1);
        (int x, int y) = FindSpot(sim, "storage");
        EntityId second = Place(sim, "storage", x, y, give: false);
        Assert.False(sim.World.Inventories.Has(second));
        Assert.Equal(12, Arrivals.ComputeOdds(sim).Food);
        Assert.Equal(0, Arrivals.ComputeOdds(new Simulation(1, SimTestData.Real)).Food);
    }

    // The real data with every morning certain and food not asked, the young settlement's group as in the data.
    private static ContentCatalog CertainGroups() => WithEconomy(Groups);

    private static void ReachVillage(Simulation sim)
    {
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
    }
}
