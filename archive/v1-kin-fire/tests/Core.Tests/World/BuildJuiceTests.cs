using Core.Content;
using Game.World;

namespace Core.Tests.World;

// Q14 (A1-36): the bounce, the dust and the words of a finished building.
public sealed class BuildJuiceTests
{
    private static BuildingLevelDef Level(int capacity = 0, int storage = 0) => new([], 100, 30, [], capacity, storage);

    private static BuildingDef Def(params BuildingLevelDef[] levels) =>
        new("test", "housing", new BuildingFootprint(2, 2), false, "flat", true, false, levels);

    [Fact]
    public void TheBounceStartsAndEndsAtRestAndKeepsTheVolume()
    {
        Assert.Equal((1.0, 1.0), BuildJuice.Scale(0, BuildJuice.FinishAmplitude));
        Assert.Equal((1.0, 1.0), BuildJuice.Scale(BuildJuice.PopSeconds, BuildJuice.FinishAmplitude));
        Assert.Equal((1.0, 1.0), BuildJuice.Scale(-1, BuildJuice.FinishAmplitude));

        (double x, double y) = BuildJuice.Scale(BuildJuice.PopSeconds / 6, BuildJuice.FinishAmplitude);
        Assert.True(y > 1.05 && x < 1, $"stretched up: {x} × {y}");

        double highest = Enumerable.Range(0, 50).Select(i => BuildJuice.Scale(i * BuildJuice.PopSeconds / 50, BuildJuice.StageAmplitude).Y).Max();
        Assert.True(highest <= 1 + BuildJuice.StageAmplitude);
    }

    [Fact]
    public void TheWordsSayWhatTheLevelGave()
    {
        Assert.Equal((BuildJuice.PlacesKey, 2), BuildJuice.GainOf(Def(Level(capacity: 2)), 1));
        Assert.Equal((BuildJuice.PlacesKey, 3), BuildJuice.GainOf(Def(Level(capacity: 2), Level(capacity: 5)), 2));
        Assert.Equal((BuildJuice.StorageKey, 8), BuildJuice.GainOf(Def(Level(storage: 8)), 1));
        Assert.Equal((BuildJuice.DoneKey, 0), BuildJuice.GainOf(Def(Level()), 1));
        Assert.Equal((BuildJuice.DoneKey, 0), BuildJuice.GainOf(Def(Level(capacity: 4), Level(capacity: 4)), 2));

        // A level the definition does not have counts as its last one.
        Assert.Equal((BuildJuice.PlacesKey, 2), BuildJuice.GainOf(Def(Level(capacity: 2)), 3));
    }

    [Fact]
    public void TheDustRingsTheFootprintAndDriftsOut()
    {
        for (int i = 0; i < BuildJuice.DustPuffs; i++)
        {
            (double x0, double y0) = BuildJuice.PuffAt(i, 0);
            (double x1, double y1) = BuildJuice.PuffAt(i, 1);
            double start = Math.Sqrt((x0 * x0) + (4 * y0 * y0));
            double end = Math.Sqrt((x1 * x1) + (4 * y1 * y1));
            Assert.InRange(start, 0.89, 0.91);
            Assert.True(end > start);
        }
    }
}
