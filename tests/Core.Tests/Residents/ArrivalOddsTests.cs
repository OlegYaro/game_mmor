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
/// The newcomer formula (FR-NPC-01, gdd-issues E2 recalculated): every term with the real numbers (25 per free place, at
/// most 2; 25 for 3 days of food for everyone including the newcomer; 20 without raids; fame / 5; era 0/10/20/30;
/// chance = points × 10 ‰, at most 800 ‰; food counts only in the storages, not in the hero's backpack), and the cases
/// where the chance is 0.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ArrivalOddsTests
{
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
        Assert.Equal(0, core.ChancePermille);
        Assert.False(core.HasCenter);
        Assert.Equal(0, core.FreePlaces);

        Simulation sim = NewResidentGame();
        ArrivalOdds noCenter = Arrivals.ComputeOdds(sim);
        Assert.False(noCenter.HasCenter);
        Assert.Equal(20, noCenter.Points); // only the raid-free points
        Assert.Equal(0, noCenter.ChancePermille);

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        Place(sim, "campfire", x, y, give: false);
        Assert.False(Arrivals.ComputeOdds(sim).HasCenter); // still under construction
        Assert.Equal(0, Arrivals.ComputeOdds(sim).ChancePermille);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void WithoutFreePlacesTheChanceIsZero()
    {
        Simulation sim = NewResidentGame();
        Build(sim, "campfire");

        ArrivalOdds odds = Arrivals.ComputeOdds(sim);

        Assert.True(odds.HasCenter);
        Assert.Equal(0, odds.FreePlaces);
        Assert.Equal(0, odds.SlotPoints);
        Assert.Equal(20, odds.Points);
        Assert.Equal(0, odds.ChancePermille);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void EveryTermAddsUpAndTheCapHolds()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 1);
        EntityId storage = Build(sim, "storage");

        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal(new ArrivalOdds(true, 0, 2, 50, 0, 12, 0, 20, 0, 0, 700, NeedPerDay: 4), odds);
        Assert.Equal(70, odds.Points);

        // Food in the hero's backpack is the hero's own: residents eat from the storages only.
        Give(sim, "berries", 50);
        Assert.Equal((0L, 0), (Arrivals.ComputeOdds(sim).Food, Arrivals.ComputeOdds(sim).FoodPoints));

        // Food for 3 days for one newcomer: 12 berries (food value 1, 4 a day) in the storage. One short gives no food points.
        StoreFood(sim, storage, 11);
        Assert.Equal(0, Arrivals.ComputeOdds(sim).FoodPoints);
        StoreFood(sim, storage, 1);
        ArrivalOdds fed = Arrivals.ComputeOdds(sim);
        Assert.Equal((12L, 12L, 25), (fed.Food, fed.FoodNeeded, fed.FoodPoints));
        Assert.Equal(95, fed.Points);
        Assert.Equal(800, fed.ChancePermille); // 950 capped at arrivalChanceCapPermille

        // Fame: the chief has none yet, so the divided term is 0; wave 5a: fame / arrivalFamePointsDivisor points once it has.
        Assert.Equal(0, Core.Heroes.ChiefRules.Fame(sim));
        Assert.Equal(0, fed.FamePoints);
        sim.World!.Chief.Fame = 2 * sim.Content.Economy.ArrivalFamePointsDivisor;
        Assert.Equal(2, Arrivals.ComputeOdds(sim).FamePoints);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void AtMostTwoFreePlacesCountAndResidentsTakePlacesAndFood()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 2);
        Assert.Equal((4, 50), (Arrivals.ComputeOdds(sim).FreePlaces, Arrivals.ComputeOdds(sim).SlotPoints));

        Spawn(sim);
        Spawn(sim);
        Spawn(sim);
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);

        Assert.Equal((3, 1, 25), (odds.Population, odds.FreePlaces, odds.SlotPoints));
        Assert.Equal(48, odds.FoodNeeded); // (3 residents + the newcomer) × 4 a day × 3 days
        Assert.Equal(450, odds.ChancePermille);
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
        Assert.Equal(0, Arrivals.ComputeOdds(sim).FreePlaces);
        Assert.Equal(0, Arrivals.ComputeOdds(sim).ChancePermille);

        // A second house: two places, one goes to the homeless resident on the next tick, one is left.
        EntityId house = Build(sim, "house");
        Assert.Equal(house, ResidentOf(sim, homeless).Home);
        Assert.Equal(1, Arrivals.ComputeOdds(sim).FreePlaces);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-BUILD-13")]
    public void TheEraAddsItsPoints()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 3);
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim);
        }

        // A campfire caps the era at the camp (no era points); the village needs the town hall (FR-TECH-03).
        Assert.Equal(("camp", 0), (Core.Buildings.Construction.CurrentEra(sim).Id, Arrivals.ComputeOdds(sim).EraPoints));
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);

        Assert.Equal("village", Core.Buildings.Construction.CurrentEra(sim).Id);
        Assert.Equal(10, odds.EraPoints);
        Assert.Equal((2, 50), (odds.FreePlaces, odds.SlotPoints));

        // Wave 3 (AL9): from four residents on a newcomer needs the harvest to feed everyone with it: no field, nobody comes.
        Assert.Equal((ArrivalGate.NoHarvest, 0L, 0), (odds.Gate, odds.Harvest, odds.ChancePermille));

        // A field and a farmer: 4 vegetables every 1500 ticks are 24 a day, enough for five (4 each).
        Build(sim, "field");
        Spawn(sim, "farmer");
        odds = Arrivals.ComputeOdds(sim);
        Assert.Equal((ArrivalGate.Harvest, 24L, 24L), (odds.Gate, odds.Harvest, odds.NeedPerDay));
        Assert.Equal(800, odds.ChancePermille); // 25 + 25 + 20 + 10 = 80 points
    }

    /// <summary>
    /// Wave 3 (AL9, К15): past the camp the harvest decides: a short harvest closes the door whatever the stock; soldiers eat
    /// twice.
    /// </summary>
    /// <summary>
    /// Wave 5a (К9, SIM-015, MOT-004: the era is a gate): at its era's cap (the camp: 4) nobody comes, whatever the houses and the
    /// food, until the center of the next era stands; the gate names why.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-BUILD-13")]
    public void AtItsErasCapTheSettlementWaitsForTheNextCenter()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 3);
        for (int i = 0; i < 3; i++)
        {
            Spawn(sim);
        }

        Assert.Equal(4, Core.Buildings.Construction.PopulationLimit(sim));
        Assert.NotEqual(ArrivalGate.EraCap, Arrivals.ComputeOdds(sim).Gate);
        Spawn(sim);
        ArrivalOdds capped = Arrivals.ComputeOdds(sim);
        Assert.Equal((ArrivalGate.EraCap, 0), (capped.Gate, capped.ChancePermille));

        ReachVillage(sim);
        Assert.Equal(30, Core.Buildings.Construction.PopulationLimit(sim));
        Assert.NotEqual(ArrivalGate.EraCap, Arrivals.ComputeOdds(sim).Gate);
    }

    private static void ReachVillage(Simulation sim)
    {
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void PastTheCampTheHarvestDecidesNotTheStock()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 3);
        ReachVillage(sim); // wave 5a: a camp holds at most its era's cap
        EntityId storage = Build(sim, "storage");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            Spawn(sim);
        }

        Spawn(sim, "farmer");

        // Five with the newcomer eat 20 a day; the farmer's 24 feed them. A guard eats 4 more: 24 + 4 = 28 > 24, nobody comes.
        Assert.Equal(ArrivalGate.Harvest, Arrivals.ComputeOdds(sim).Gate);
        Spawn(sim, "guard");
        ArrivalOdds soldier = Arrivals.ComputeOdds(sim);
        Assert.Equal((ArrivalGate.NoHarvest, 28L, 0), (soldier.Gate, soldier.NeedPerDay, soldier.ChancePermille));

        // Food in the storage does not open the door while the fields grow.
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", 100);
        Assert.Equal((ArrivalGate.NoHarvest, 0), (Arrivals.ComputeOdds(sim).Gate, Arrivals.ComputeOdds(sim).ChancePermille));
    }

    /// <summary>
    /// Wave 3 (К15): in a season without harvest the stock must last everyone with the newcomer to the season's end; without
    /// firewood in the storages the houses are cold and nobody comes.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void InWinterTheStockToSpringAndTheFirewoodDecide()
    {
        Simulation sim = NewResidentGame(SimTestData.WinterFirst);
        Settle(sim, houses: 3);
        ReachVillage(sim);
        EntityId storage = Build(sim, "storage");
        Build(sim, "field");
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim);
        }

        Assert.True(Core.Economy.Seasons.IsWinter(sim));
        int daysLeft = Core.Economy.Seasons.DaysLeft(sim);

        // No firewood: cold, whatever the food.
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", 100);
        Assert.True(Core.Economy.Seasons.IsCold(sim));
        Assert.Equal((ArrivalGate.Cold, 0), (Arrivals.ComputeOdds(sim).Gate, Arrivals.ComputeOdds(sim).ChancePermille));

        // Firewood: 200 food last five with the newcomer (20 a day) for the rest of the winter.
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "wood", 20);
        sim.Step(); // a new tick: the cold is asked again
        ArrivalOdds winter = Arrivals.ComputeOdds(sim);
        Assert.Equal((ArrivalGate.WinterStock, 0L, 20L * daysLeft), (winter.Gate, winter.Harvest, winter.FoodNeeded));
        Assert.True(winter.ChancePermille > 0);

        // Short of the season's end: nobody comes.
        DefId bread = Core.Tests.Jobs.JobTestWorld.Item(sim, "bread");
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(bread, 100 - (int)((20L * daysLeft) / 2) + 1, out _);
        Assert.Equal((ArrivalGate.WinterShort, 0), (Arrivals.ComputeOdds(sim).Gate, Arrivals.ComputeOdds(sim).ChancePermille));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "NFR-01")]
    public void AtTheResidentLimitNobodyComes()
    {
        ContentCatalog content = WithEconomy(json => json.Replace("\"maxResidents\": 100", "\"maxResidents\": 2", StringComparison.Ordinal));
        Simulation sim = NewResidentGame(content);
        Settle(sim, houses: 2);
        Spawn(sim);
        Assert.Equal(700, Arrivals.ComputeOdds(sim).ChancePermille); // 3 free places count as 2
        Spawn(sim);

        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        Assert.Equal(2, odds.FreePlaces);
        Assert.Equal(0, odds.ChancePermille);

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
        stock = stock.Add(vegetable, 7, 100, out _);
        StoreFood(sim, storage, 5);
        Give(sim, "berries", 30); // the backpack does not count

        Assert.Equal(12, Arrivals.ComputeOdds(sim).Food);
        Assert.Equal(25, Arrivals.ComputeOdds(sim).FoodPoints);

        GiveCost(sim, "storage", 1);
        (int x, int y) = FindSpot(sim, "storage");
        EntityId second = Place(sim, "storage", x, y, give: false);
        Assert.False(sim.World.Inventories.Has(second));
        Assert.Equal(12, Arrivals.ComputeOdds(sim).Food);
        Assert.Equal(0, Arrivals.ComputeOdds(new Simulation(1, SimTestData.Real)).Food);
    }
}
