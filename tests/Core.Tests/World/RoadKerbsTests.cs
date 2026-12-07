using Core.Tiles;
using Game.World;

namespace Core.Tests.World;

// Step 3a («город с улицами»): a built road has a dark kerb on each side where the street ends — next to plain ground or a lesser road —
// and none between two tiles of the same street, so a street reads as one band with an outline on any ground; a trail trodden by walking
// keeps its ragged look.
public sealed class RoadKerbsTests
{
    [Fact]
    public void AStreetHasAKerbWhereItEndsAndNoneInside()
    {
        RoadClass none = RoadClass.None;
        RoadClass road = RoadClass.Road;

        // A lone tile: all four sides. A tile in the middle of a street running along x: only the two long sides (up and down).
        Assert.Equal(15, RoadKerbs.MaskOf(road, built: true, none, none, none, none));
        Assert.Equal(2 | 8, RoadKerbs.MaskOf(road, built: true, road, none, road, none));

        // Inside a square nothing; at its corner the two outer sides.
        Assert.Equal(0, RoadKerbs.MaskOf(RoadClass.Paved, built: true, RoadClass.Paved, RoadClass.Paved, RoadClass.Paved, RoadClass.Paved));
        Assert.Equal(1 | 2, RoadKerbs.MaskOf(RoadClass.Paved, built: true, none, none, RoadClass.Paved, RoadClass.Paved));
    }

    [Fact]
    public void TheBetterRoadKeepsTheKerbBetweenTwoClasses()
    {
        // A paved square inside a dirt street: the paved tile has the kerb towards the road, the road tile none towards the paved one.
        Assert.Equal(1, RoadKerbs.MaskOf(RoadClass.Paved, built: true, RoadClass.Road, RoadClass.Paved, RoadClass.Paved, RoadClass.Paved));
        Assert.Equal(2 | 8, RoadKerbs.MaskOf(RoadClass.Road, built: true, RoadClass.Road, RoadClass.None, RoadClass.Paved, RoadClass.None));
    }

    [Fact]
    public void AStraightRoadRunsAlongItsAxisAndACrossingOrALoneTileDoesNot()
    {
        RoadClass none = RoadClass.None;
        Assert.Equal(RoadRun.AlongX, RoadKerbs.RunOf(RoadClass.Road, none, RoadClass.Road, none));
        Assert.Equal(RoadRun.AlongX, RoadKerbs.RunOf(none, none, RoadClass.Paved, none)); // the end of a street at a square
        Assert.Equal(RoadRun.AlongY, RoadKerbs.RunOf(none, RoadClass.Trail, none, RoadClass.Road));
        Assert.Equal(RoadRun.None, RoadKerbs.RunOf(RoadClass.Road, RoadClass.Road, none, none)); // a bend
        Assert.Equal(RoadRun.None, RoadKerbs.RunOf(RoadClass.Road, RoadClass.Road, RoadClass.Road, RoadClass.Road)); // a crossing
        Assert.Equal(RoadRun.None, RoadKerbs.RunOf(none, none, none, none));
    }

    [Fact]
    public void AWornTrailHasNoKerbButABuiltTrailAndAWornRoadHave()
    {
        Assert.Equal(0, RoadKerbs.MaskOf(RoadClass.Trail, built: false, RoadClass.None, RoadClass.None, RoadClass.None, RoadClass.None));
        Assert.Equal(15, RoadKerbs.MaskOf(RoadClass.Trail, built: true, RoadClass.None, RoadClass.None, RoadClass.None, RoadClass.None));
        Assert.Equal(4, RoadKerbs.MaskOf(RoadClass.Road, built: false, RoadClass.Road, RoadClass.Road, RoadClass.Trail, RoadClass.Road));
        Assert.Equal(0, RoadKerbs.MaskOf(RoadClass.None, built: false, RoadClass.None, RoadClass.None, RoadClass.None, RoadClass.None));
    }
}
