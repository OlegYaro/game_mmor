using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// Which neighbours a rampart piece joins (ADR 0010, «Стены: автосоединение»). The view picks the wall sprite with it (a post
/// with sleeves towards the joined sides) and turns wall stairs towards their wall; the only simulation use is the order
/// "upgrade the wall line" (<see cref="Buildings.WallLines"/>), which walks a line the way it is drawn joined. Connectors are walls, towers and gates; a gate joins only through its two ends along its length;
/// stairs never connect.
/// </summary>
public static class FortificationConnections
{
    /// <summary>Bit of the neighbour on the +x side of a tile.</summary>
    public const int PlusX = 1;

    /// <summary>Bit of the neighbour on the +y side of a tile.</summary>
    public const int PlusY = 2;

    /// <summary>Bit of the neighbour on the −x side of a tile.</summary>
    public const int MinusX = 4;

    /// <summary>Bit of the neighbour on the −y side of a tile.</summary>
    public const int MinusY = 8;

    /// <summary>Number of different masks (0 to 15).</summary>
    public const int MaskCount = 16;

    private static readonly int[] _dx = [1, 0, -1, 0];
    private static readonly int[] _dy = [0, 1, 0, -1];

    /// <summary>X step of side <paramref name="side"/> (0 +x, 1 +y, 2 −x, 3 −y; the bit is <c>1 &lt;&lt; side</c>).</summary>
    public static int SideX(int side) => _dx[side];

    /// <summary>Y step of side <paramref name="side"/>.</summary>
    public static int SideY(int side) => _dy[side];

    /// <summary>
    /// The sides of tile (<paramref name="x"/>, <paramref name="y"/>) that have a connector next to them: a bit for +x, +y, −x, −y
    /// (<see cref="PlusX"/> and the others). Only buildings of the same settlement as the building on the tile count (the player's
    /// when the tile is empty); a building in any state counts, a construction too. <paramref name="planned"/> names tiles that
    /// are not built yet but count as walls (a line being dragged out). 0 when there is no world.
    /// </summary>
    public static int MaskAt(Simulation sim, int x, int y, Func<int, int, bool>? planned = null)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int settlement = Building.PlayerSettlement;
        if ((uint)x < (uint)world.Size && (uint)y < (uint)world.Size)
        {
            EntityId own = world.Tiles.GetOccupant(x, y);
            if (own != EntityId.None && world.Buildings.TryGet(own, out Building ownBuilding))
            {
                settlement = ownBuilding.Settlement;
            }
        }

        int mask = 0;
        for (int side = 0; side < 4; side++)
        {
            int nx = x + _dx[side];
            int ny = y + _dy[side];
            if (planned?.Invoke(nx, ny) == true || IsConnector(sim, world, nx, ny, side, settlement))
            {
                mask |= 1 << side;
            }
        }

        return mask;
    }

    /// <summary>
    /// The side (0 +x, 1 +y, 2 −x, 3 −y) of tile (<paramref name="x"/>, <paramref name="y"/>) that wall stairs lean on, or −1 when
    /// no wall or tower touches it. When several do, the back sides (−x, −y) come first, then +x, +y.
    /// </summary>
    public static int StairsSide(Simulation sim, int x, int y)
    {
        int mask = MaskAt(sim, x, y);
        foreach (int side in new[] { 2, 3, 0, 1 })
        {
            if ((mask & (1 << side)) != 0)
            {
                return side;
            }
        }

        return -1;
    }

    // True when the tile (x, y), one step in direction `side` from the asking tile, belongs to a wall or tower, or to a gate
    // reached along its length (the step is along the gate's long axis, so the asker meets one of its two ends). Also used
    // by WallLines to walk a line the way the view draws it joined.
    internal static bool IsConnector(Simulation sim, GameWorld world, int x, int y, int side, int settlement)
    {
        if ((uint)x >= (uint)world.Size || (uint)y >= (uint)world.Size)
        {
            return false;
        }

        EntityId owner = world.Tiles.GetOccupant(x, y);
        if (owner == EntityId.None || !world.Buildings.TryGet(owner, out Building b) || b.Settlement != settlement)
        {
            return false;
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        switch (def.Levels[0].Defense?.Kind)
        {
            case "wall":
            case "tower":
                return true;
            case "gate":
                (int width, int height) = Construction.FootprintOf(def, b.Rotation);
                return width >= height ? _dx[side] != 0 : _dy[side] != 0;
            default:
                return false;
        }
    }
}
