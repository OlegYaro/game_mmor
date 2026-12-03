using Game.Ui;

namespace Core.Tests.Ui;

// UX-37: in a crowd only those the player must know of keep a plate.
public sealed class PlateCrowdTests
{
    [Fact]
    public void OutOfACrowdEveryoneWhoNeedsALookKeepsThePlate()
    {
        List<int> kept = PlateCrowd.Keep([(0, 0, PlateCrowd.Soldier), (1, 1, PlateCrowd.ForAll), (0, 1, PlateCrowd.None), (10, 10, PlateCrowd.Idle)]);

        Assert.Equal([0, 1, 3], kept);
    }

    [Fact]
    public void InACrowdTheRankDecidesAndTheNamedAlwaysStay()
    {
        // Seven residents on one 2×2 cell: two soldiers, an idle one, two hurt, the selected one and a busy one shown only "for all".
        List<int> kept = PlateCrowd.Keep(
        [
            (4, 4, PlateCrowd.Soldier), (5, 4, PlateCrowd.Soldier), (4, 5, PlateCrowd.Idle), (5, 5, PlateCrowd.Hurt),
            (4, 4, PlateCrowd.Hurt), (5, 5, PlateCrowd.Named), (4, 5, PlateCrowd.ForAll),
        ]);

        // Named, then the two hurt, then the idle: four; the soldiers and the "for all" one go without.
        Assert.Equal([2, 3, 4, 5], kept);
    }

    [Fact]
    public void ACrowdOfNamedOnesKeepsThemAllAndTiesGoToTheLowerIndex()
    {
        List<int> soldiers = PlateCrowd.Keep([.. Enumerable.Range(0, 8).Select(_ => (6, 6, PlateCrowd.Soldier))]);
        Assert.Equal([0, 1, 2, 3], soldiers);

        List<int> named = PlateCrowd.Keep([.. Enumerable.Range(0, 6).Select(_ => (6, 6, PlateCrowd.Named))]);
        Assert.Equal(6, named.Count);
    }

    [Fact]
    public void PlatesForAllThinsNoCrowd()
    {
        List<int> kept = PlateCrowd.Keep([.. Enumerable.Range(0, 7).Select(i => (6, 6, i == 6 ? PlateCrowd.None : PlateCrowd.ForAll))], thin: false);

        Assert.Equal([0, 1, 2, 3, 4, 5], kept);
    }

    [Fact]
    public void TheRankIsTheHighestReason()
    {
        Assert.Equal(PlateCrowd.Named, PlateCrowd.RankOf(named: true, hurt: true, idle: false, soldier: true, forAll: true));
        Assert.Equal(PlateCrowd.Hurt, PlateCrowd.RankOf(false, true, true, true, false));
        Assert.Equal(PlateCrowd.Idle, PlateCrowd.RankOf(false, false, true, false, false));
        Assert.Equal(PlateCrowd.Soldier, PlateCrowd.RankOf(false, false, false, true, false));
        Assert.Equal(PlateCrowd.ForAll, PlateCrowd.RankOf(false, false, false, false, true));
        Assert.Equal(PlateCrowd.None, PlateCrowd.RankOf(false, false, false, false, false));
    }
}
