using Game.World;

namespace Core.Tests.World;

// Q17 (VIS-12), step 3a (A1-20): the yards of the houses are planned from the tile and the prosperity alone — the same plan on every run, only
// on free tiles, never on a house, at most MaxPerHouse beside one house (MaxPoor in a poor yard); a poor yard is plain and small, a rich one
// full and tidy; nothing in them goes to Core or a save (the rules are plain C# over ints).
public sealed class YardRulesTests
{
    private static readonly (int X, int Y, int Width, int Height)[] _houses = [(10, 10, 2, 2), (20, 14, 2, 2), (31, 40, 3, 2)];

    private const int Middling = 450;

    private static List<(int X, int Y, YardItem Item)> Plan(Func<int, int, bool>? free = null, int permille = Middling, (int X, int Y, int Width, int Height)[]? houses = null)
    {
        var into = new List<(int X, int Y, YardItem Item)>();
        YardRules.Plan(houses ?? _houses, free ?? ((_, _) => true), permille, into);
        return into;
    }

    private static readonly YardItem[] _poorItems = [YardItem.FenceX, YardItem.FenceY, YardItem.Woodpile, YardItem.Trough, YardItem.Haystack, YardItem.Block];
    private static readonly YardItem[] _richItems = [YardItem.PicketX, YardItem.PicketY, YardItem.Flowers, YardItem.Well, YardItem.Shed, YardItem.Beehive, YardItem.Bench, YardItem.Bed];

    [Fact]
    public void TheSameHousesGiveTheSamePlanEveryTime()
    {
        Assert.Equal(Plan(), Plan());
        Assert.Equal(YardRules.RollAt(12, 9, false, YardTier.Rich), YardRules.RollAt(12, 9, false, YardTier.Rich));
    }

    [Fact]
    public void ATileShowsTheSameThingWhateverElseIsAround()
    {
        var alone = new List<(int X, int Y, YardItem Item)>();
        YardRules.Plan([(10, 10, 2, 2)], (_, _) => true, Middling, alone);
        List<(int X, int Y, YardItem Item)> all = Plan();
        foreach ((int x, int y, YardItem item) in alone)
        {
            Assert.Contains((x, y, item), all);
        }
    }

