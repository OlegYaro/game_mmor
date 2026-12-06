using Game.World;

namespace Core.Tests.World;

// Q17 (VIS-12): the yards of the houses are planned from the tile alone — the same plan on every run, only on free tiles, never on
// a house, at most MaxPerHouse beside one house; nothing in them goes to Core or a save (the rules are plain C# over ints).
public sealed class YardRulesTests
{
    private static readonly (int X, int Y, int Width, int Height)[] _houses = [(10, 10, 2, 2), (20, 14, 2, 2), (31, 40, 3, 2)];

    private static List<(int X, int Y, YardItem Item)> Plan(Func<int, int, bool>? free = null)
    {
        var into = new List<(int X, int Y, YardItem Item)>();
        YardRules.Plan(_houses, free ?? ((_, _) => true), into);
        return into;
    }

    [Fact]
    public void TheSameHousesGiveTheSamePlanEveryTime()
    {
        Assert.Equal(Plan(), Plan());
        Assert.Equal(YardRules.RollAt(12, 9, false), YardRules.RollAt(12, 9, false));
    }

    [Fact]
    public void ATileShowsTheSameThingWhateverElseIsAround()
    {
        var alone = new List<(int X, int Y, YardItem Item)>();
        YardRules.Plan([(10, 10, 2, 2)], (_, _) => true, alone);
        List<(int X, int Y, YardItem Item)> all = Plan();
        foreach ((int x, int y, YardItem item) in alone)
        {
            Assert.Contains((x, y, item), all);
        }
    }

    [Fact]
    public void NothingStandsOnAHouseOrBeyondTheLimitOrOnATakenTile()
    {
        List<(int X, int Y, YardItem Item)> plan = Plan();
        Assert.NotEmpty(plan);
        Assert.Equal(plan.Count, plan.Select(p => (p.X, p.Y)).Distinct().Count());
        foreach ((int hx, int hy, int w, int h) in _houses)
        {
            Assert.DoesNotContain(plan, p => p.X >= hx && p.X < hx + w && p.Y >= hy && p.Y < hy + h);
        }

        Assert.True(plan.Count <= _houses.Length * YardRules.MaxPerHouse);
        Assert.All(plan, p => Assert.NotEqual(YardItem.None, p.Item));
        Assert.All(plan, p => Assert.False(string.IsNullOrEmpty(YardRules.ArtIdOf(p.Item))));
    }

    [Fact]
    public void OnlyFreeTilesAreUsedAndNoFreeTileMeansNoYard()
    {
        Assert.Empty(Plan((_, _) => false));
        List<(int X, int Y, YardItem Item)> plan = Plan((x, _) => x != 9 && x != 12);
        Assert.DoesNotContain(plan, p => p.X is 9 or 12 && p.Y is 10 or 11);
    }

    [Fact]
    public void FencesRunAlongTheSideTheyStandBesideAndTheMixIsNotOneThing()
    {
        Assert.NotEqual(YardItem.FenceX, YardRules.RollAt(0, 0, true));
        var seen = new HashSet<YardItem>();
        for (int i = 0; i < 400; i++)
        {
            YardItem item = YardRules.RollAt(i, (i * 7) % 61, i % 2 == 0);
            seen.Add(item);
            Assert.False(item == YardItem.FenceX && i % 2 == 0 || item == YardItem.FenceY && i % 2 != 0, "a fence turned the wrong way");
        }

        Assert.Equal(5, seen.Count);
    }
}
