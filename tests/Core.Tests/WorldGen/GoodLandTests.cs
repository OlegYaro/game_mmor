using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Core.Tests.Buildings;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.WorldGen;

/// <summary>
/// Step 3a wave 3а.5, A1-25 «Угодья: хорошая земля»: generator v9 lays patches of good land from the seed (never saved: the world comes
/// back from the seed), and a field that stands mostly on good land gives more per cycle.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class GoodLandTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-01")]
    public void TheGoodLandComesFromTheSeedAndLiesOnlyOnDryMeadowAndForest()
    {
        WorldMap a = WorldGenTestData.GenerateWorld(7, 256);
        WorldMap b = WorldGenTestData.GenerateWorld(7, 256);
        WorldMap other = WorldGenTestData.GenerateWorld(8, 256);
        Assert.Equal(9, WorldGenerator.Version);
        Assert.Equal(a.ComputeHash(), b.ComputeHash());
        Assert.Equal(a.GoodLandArray, b.GoodLandArray);
        Assert.NotEqual(a.GoodLandArray, other.GoodLandArray);

        FertilityParams p = WorldGenTestData.Params.Fertility!;
        int eligible = 0;
        for (int y = 0; y < a.Size; y++)
        {
            for (int x = 0; x < a.Size; x++)
            {
                bool dry = !a.Terrain.IsWater(x, y) && !a.Terrain.IsRiver(x, y);
                bool biome = p.Biomes.Contains(BiomeNames.ToName(a.Terrain.GetBiome(x, y)));
                eligible += dry && biome ? 1 : 0;
                Assert.True(!a.IsGoodLand(x, y) || (dry && biome), $"good land at {x},{y} on {a.Terrain.GetBiome(x, y)}");
            }
        }

        // About the data's share of the eligible land (the ranks are integer, ties lean below).
        int good = a.CountGoodLand();
        Assert.InRange((long)good * 1000, ((long)eligible * p.GoodPermille) - (eligible * 20L), ((long)eligible * p.GoodPermille) + (eligible * 20L));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-01")]
    public void TheGoodLandIsPartOfTheMapHashButNotOfTheTerrain()
    {
        WorldMap with = WorldGenTestData.GenerateWorld(5, 128);
        WorldMap without = WorldGenTestData.GenerateWorld(5, 128, WorldGenTestData.Params with { Fertility = null });

        Assert.Equal(with.Terrain.ComputeHash(), without.Terrain.ComputeHash());
        Assert.Equal(with.Start, without.Start);
        Assert.Equal(0, without.CountGoodLand());
        Assert.NotEqual(with.ComputeHash(), without.ComputeHash());
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void AFieldMostlyOnGoodLandGivesMorePerCycle()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        bool[] shared = [.. world.Map.GoodLandArray]; // the map is shared by the building tests: put it back
        try
        {
            FieldOnGoodLand(sim, world);
        }
        finally
        {
            shared.CopyTo(world.Map.GoodLandArray, 0);
        }
    }

    private static void FieldOnGoodLand(Simulation sim, GameWorld world)
    {
        EntityId field = Build(sim, "field");
        Core.Buildings.Building b = BuildingOf(sim, field);
        Assert.True(sim.Content.TryGet("field", out BuildingDef def));
        int yield = def.Levels[0].Work!.Yield!.Value;
        SetGood(world, b.X, b.Y, 9, false);
        Assert.Equal(yield, GoodLand.FieldYield(sim, world, field, yield));
        Assert.Equal(0, GoodLand.BonusPercent(sim.Content, world, def, b.X, b.Y, 0));

        SetGood(world, b.X, b.Y, 4, true); // four of nine: not enough
        Assert.Equal(yield, GoodLand.FieldYield(sim, world, field, yield));
        SetGood(world, b.X, b.Y, 5, true);
        int better = yield * sim.Content.Economy.GoodLandYieldPermille / 1000;
        Assert.True(better > yield);
        Assert.Equal(better, GoodLand.FieldYield(sim, world, field, yield));
        Assert.Equal((sim.Content.Economy.GoodLandYieldPermille - 1000) / 10, GoodLand.BonusPercent(sim.Content, world, def, b.X, b.Y, 0));
        Assert.True(sim.Content.TryGet("house", out BuildingDef house));
        Assert.Equal(0, GoodLand.BonusPercent(sim.Content, world, house, b.X, b.Y, 0)); // only a field

        // The farmer carries the bigger harvest home.
        EntityId farmer = Spawn(sim, "farmer");
        StepUntil(sim, () => JobOf(sim, farmer).CarryCount > 0, 10_000);
        Assert.Equal((better, "vegetable"), (JobOf(sim, farmer).CarryCount, sim.Content.Get(JobOf(sim, farmer).CarryItem).Id));
    }

    // Marks the first `count` tiles of the 3×3 footprint at (x, y) good (`good`) and the rest not.
    private static void SetGood(GameWorld world, int x, int y, int count, bool good)
    {
        int i = 0;
        foreach ((int tx, int ty) in FootprintTiles(x, y, 3, 3))
        {
            world.Map.GoodLandArray[(ty * world.Size) + tx] = good && i++ < count;
        }
    }
}
