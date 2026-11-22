using Core.Entities;
using Core.Pathfinding;
using Core.Tiles;

namespace Core.Siege;

/// <summary>What stands on a tile of the <see cref="WallLayer"/>.</summary>
public enum WallTileKind : byte
{
    /// <summary>Nothing (not in the layer).</summary>
    None = 0,

    /// <summary>The top of a wall (palisade or stone): raised, walked along.</summary>
    Wall = 1,

    /// <summary>A tower: raised like a wall, with more cover and a range bonus.</summary>
    Tower = 2,

    /// <summary>Stairs onto the wall from inside: raised by one step.</summary>
    Stairs = 3,

    /// <summary>A gate: not raised, passable for its side, a breach tile for the other.</summary>
    Gate = 4,

    /// <summary>The foot of a standing assault ladder: a ramp of one step onto the wall.</summary>
    Ladder = 5,

    /// <summary>
    /// Wave 4a (Б14): a wall or a tower broken through (its health 0, <see cref="Content.SiegeBalanceDef.WallDurability"/>): not raised,
    /// passable for both sides until it grows whole again.
    /// </summary>
    Breach = 6,
}

/// <summary>One tile of the <see cref="WallLayer"/>.</summary>
/// <param name="Kind">What stands there.</param>
/// <param name="Raise">Height steps added to the ground.</param>
/// <param name="Owner">The building (wall, tower, stairs, gate) or the ladder entity.</param>
/// <param name="Side">The side the building belongs to (a gate is passable for it); <see cref="PathSide.Ai"/> for a ladder's foot.</param>
public readonly record struct WallTile(WallTileKind Kind, int Raise, EntityId Owner, PathSide Side)
{
    /// <summary>True for a structure one walks onto although its building occupies the tile (wall, tower, stairs, gate).</summary>
    public bool IsWalkableStructure => Kind is WallTileKind.Wall or WallTileKind.Tower or WallTileKind.Stairs or WallTileKind.Gate or WallTileKind.Breach;
}

/// <summary>
/// The raise layer (ADR 0014 b, <c>docs/research/siege-walls.md</c>, option D): which tiles are raised and by how much,
/// which structures one walks through although their building occupies the tile, where the gates and the standing
/// ladders are. Derived state: built from the finished fortifications (<see cref="Content.DefenseDef"/>) and the ladders
/// in state <see cref="LadderState.Up"/>, never saved or hashed, rebuilt after a load; <see cref="SiegeHooks"/> keeps it in
/// step with the state and pushes every change into the path grids.
/// </summary>
public sealed class WallLayer
{
    private const byte WalkableFlag = 1;
    private const byte GateFlag = 2;
    private const byte LadderFlag = 4;

    private readonly int _size;
    private Dictionary<int, WallTile> _tiles = [];

    // Per tile index: the flags above (allocated with the first tile), read by the blocker and the cost layers per step.
    private byte[]? _flags;

    internal WallLayer(int size) => _size = size;

    /// <summary>Tiles in the layer.</summary>
    public int Count => _tiles.Count;

    /// <summary>Gate tiles in the layer.</summary>
    public int GateTiles { get; private set; }

    /// <summary>Ladder foot tiles in the layer.</summary>
    public int LadderTiles { get; private set; }

    /// <summary>Raised tiles in the layer.</summary>
    public int RaisedTiles { get; private set; }

    /// <summary>The tiles in ascending index order.</summary>
    public IEnumerable<KeyValuePair<int, WallTile>> Tiles => _tiles.OrderBy(t => t.Key);

    /// <summary>The layer's entry of tile index <paramref name="tile"/>; default (kind <see cref="WallTileKind.None"/>) when it has none.</summary>
    public WallTile At(int tile) => _tiles.TryGetValue(tile, out WallTile entry) ? entry : default;

    /// <summary>Raise of tile index <paramref name="tile"/> in height steps (0 for a tile outside the layer).</summary>
    public int RaiseAt(int tile) => _tiles.Count != 0 && _tiles.TryGetValue(tile, out WallTile entry) ? entry.Raise : 0;

    /// <summary>Raise of tile (<paramref name="x"/>, <paramref name="y"/>); 0 off the map.</summary>
    public int RaiseAt(int x, int y) => (uint)x < (uint)_size && (uint)y < (uint)_size ? RaiseAt((y * _size) + x) : 0;