    [Fact]
    public void NothingStandsOnAHouseOrBeyondTheLimitOrOnATakenTile()
    {
        foreach (int permille in new[] { 0, Middling, 1000 })
        {
            List<(int X, int Y, YardItem Item)> plan = Plan(permille: permille);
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
        Assert.NotEqual(YardItem.FenceX, YardRules.RollAt(0, 0, true, YardTier.Poor));
        foreach (YardTier tier in Enum.GetValues<YardTier>())
        {
            var seen = new HashSet<YardItem>();
            for (int i = 0; i < 600; i++)
            {
                bool side = i % 2 != 0;
                YardItem item = YardRules.RollAt(i, (i * 7) % 61, side, tier);
                seen.Add(item);
                Assert.False(item is YardItem.FenceX or YardItem.PicketX or YardItem.Laundry or YardItem.Bench && side, $"{item} stands across a side that runs along y ({tier})");
                Assert.False(item is YardItem.FenceY or YardItem.PicketY && !side, $"{item} stands across a side that runs along x ({tier})");
            }

            Assert.True(seen.Count >= 6, $"{tier}: only {seen.Count} kinds");
        }
    }

    [Fact]
    public void APoorYardIsPlainAndARichOneHasItsOwnThings()
    {
        var poor = new HashSet<YardItem>();
        var rich = new HashSet<YardItem>();
        for (int i = 0; i < 2000; i++)
        {
            poor.Add(YardRules.RollAt(i, (i * 13) % 97, i % 2 == 0, YardTier.Poor));
            rich.Add(YardRules.RollAt(i, (i * 13) % 97, i % 2 == 0, YardTier.Rich));
        }

        poor.Remove(YardItem.None);
        rich.Remove(YardItem.None);
        Assert.Subset(_poorItems.ToHashSet(), poor);
        Assert.Subset(_richItems.ToHashSet(), rich);
        Assert.Empty(poor.Intersect(rich));
        Assert.Contains(YardItem.Well, rich);
        Assert.Contains(YardItem.Flowers, rich);
        Assert.Contains(YardItem.Trough, poor);
    }

    [Fact]
    public void TheTierFollowsTheProsperityAndAPoorYardHoldsFewerThings()
    {
        Assert.Equal(YardTier.Poor, YardRules.TierOf(0));
        Assert.Equal(YardTier.Poor, YardRules.TierOf(YardRules.ModestFrom - 1));
        Assert.Equal(YardTier.Modest, YardRules.TierOf(YardRules.ModestFrom));
        Assert.Equal(YardTier.Rich, YardRules.TierOf(YardRules.RichFrom));
        Assert.Equal(YardRules.MaxPoor, YardRules.MaxOf(YardTier.Poor));
        Assert.Equal(YardRules.MaxPerHouse, YardRules.MaxOf(YardTier.Rich));
        Assert.True(YardRules.MaxPoor < YardRules.MaxPerHouse);

        // Houses far apart, so that every house keeps its own ring: a poor town (worth 0 whatever the spread) has fewer things than a rich one.
        var many = Enumerable.Range(0, 40).Select(i => (X: 10 + (i * 6), Y: 10 + ((i * 11) % 50), Width: 2, Height: 2)).ToArray();
        List<(int X, int Y, YardItem Item)> poor = Plan(permille: 0, houses: many);
        List<(int X, int Y, YardItem Item)> rich = Plan(permille: 1000, houses: many);
        Assert.True(poor.Count < rich.Count, $"poor {poor.Count}, rich {rich.Count}");
        Assert.All(poor, p => Assert.Contains(p.Item, _poorItems));
        Assert.All(rich, p => Assert.Contains(p.Item, _richItems));
        Assert.Equal(YardTier.Poor, YardRules.TierOf(YardRules.HouseWorth(0, 3, 4)));
        Assert.Equal(YardTier.Rich, YardRules.TierOf(YardRules.HouseWorth(1000, 3, 4)));
    }

    [Fact]
    public void AHouseWorthStaysWithinItsSpreadAndTheRangeAndDiffersFromHouseToHouse()
    {
        var worths = new HashSet<int>();
        for (int i = 0; i < 200; i++)
        {
            int worth = YardRules.HouseWorth(500, i, i * 3);
            Assert.InRange(worth, 500 - YardRules.HouseSpread, 500 + YardRules.HouseSpread);
            worths.Add(worth);
        }

        Assert.True(worths.Count > 20);
        Assert.InRange(YardRules.HouseWorth(0, 1, 1), 0, YardRules.HouseSpread);
        Assert.InRange(YardRules.HouseWorth(1000, 5, 9), 1000 - YardRules.HouseSpread, 1000);
    }

    [Fact]
    public void AnExactProsperityNearAThresholdDoesNotFlickerThePlan()
    {
        Assert.Equal(450, YardRules.Settle(-1, 450));
        Assert.Equal(450, YardRules.Settle(450, 450 + YardRules.Hysteresis - 1));
        Assert.Equal(450, YardRules.Settle(450, 450 - YardRules.Hysteresis + 1));
        Assert.Equal(450 + YardRules.Hysteresis, YardRules.Settle(450, 450 + YardRules.Hysteresis));
        Assert.Equal(450 - YardRules.Hysteresis, YardRules.Settle(450, 450 - YardRules.Hysteresis));
    }

    [Fact]
    public void EveryItemHasItsOwnArtId()
    {
        YardItem[] all = Enum.GetValues<YardItem>().Where(i => i != YardItem.None).ToArray();
        Assert.Equal(all.Length, YardRules.ArtIds.Count);
        Assert.Equal(all.Length, YardRules.ArtIds.Distinct().Count());
        Assert.All(YardRules.ArtIds, id => Assert.StartsWith("yard_", id, StringComparison.Ordinal));
    }
}
