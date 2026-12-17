using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Core.Tiles;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 3a, wave 3а.3 (A1-09 «Достаток», P-222/Р4): the town's prosperity, worked out from the state (never saved) — each part on a
/// settlement built for it, the total as the sum of the parts, never above 1000, never lower when the town gets better; the town hall II
/// and III ask for it; the newcomers' morning gets its small share.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ProsperityTests
{
    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AnEmptyCampHasNoProsperityAndTheTotalIsTheSumOfTheParts()
    {
        Simulation sim = NewResidentGame(Quiet);
        Settle(sim, houses: 1);
        ProsperityScore empty = Prosperity.Compute(sim);
        Assert.Equal(0, empty.Total);
        Assert.Equal(sim.Content.Prosperity.Parts.Select(p => Prosperity.PartOf(p.Kind)), empty.Terms.Select(t => t.Part));
        Assert.Equal(sim.Content.Prosperity.Parts.Select(p => p.Weight), empty.Terms.Select(t => t.Max));

        Spawn(sim);
        sim.Step(5);
        ProsperityScore one = Prosperity.Compute(sim);
        Assert.Equal(one.Terms.Sum(t => t.Points), one.Total);
        Assert.Equal(Weight(sim, ProsperityPart.Housing), one.Of(ProsperityPart.Housing)!.Value.Points); // the one resident lives in the house
        Assert.Equal(0, one.Of(ProsperityPart.Food)!.Value.Points); // nothing in store
        Assert.Equal(0, one.Of(ProsperityPart.Services)!.Value.Points);
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void FoodHousingAndVarietyCountAsTheDataSays()
    {
        (Simulation sim, EntityId storage) = Village(houses: 1, residents: 4);
        long need = FoodSupply.DailyNeed(sim);
        int full = Full(sim, ProsperityPart.Food);

        // Food: weight × min(days, full) / full.
        Jobs.JobTestWorld.Fill(sim, storage, "berries", (int)(need * 2));
        Assert.Equal(Weight(sim, ProsperityPart.Food) * 2 / full, Prosperity.Compute(sim).Of(ProsperityPart.Food)!.Value.Points);
        Jobs.JobTestWorld.Fill(sim, storage, "berries", (int)(need * 20));
        Assert.Equal(Weight(sim, ProsperityPart.Food), Prosperity.Compute(sim).Of(ProsperityPart.Food)!.Value.Points);

        // Variety: one kind with enough of it, then three.
        int kinds = Full(sim, ProsperityPart.Variety);
        Assert.Equal(Weight(sim, ProsperityPart.Variety) / kinds, Prosperity.Compute(sim).Of(ProsperityPart.Variety)!.Value.Points);
        Jobs.JobTestWorld.Fill(sim, storage, "vegetable", sim.Content.Prosperity.VarietyMinUnits - 1);
        Assert.Equal(Weight(sim, ProsperityPart.Variety) / kinds, Prosperity.Compute(sim).Of(ProsperityPart.Variety)!.Value.Points); // too few
        Jobs.JobTestWorld.Fill(sim, storage, "vegetable", 1);
        Jobs.JobTestWorld.Fill(sim, storage, "bread", sim.Content.Prosperity.VarietyMinUnits);
        Assert.Equal(Weight(sim, ProsperityPart.Variety), Prosperity.Compute(sim).Of(ProsperityPart.Variety)!.Value.Points);

        // Housing: four residents in a house of fewer places — the share under a roof.
        int housed = sim.World!.Residents.Values.ToArray().Count(r => r.Home != EntityId.None);
        int residents = sim.World.Residents.Count;
        Assert.True(housed < residents);
        Assert.Equal((long)Weight(sim, ProsperityPart.Housing) * housed / residents, Prosperity.Compute(sim).Of(ProsperityPart.Housing)!.Value.Points);
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AWellGivesTheHousesInItsReachServiceAndDecorAndARoadByTheDoorCounts()
    {
        (Simulation sim, _) = Village(houses: 2, residents: 2);
        ProsperityScore before = Prosperity.Compute(sim);
        Assert.Equal(0, before.Of(ProsperityPart.Services)!.Value.Points);

        Build(sim, "well");
        AmenityDef well = sim.Content.Get<BuildingDef>(Id(sim, "well")).Levels[0].Amenity!;
        ProsperityScore after = Prosperity.Compute(sim);
        Assert.Equal((long)Weight(sim, ProsperityPart.Services) * well.Service / Full(sim, ProsperityPart.Services), after.Of(ProsperityPart.Services)!.Value.Points);
        Assert.Equal((long)Weight(sim, ProsperityPart.Decor) * well.Decor / Full(sim, ProsperityPart.Decor), after.Of(ProsperityPart.Decor)!.Value.Points);
        Assert.True(after.Total > before.Total);

        // A trail by the door of every house: the trail's share of the roads part; a road: the whole part.
        GameWorld world = sim.World!;
        var doors = new List<(int X, int Y)>();
        foreach (Building house in world.Buildings.Values.ToArray().Where(b => Housing.CapacityOf(sim.Content, b) > 0))
        {
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, house), house.Rotation);
            (int X, int Y) door = Ring(house.X, house.Y, w, h).First(t => BuiltRoads.Plan(sim, t.X, t.Y, t.X, t.Y, false, RoadClass.Trail, false).Laid == 1);
            doors.Add(door);
            Assert.Equal(BuildResult.Ok, Order(sim, new BuildRoadCommand(door.X, door.Y, door.X, door.Y, RoadClass.Trail)).Result);
        }

        Assert.Equal((long)Weight(sim, ProsperityPart.Roads) * sim.Content.Prosperity.TrailPermille / 1000, Prosperity.Compute(sim).Of(ProsperityPart.Roads)!.Value.Points);
        foreach ((int x, int y) in doors)
        {
            Give(sim, "stone", 2);
            Assert.Equal(BuildResult.Ok, Order(sim, new BuildRoadCommand(x, y, x, y, RoadClass.Road)).Result);
        }

        ProsperityScore roads = Prosperity.Compute(sim);
        Assert.Equal(Weight(sim, ProsperityPart.Roads), roads.Of(ProsperityPart.Roads)!.Value.Points);
        Assert.Equal((long)Weight(sim, ProsperityPart.Decor) * (well.Decor + RoadDecor(sim, RoadClass.Road)) / Full(sim, ProsperityPart.Decor),
            roads.Of(ProsperityPart.Decor)!.Value.Points); // a road by the door adds its decor to the well's
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void ProsperityNeverFallsWhenTheTownGetsBetterAndNeverPassesOneThousand()
    {
        (Simulation sim, EntityId storage) = Village(houses: 2, residents: 3);
        var totals = new List<int> { Prosperity.Of(sim) };
        Jobs.JobTestWorld.Fill(sim, storage, "berries", 200);
        totals.Add(Prosperity.Of(sim));
        Jobs.JobTestWorld.Fill(sim, storage, "vegetable", 50);
        totals.Add(Prosperity.Of(sim));
        Build(sim, "well");
        totals.Add(Prosperity.Of(sim));
        Build(sim, "tavern");
        totals.Add(Prosperity.Of(sim));
        Build(sim, "market");
        totals.Add(Prosperity.Of(sim));
        Build(sim, "well");
        totals.Add(Prosperity.Of(sim));

        for (int i = 1; i < totals.Count; i++)
        {
            Assert.True(totals[i] >= totals[i - 1], $"step {i}: {string.Join(", ", totals)}");
        }

        Assert.True(totals[^1] > totals[0]);
        Assert.InRange(totals[^1], 0, Prosperity.Max);
        int weights = sim.Content.Prosperity.Parts.Sum(p => p.Weight);
        Assert.InRange(weights, 0, Prosperity.Max);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    [Trait("Req", "FR-ECO-03")]
    public void TheTownHallTwoAsksForProsperityOnceItsResidentsAreThere()
    {
        BuildingLevelDef second = SimTestData_Real.Get<BuildingDef>(Id(SimTestData_Real, "town_hall")).Levels[1];
        BuildingLevelDef third = SimTestData_Real.Get<BuildingDef>(Id(SimTestData_Real, "town_hall")).Levels[2];
        Assert.True(Prosperity.RequiredBy(second) > 0);
        Assert.True(Prosperity.RequiredBy(third) > Prosperity.RequiredBy(second));
        Assert.DoesNotContain(second.Requirements, r => r.Kind == Construction.HeroLevelRequirement); // P-222: no fame gate

        (Simulation sim, EntityId storage) = Village(houses: 4, residents: 16);
        Assert.Equal(Construction.ProsperityRequirement, Construction.FirstUnmetRequirement(sim, second)?.Kind);
        LiftForTheTownHall(sim, storage, Prosperity.RequiredBy(second));
        Assert.Null(Construction.FirstUnmetRequirement(sim, second));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void ProsperityAddsItsSmallShareToTheMorningsChance()
    {
        (Simulation sim, EntityId storage) = Village(houses: 3, residents: 2);
        Jobs.JobTestWorld.Fill(sim, storage, "berries", 300);
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        int prosperity = Prosperity.Of(sim);
        Assert.True(prosperity > 0);
        int bonus = sim.Content.Economy.ArrivalProsperityChancePermille * prosperity / Prosperity.Max;
        Assert.Equal((prosperity, bonus), (odds.Prosperity, odds.ProsperityChancePermille));
        Assert.Equal(Math.Min(1000, sim.Content.Economy.ArrivalChancePermille + bonus), odds.ChancePermille);
        Assert.True(sim.Content.Economy.ArrivalProsperityChancePermille < SimTestData_Real.Economy.ArrivalChancePermille / 4); // a small share: the place and the food decide

        // Without a place nobody comes, whatever the prosperity.
        while (Arrivals.ComputeOdds(sim).Room > 0)
        {
            Spawn(sim);
        }

        Assert.Equal(0, Arrivals.ComputeOdds(sim).ChancePermille);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void BadProsperityDataIsRejected()
    {
        Assert.Contains(Load(json => json.Replace("\"weight\": 250", "\"weight\": 950", StringComparison.Ordinal)), e => e.Message.Contains("add up", StringComparison.Ordinal));
        Assert.Contains(Load(json => json.Replace("\"kind\": \"decor\"", "\"kind\": \"food\"", StringComparison.Ordinal)), e => e.Message.Contains("twice", StringComparison.Ordinal));
        Assert.Contains(Load(json => json.Replace("\"well\", \"market\"", "\"well\", \"wood\"", StringComparison.Ordinal)), e => e.Kind == ContentErrorKind.Reference);
        Assert.Contains(LoadBuildings(json => json.Replace("\"count\": 650", "\"count\": 1650", StringComparison.Ordinal)), e => e.Message.Contains("never rises", StringComparison.Ordinal));
    }

    /// <summary>
    /// Lifts the prosperity of a village with its residents and a storage to at least <paramref name="target"/>: houses for everyone, a
    /// week of three kinds of food, a well by the houses.
    /// </summary>
    internal static void LiftForTheTownHall(Simulation sim, EntityId storage, int target)
    {
        GameWorld world = sim.World!;
        while (Housing.CountHomeless(world) > Housing.TotalFreePlaces(sim))
        {
            Build(sim, "house");
        }

        sim.Step(10);
        long need = FoodSupply.DailyNeed(sim);
        Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(need * 4));
        Jobs.JobTestWorld.Fill(sim, storage, "vegetable", (int)need);
        Jobs.JobTestWorld.Fill(sim, storage, "berries", (int)need);
        Build(sim, "well");
        Assert.True(Prosperity.Of(sim) >= target, $"prosperity {Prosperity.Of(sim)} < {target}: {string.Join(' ', Prosperity.Compute(sim).Terms)}");
    }

    private static ContentCatalog SimTestData_Real => Core.Tests.Sim.SimTestData.Real;

    private static ContentCatalog Quiet => Jobs.JobTestWorld.Quiet;

    // A village (the era reached) with a campfire, a storage, `houses` houses and `residents` residents, nothing in store.
    private static (Simulation Sim, EntityId Storage) Village(int houses, int residents)
    {
        Simulation sim = NewResidentGame(Quiet);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Settle(sim, houses);
        EntityId storage = Build(sim, "storage");
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        for (int i = 0; i < residents; i++)
        {
            Spawn(sim);
        }

        sim.Step(10);
        return (sim, storage);
    }

    private static int Weight(Simulation sim, ProsperityPart part) => sim.Content.Prosperity.Parts.Single(p => Prosperity.PartOf(p.Kind) == part).Weight;

    private static int Full(Simulation sim, ProsperityPart part) => sim.Content.Prosperity.Parts.Single(p => Prosperity.PartOf(p.Kind) == part).Full;

    private static int RoadDecor(Simulation sim, RoadClass kind) => BuiltRoads.DefOf(sim.Content, kind)?.Decor ?? 0;

    // The ring of tiles right around a footprint, row by row.
    private static IEnumerable<(int X, int Y)> Ring(int x, int y, int width, int height)
    {
        for (int ty = y - 1; ty <= y + height; ty++)
        {
            for (int tx = x - 1; tx <= x + width; tx++)
            {
                if (tx == x - 1 || tx == x + width || ty == y - 1 || ty == y + height)
                {
                    yield return (tx, ty);
                }
            }
        }
    }

    private static DefId Id(Simulation sim, string id) => Id(sim.Content, id);

    private static DefId Id(ContentCatalog content, string id)
    {
        Assert.True(content.TryGetId(id, out DefId found));
        return found;
    }

    private static IReadOnlyList<ContentError> Load(Func<string, string> edit) => LoadWith("balance/prosperity.json", edit);

    private static IReadOnlyList<ContentError> LoadBuildings(Func<string, string> edit) => LoadWith("buildings/buildings.json", edit);

    // The errors of the real data with one file edited (the edit must change it).
    internal static IReadOnlyList<ContentError> LoadWith(string path, Func<string, string> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in Core.Tests.Content.TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path == path ? edit(file.Text) : file.Text;
            Assert.True(file.Path != path || text != file.Text, path);
            source.Add(file.Path, text);
        }

        return ContentCatalog.Load(source).Errors;
    }
}