    /// <summary>True when tile index <paramref name="tile"/> is a gate tile; <paramref name="gate"/> is the gate building, <paramref name="side"/> its side.</summary>
    public bool TryGetGate(int tile, out EntityId gate, out PathSide side)
    {
        if (GateTiles != 0 && _tiles.TryGetValue(tile, out WallTile entry) && entry.Kind == WallTileKind.Gate)
        {
            gate = entry.Owner;
            side = entry.Side;
            return true;
        }

        gate = EntityId.None;
        side = PathSide.Player;
        return false;
    }

    /// <summary>The standing ladder whose foot is tile index <paramref name="tile"/>, or <see cref="EntityId.None"/>.</summary>
    public EntityId LadderAt(int tile) =>
        LadderTiles != 0 && _tiles.TryGetValue(tile, out WallTile entry) && entry.Kind == WallTileKind.Ladder ? entry.Owner : EntityId.None;

    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) (on the map) is a structure walked through although occupied.</summary>
    internal bool IsWalkable(int x, int y) => _flags is { } flags && (flags[(y * _size) + x] & WalkableFlag) != 0;

    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) (on the map) is a gate tile or a ladder foot (its cost may differ).</summary>
    internal bool HasCost(int x, int y) => _flags is { } flags && (flags[(y * _size) + x] & (GateFlag | LadderFlag)) != 0;

    /// <summary>
    /// Replaces the layer with <paramref name="desired"/>, tile by tile in ascending index order: a changed raise goes into
    /// <paramref name="pathfinder"/> (<see cref="Pathfinder.SetRaise"/>, which also marks the connectivity), a tile that
    /// became or stopped being walkable is told to it (<see cref="Pathfinder.NotifyTileChanged"/>). Without a pathfinder
    /// (not built yet) only the layer changes; the grid takes the raises when it is built.
    /// </summary>
    /// <returns>Number of tiles that changed.</returns>
    internal int Replace(Dictionary<int, WallTile> desired, Pathfinder? pathfinder)
    {
        var keys = new SortedSet<int>(_tiles.Keys);
        keys.UnionWith(desired.Keys);
        int changed = 0;
        foreach (int tile in keys)
        {
            WallTile before = At(tile);
            WallTile after = desired.TryGetValue(tile, out WallTile next) ? next : default;
            if (before == after)
            {
                continue;
            }

            changed++;
            if (pathfinder is not null)
            {
                int x = tile % _size;
                int y = tile / _size;
                bool raised = pathfinder.SetRaise(x, y, after.Raise);
                if (!raised && before.IsWalkableStructure != after.IsWalkableStructure)
                {
                    pathfinder.NotifyTileChanged(x, y);
                }
            }
        }

        _tiles = desired;
        GateTiles = 0;
        LadderTiles = 0;
        RaisedTiles = 0;
        if (_flags is not null)
        {
            Array.Clear(_flags);
        }
        else if (desired.Count != 0)
        {
            _flags = new byte[_size * _size];
        }

        foreach ((int tile, WallTile entry) in desired)
        {
            byte flags = entry.IsWalkableStructure ? WalkableFlag : (byte)0;
            if (entry.Kind == WallTileKind.Gate)
            {
                flags |= GateFlag;
                GateTiles++;
            }
            else if (entry.Kind == WallTileKind.Ladder)
            {
                flags |= LadderFlag;
                LadderTiles++;
            }

            RaisedTiles += entry.Raise > 0 ? 1 : 0;
            _flags![tile] = flags;
        }

        return changed;
    }

    /// <summary>Applies every raise of the layer to a freshly built <paramref name="pathfinder"/>.</summary>
    internal void ApplyTo(Pathfinder pathfinder)
    {
        foreach ((int tile, WallTile entry) in Tiles)
        {
            if (entry.Raise > 0)
            {
                pathfinder.SetRaise(tile % _size, tile / _size, entry.Raise);
            }
        }
    }
}

/// <summary>
/// The blocking layer of both path sides (ADR 0014 b): the occupied tiles of <see cref="TileChanges"/>, except the
/// fortifications one walks through (wall tops, towers, stairs, gates) while they are finished.
/// </summary>
internal sealed class SiegeBlocker(TileChanges tiles, WallLayer layer) : ITileBlocker
{
    /// <inheritdoc />
    public bool IsBlocked(int x, int y) => tiles.IsBlocked(x, y) && !layer.IsWalkable(x, y);
}
