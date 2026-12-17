using Core.Siege;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// <see cref="LadderRules.FootTileOf(Simulation, int, int, int)"/> (test audit 30.10.2026): the attackers set a ladder from the
/// ground side of a wall, away from the settlement; it was reached only through a rare raid path.
/// </summary>
public sealed class LadderFootTileTests
{
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheFootOfALadderIsOnTheSideOfTheWallAwayFromTheCenter()
    {
        Simulation sim = NewSiege();
        (int x, int y) = FlatArea(sim, 10, 8);
        WallLine(sim, x + 1, x + 8, y + 4);
        int wall = Tile(sim, x + 4, y + 4);
        int size = sim.World!.Size;

        int fromNorth = LadderRules.FootTileOf(sim, wall, x + 4, y - 20);
        int fromSouth = LadderRules.FootTileOf(sim, wall, x + 4, y + 30);

        // Centre to the north: the foot is south of the wall (the farther neighbour); centre to the south: north of it.
        Assert.Equal(Tile(sim, x + 4, y + 5), fromNorth);
        Assert.Equal(Tile(sim, x + 4, y + 3), fromSouth);
        Assert.Equal((x + 4, y + 5), (fromNorth % size, fromNorth / size));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ATileThatIsNoWallHasNoFoot()
    {
        Simulation sim = NewSiege();
        (int x, int y) = FlatArea(sim, 10, 8);
        WallLine(sim, x + 1, x + 8, y + 4);

        Assert.Equal(-1, LadderRules.FootTileOf(sim, Tile(sim, x + 4, y + 1)));
    }
}
