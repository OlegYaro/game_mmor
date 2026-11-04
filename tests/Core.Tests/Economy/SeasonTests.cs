using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.War;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The seasons (wave 3, V3 = A, К15, CON-012; <see cref="Seasons"/>): a year of 28 days with a winter of 7 that comes twice in
/// the first 60 days; in winter the houses burn firewood, cold houses slow the work, vegetables and berries spoil while bread
/// keeps, the fields give nothing, no berries, the orcs stay in their camps, the ways across the map are slower.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SeasonTests
{
    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void TheYearHasFourWeekLongSeasonsAndTheWinterComesTwiceInSixtyDays()
    {
        Simulation sim = new(1, SimTestData.Real);
        Assert.Equal(28, sim.Calendar.DaysPerYear);
        long[] winterDays = [.. Enumerable.Range(0, 60).Where(d => Seasons.OfDay(sim, d).Winter).Select(d => (long)d)];
        Assert.Equal([21, 22, 23, 24, 25, 26, 27, 49, 50, 51, 52, 53, 54, 55], winterDays);
        Assert.Equal(21, Seasons.DaysUntilWinter(sim));
        Assert.Equal(7, Seasons.DaysLeft(sim));
        Assert.Equal(3, Seasons.SeasonIndexOf(sim, 22));
        Assert.True(Seasons.OfDay(sim, 3).FieldsGrow);
        Assert.False(Seasons.OfDay(sim, 21).FieldsGrow);
        Assert.Equal(1000, Seasons.OfDay(sim, 0).TravelPermille);
        Assert.Equal(700, Seasons.OfDay(sim, 50).TravelPermille);
        Assert.False(Seasons.RaidsAllowed(sim, sim.Calendar.FirstTickOf(22, 5)));
        Assert.True(Seasons.RaidsAllowed(sim, sim.Calendar.FirstTickOf(28, 0)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void InWinterTheHousesBurnFirewoodAndColdHousesSlowTheWork()
    {
        (Simulation sim, EntityId storage) = NewSettlement(SimTestData.WinterFirst);
        Assert.True(Seasons.IsWinter(sim));
        EntityId[] residents = [SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith"), SpawnIdle(sim, "blacksmith")];
        Fill(sim, storage, "bread", 50);
        Fill(sim, storage, "wood", 10 - Stored(sim, storage, "wood"));
        Assert.Equal(2, Seasons.FirewoodPerDay(sim)); // 3 × 500 ‰ = 1.5, rounded up
        Assert.False(Seasons.IsCold(sim));

        StepToDay(sim, 1);
        Assert.Equal(8, Stored(sim, storage, "wood"));
        EconomyEvent burnt = sim.World!.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Firewood);
        Assert.Equal(("wood", 2, 0), (burnt.Item, burnt.Amount, burnt.Lost));
        Resident one = sim.World.Residents.Get(residents[0]);
        int warm = JobBoard.SkillSpeedPermille(sim, one, -1);

        // The last logs go: the next morning burns what there is and the houses are cold until wood comes.
        DefId wood = Item(sim, "wood");
        ref Inventory stock = ref sim.World.Inventories.Get(storage);
        stock = stock.Remove(wood, 7, out _);
        StepToDay(sim, 2);
        burnt = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.Firewood);
        Assert.Equal((1, 1), (burnt.Amount, burnt.Lost));
        Assert.True(Seasons.IsCold(sim));
        Assert.Equal(warm * 700 / 1000, JobBoard.SkillSpeedPermille(sim, sim.World.Residents.Get(residents[0]), -1));

        Fill(sim, storage, "wood", 5);
        sim.Step();
        Assert.False(Seasons.IsCold(sim));
        Assert.Equal(warm, JobBoard.SkillSpeedPermille(sim, sim.World.Residents.Get(residents[0]), -1));

        // Spring: no firewood is burnt.
        StepToDay(sim, 7);
        Assert.False(Seasons.IsWinter(sim));
        int before = Stored(sim, storage, "wood");
        StepToDay(sim, 8);
        Assert.Equal(before, Stored(sim, storage, "wood"));
        Assert.Contains(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.SeasonBegan && e.Item == "spring" && e.DaysLeft == 7);
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void InWinterVegetablesAndBerriesSpoilAndBreadKeeps()
    {
        (Simulation sim, EntityId storage) = NewSettlement(SimTestData.WinterFirst);
        int berries = Stored(sim, storage, "berries");
        Fill(sim, storage, "vegetable", 100);
        Fill(sim, storage, "berries", 50 - berries);
        Fill(sim, storage, "bread", 40);

        StepToDay(sim, 1); // nobody eats: only the spoilage
        Assert.Equal(97, Stored(sim, storage, "vegetable")); // 30 ‰ of 100
        Assert.Equal(48, Stored(sim, storage, "berries")); // 30 ‰ of 50 = 1.5, rounded up
        Assert.Equal(40, Stored(sim, storage, "bread"));
        Assert.Contains(sim.World!.EconomyEvents, e => e.Kind == EconomyEventKind.Spoiled && e.Item == "vegetable" && e.Amount == 3);

        StepToDay(sim, 8); // spring: nothing spoils
        int vegetables = Stored(sim, storage, "vegetable");
        StepToDay(sim, 9);
        Assert.Equal(vegetables, Stored(sim, storage, "vegetable"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-NPC-06")]
    public void InWinterTheFieldsGiveNothingAndNobodyPicksBerries()
    {
        (Simulation sim, EntityId storage) = NewSettlement(SimTestData.WinterFirst);
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "field");
        EntityId farmer = Spawn(sim, "farmer");
        EntityId laborer = Spawn(sim, "builder");
        Fill(sim, storage, "wood", 50);
        Fill(sim, storage, "bread", 60); // nobody leaves hungry before the spring
        Assert.Equal(0, FoodSupply.HarvestPerDay(sim));
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Farm, JobOf(sim, farmer).Kind);
            Assert.NotEqual(JobKind.Forage, JobOf(sim, farmer).Kind);
            Assert.NotEqual(JobKind.Forage, JobOf(sim, laborer).Kind);
        }

        // The hero finds no berries either: the order is refused.
        GameWorld world = sim.World!;
        (int bx, int by) = Core.Tests.Buildings.BuildingTestWorld.FindTile(sim, (x, y) => world.Tiles.GetEffectiveResource(x, y) == Core.WorldGen.ResourceKind.BerryBush);
        sim.Enqueue(new GatherCommand(bx, by));
        sim.Step();
        Assert.Equal(HeroOrderResult.NoResource, world.Heroes.Get(world.HeroEntity).LastOrder);

        // Spring: the farmer farms (24 a day at base speed).
        StepToDay(sim, 7);
        Assert.Equal(24, FoodSupply.HarvestPerDay(sim));
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm, 5000);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void InWinterTheOrcsGatherNoAngerAndTheForecastWaitsForSpring()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3, content: SimTestData.WinterFirstNoFirstRaidFloor);
        RaidTestWorld.EndGrace(sim);
        Assert.True(Seasons.IsWinter(sim));
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(2, 0) + 1);
        FactionState orcs = sim.World!.Factions.States.Single(s => s.Faction == RaidTestWorld.Orc);
        Assert.Equal(0, orcs.Anger);
        Assert.Equal(FactionTable.NoThreshold, orcs.CycleThreshold);
        RaidForecast forecast = RaidForecast.Of(sim);
        Assert.True(forecast.ArrivalTick >= sim.Calendar.FirstTickOf(7, 0), $"forecast {forecast.ArrivalTick}");

        // Spring (day 7): the anger grows again.
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(7, 2) + 1);
        Assert.True(sim.World.Factions.States.Single(s => s.Faction == RaidTestWorld.Orc).Anger > 0);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void AJourneyAcrossTheMapTakesLongerInWinter()
    {
        (Simulation winter, _) = NewSettlement(SimTestData.WinterFirst);
        (Simulation spring, _) = NewSettlement(SimTestData.Real);
        long w = RaidPartyTicks(winter);
        long s = RaidPartyTicks(spring);
        Assert.True(s > 0);
        Assert.Equal(s * 1000 / 700, w);

        static long RaidPartyTicks(Simulation sim)
        {
            int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
            return RaidParty.TravelTicks(sim, sim.World!, camp, (sim.World!.Size * 2) + 2);
        }
    }
}
