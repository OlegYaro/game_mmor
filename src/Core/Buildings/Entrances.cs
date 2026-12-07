using Core.Content;
using Core.Sim;
using Core.Tiles;

namespace Core.Buildings;

/// <summary>The side of a footprint its entrance is on (<see cref="Entrances"/>); the order is the order the sides are tried in.</summary>
public enum EntranceSide : byte
{
    /// <summary>The bottom row (larger y): where the pictures have their doors.</summary>
    South = 0,

    /// <summary>The right column (larger x).</summary>
    East = 1,

    /// <summary>The top row.</summary>
    North = 2,

    /// <summary>The left column.</summary>
    West = 3,
}

/// <summary>The entrance of a building that stands by a road the player built (<see cref="Entrances.Of(GameWorld, int, int, int, int)"/>).</summary>
/// <param name="Side">The side of the footprint the road touches.</param>
/// <param name="X">Column of the footprint tile behind the door.</param>
/// <param name="Y">Row of the footprint tile behind the door.</param>
/// <param name="DoorX">Column of the road tile in front of the door.</param>
/// <param name="DoorY">Row of the road tile in front of the door.</param>
public readonly record struct Entrance(EntranceSide Side, int X, int Y, int DoorX, int DoorY);

/// <summary>
/// Step 3a (A1-18 «Дороги»: «вход здания прилипает к дороге»): where a building's entrance is. A building has an entrance only when a road
/// the player built (<see cref="BuiltRoads"/>) touches its footprint; it is worked out from the tiles whenever it is asked for (never
/// saved): no road, no entrance, and everything is as before.
/// </summary>
/// <remarks>
/// <para><b>The entrance</b> is the footprint tile with a built road right beside it (4-connected) that lies nearest the middle of its
/// side; ties go to the side that comes first in <see cref="EntranceSide"/> (south, east, north, west), then to the lower column or row.
/// The game's ghost is moved up to the road (<see cref="Snap"/>) and shows the door, so a building pointed near a street stands on it:
/// a house there counts as a house by the road for the town's prosperity (<see cref="Economy.Prosperity"/>, the ring around the
/// footprint) and takes the road's decor. The residents' walks do not read the entrance (it was tried and measured, see
/// <see cref="Jobs.JobSearch.ApproachTile"/>): they come to the nearest tile of a building as before.</para>
/// <para><b>Snapping</b> (the game's ghost only; the order places what it is told): a footprint with at most
/// <see cref="RoadsBalanceDef.EntranceSnapTiles"/> free tiles between it and a built road is shifted straight towards the road until it
/// touches it — the smallest shift first, ties in the order of <see cref="EntranceSide"/>. A footprint that touches a road already, a
/// settlement center and a fortification (walls are dragged along their own line) are left where they are.</para>
/// <para>Integers and tile reads only; no pathfinding, nothing random.</para>
/// </remarks>
public static class Entrances
{
    /// <summary>
    /// The entrance of the <paramref name="width"/> × <paramref name="height"/> footprint at (<paramref name="x"/>, <paramref name="y"/>),
    /// or null when no built road touches it.
    /// </summary>
    public static Entrance? Of(GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Tiles.BuiltRoadTiles == 0)
        {
            return null;
        }

        Entrance? best = null;
        int bestOff = int.MaxValue;
        for (int side = 0; side < 4; side++)
        {
            bool horizontal = (side & 1) == 0; // south and north run along x
            int length = horizontal ? width : height;
            for (int i = 0; i < length; i++)
            {
                int tx = horizontal ? x + i : side == (int)EntranceSide.East ? x + width - 1 : x;
                int ty = horizontal ? (side == (int)EntranceSide.South ? y + height - 1 : y) : y + i;
                int ox = tx + (side == (int)EntranceSide.East ? 1 : side == (int)EntranceSide.West ? -1 : 0);
                int oy = ty + (side == (int)EntranceSide.South ? 1 : side == (int)EntranceSide.North ? -1 : 0);
                if ((uint)ox >= (uint)world.Size || (uint)oy >= (uint)world.Size || (uint)tx >= (uint)world.Size || (uint)ty >= (uint)world.Size
                    || world.Tiles.GetBuiltRoad(ox, oy) == RoadClass.None)
                {
                    continue;
                }

                // Twice the distance from the side's middle, so that an even side has no half tiles.
                int off = Math.Abs((2 * i) - (length - 1));
                if (off < bestOff)
                {
                    best = new Entrance((EntranceSide)side, tx, ty, ox, oy);
                    bestOff = off;
                }
            }
        }

        return best;
    }

    /// <summary>The entrance of <paramref name="building"/> where it stands now, or null when no built road touches it.</summary>
    public static Entrance? Of(ContentCatalog content, GameWorld world, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        if (world.Tiles.BuiltRoadTiles == 0)
        {
            return null;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        return Of(world, building.X, building.Y, width, height);
    }

    /// <summary>
    /// Where the ghost of <paramref name="def"/> pointed at (<paramref name="x"/>, <paramref name="y"/>) goes: up to the built road near it
    /// (see the class remarks), or the same tile when no road is near, it touches one already, or the type does not snap. The caller
    /// checks the place it gets as any other (<see cref="Construction.CheckOrder"/>).
    /// </summary>
    public static (int X, int Y) Snap(Simulation sim, BuildingDef def, int x, int y, int rotation)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        int reach = sim.Content.Roads.EntranceSnapTiles;
        if (sim.World is not { } world || reach <= 0 || world.Tiles.BuiltRoadTiles == 0 || Construction.IsCenter(def)
            || def.Levels.Any(l => l.Defense is not null))
        {
            return (x, y);
        }

        (int width, int height) = Construction.FootprintOf(def, rotation);
        if (Of(world, x, y, width, height) is not null)
        {
            return (x, y);
        }

        for (int shift = 1; shift <= reach; shift++)
        {
            for (int side = 0; side < 4; side++)
            {
                int nx = x + (side == (int)EntranceSide.East ? shift : side == (int)EntranceSide.West ? -shift : 0);
                int ny = y + (side == (int)EntranceSide.South ? shift : side == (int)EntranceSide.North ? -shift : 0);
                if (nx < 0 || ny < 0 || (long)nx + width > world.Size || (long)ny + height > world.Size
                    || BuiltRoads.FirstIn(world, nx, ny, width, height) is not null)
                {
                    continue;
                }

                // Only a road on the side it moved towards counts: the footprint goes up to that road, not past another one.
                if (TouchesOn(world, nx, ny, width, height, (EntranceSide)side))
                {
                    return (nx, ny);
                }
            }
        }

        return (x, y);
    }

    // True when a built road lies right beside `side` of the footprint.
    private static bool TouchesOn(GameWorld world, int x, int y, int width, int height, EntranceSide side)
    {
        bool horizontal = side is EntranceSide.South or EntranceSide.North;
        int length = horizontal ? width : height;
        for (int i = 0; i < length; i++)
        {
            int ox = horizontal ? x + i : side == EntranceSide.East ? x + width : x - 1;
            int oy = horizontal ? (side == EntranceSide.South ? y + height : y - 1) : y + i;
            if ((uint)ox < (uint)world.Size && (uint)oy < (uint)world.Size && world.Tiles.GetBuiltRoad(ox, oy) != RoadClass.None)
            {
                return true;
            }
        }

        return false;
    }
}
