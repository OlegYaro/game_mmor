using Core.Siege;
using Core.Sim;

namespace Core.Tests.War;

/// <summary>The neighbour mask of rampart pieces (ADR 0010, «Стены: автосоединение»): which sides of a wall tile have a connector.</summary>
public sealed class FortificationConnectionsTests
{
    private const int PlusX = FortificationConnections.PlusX;
    private const int PlusY = FortificationConnections.PlusY;
    private const int MinusX = FortificationConnections.MinusX;
    private const int MinusY = FortificationConnections.MinusY;

    [Fact]
    public void ALoneWallHasNoNeighbours()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 5, 5);
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 2);
        Assert.Equal(0, FortificationConnections.MaskAt(sim, x + 2, y + 2));
    }

    [Fact]
    public void AStraightLineJoinsAlongItsAxis()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 5, 5);
        SiegeTestWorld.WallLine(sim, x + 1, x + 3, y + 2);
        Assert.Equal(PlusX, FortificationConnections.MaskAt(sim, x + 1, y + 2));
        Assert.Equal(PlusX | MinusX, FortificationConnections.MaskAt(sim, x + 2, y + 2));
        Assert.Equal(MinusX, FortificationConnections.MaskAt(sim, x + 3, y + 2));
    }

    [Fact]
    public void CornersTeesAndCrossesCombineTheBits()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 5, 5);
        int cx = x + 2;
        int cy = y + 2;
        SiegeTestWorld.Fort(sim, "wall", cx, cy);
        SiegeTestWorld.Fort(sim, "wall", cx + 1, cy);
        SiegeTestWorld.Fort(sim, "wall", cx, cy + 1);
        Assert.Equal(PlusX | PlusY, FortificationConnections.MaskAt(sim, cx, cy));
        SiegeTestWorld.Fort(sim, "wall", cx - 1, cy);
        Assert.Equal(PlusX | PlusY | MinusX, FortificationConnections.MaskAt(sim, cx, cy));
        SiegeTestWorld.Fort(sim, "wall", cx, cy - 1);
        Assert.Equal(PlusX | PlusY | MinusX | MinusY, FortificationConnections.MaskAt(sim, cx, cy));
    }

    [Fact]
    public void ATowerJoinsOnEverySideOfItsFootprint()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 6);
        SiegeTestWorld.Fort(sim, "tower", x + 1, y + 1);
        SiegeTestWorld.Fort(sim, "wall", x + 3, y + 2);
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 3);
        Assert.Equal(MinusX, FortificationConnections.MaskAt(sim, x + 3, y + 2));
        Assert.Equal(MinusY, FortificationConnections.MaskAt(sim, x + 2, y + 3));
    }

    [Fact]
    public void AGateJoinsOnlyThroughItsEnds()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 6);
        SiegeTestWorld.Fort(sim, "gate", x + 2, y + 2); // 2x1 along x: the ends are at x + 1 and x + 4
        SiegeTestWorld.Fort(sim, "wall", x + 1, y + 2);
        SiegeTestWorld.Fort(sim, "wall", x + 4, y + 2);
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 1);
        SiegeTestWorld.Fort(sim, "wall", x + 3, y + 3);
        Assert.Equal(PlusX, FortificationConnections.MaskAt(sim, x + 1, y + 2));
        Assert.Equal(MinusX, FortificationConnections.MaskAt(sim, x + 4, y + 2));
        Assert.Equal(0, FortificationConnections.MaskAt(sim, x + 2, y + 1));
        Assert.Equal(0, FortificationConnections.MaskAt(sim, x + 3, y + 3));
    }

    [Fact]
    public void ARotatedGateJoinsAlongY()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 6);
        SiegeTestWorld.Fort(sim, "gate", x + 2, y + 2, rotation: 1); // 1x2 along y
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 1);
        SiegeTestWorld.Fort(sim, "wall", x + 1, y + 2);
        Assert.Equal(PlusY, FortificationConnections.MaskAt(sim, x + 2, y + 1));
        Assert.Equal(0, FortificationConnections.MaskAt(sim, x + 1, y + 2));
    }

    [Fact]
    public void StairsAreNoConnectorAndLeanOnAWallOrTower()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 6);
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 2);
        SiegeTestWorld.Fort(sim, "wall_stairs", x + 3, y + 2);
        Assert.Equal(0, FortificationConnections.MaskAt(sim, x + 2, y + 2));
        Assert.Equal(2, FortificationConnections.StairsSide(sim, x + 3, y + 2)); // the wall lies on the -x side
        Assert.Equal(-1, FortificationConnections.StairsSide(sim, x + 5, y + 5));
        SiegeTestWorld.Fort(sim, "wall", x + 3, y + 3);
        Assert.Equal(2, FortificationConnections.StairsSide(sim, x + 3, y + 2)); // walls on -x and +y: the back side comes first
    }

    [Fact]
    public void PlannedTilesCountAndEmptyTilesUseThePlayersSettlement()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 6);
        SiegeTestWorld.Fort(sim, "wall", x + 2, y + 2);
        int mask = FortificationConnections.MaskAt(sim, x + 3, y + 2, (px, py) => px == x + 4 && py == y + 2);
        Assert.Equal(MinusX | PlusX, mask);
    }
}
