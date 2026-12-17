using System.Runtime.CompilerServices;
using Core.WorldGen;

namespace Core.Pathfinding;

/// <summary>
/// Which steps between tiles are allowed (ADR 0003, B2): the single source of the movement rules for A* and the
/// connectivity map. Tiles are indexed <c>y * Size + x</c> like <see cref="TerrainMap"/>.
/// </summary>
/// <remarks>
/// <para>A tile is passable when it is land (water of oceans and lakes is impassable; a river tile is land that is
/// waded, dearer through <see cref="ITileCost"/>) and the <see cref="ITileBlocker"/> does not block it. A straight step between two passable tiles is
/// allowed when their height steps differ by at most <see cref="MaxClimb"/>: a difference of 2 or more is a cliff
/// (B2), in both directions.</para>
/// <para>A diagonal step is allowed only when both straight detours through the two side tiles are allowed and the
/// diagonal itself does not cross a cliff: no cutting a corner of a blocked tile or of a cliff. A consequence used by
/// <see cref="ConnectivityMap"/>: a diagonal step never connects tiles that straight steps do not, so components can be
/// computed over the four straight directions only.</para>
/// <para>Directions are indexed like <see cref="TerrainMap.Directions"/>: 0 E, 1 S, 2 W, 3 N, 4 SE, 5 SW, 6 NW, 7 NE.
/// Straight directions come first, which also fixes the order in which A* looks at neighbours.</para>
/// <para>Speed: the terrain part of the rules is evaluated once into a byte of allowed directions per tile (with the
/// height layer, 2 bytes per tile: 8 MiB at 2048²). A blocker can only remove tiles, so at query time it only clears
/// bits: the step into a blocked neighbour, and for a blocked straight neighbour also the two diagonals past it.</para>
/// <para>Raise (M4, ADR 0014, <c>docs/research/siege-walls.md</c>): <see cref="SetRaise"/> adds 0..3 height steps to a tile
/// on top of the terrain (a wall or a tower 2, wall stairs and a standing assault ladder 1) and recomputes the masks of the
/// tile and its eight neighbours, the only masks that read its height. The cliff rule then does the rest: the top of a
/// wall is a surface one walks along, the ground next to it is two steps below. The raise is derived state (from
/// buildings and ladders), never saved; the owner tells the connectivity map (<see cref="Pathfinder.SetRaise"/>).</para>
/// </remarks>
public sealed class PassabilityGrid
{
    /// <summary>Largest height difference a single step can climb or descend; 2 or more is a cliff (B2).</summary>
    public const int MaxClimb = 1;

    /// <summary>Number of step directions.</summary>
    public const int DirectionCount = 8;

    /// <summary>Static value of a tile that terrain makes impassable.</summary>
    private const byte Impassable = 0xFF;

    private static readonly int[] _dx = [1, 0, -1, 0, 1, -1, -1, 1];
    private static readonly int[] _dy = [0, 1, 0, -1, 1, 1, -1, -1];

    // Bits a blocked neighbour in direction d removes: the step itself and, for a straight one, the diagonals past it.
    private static readonly int[] _blockedNeighbourBits =
    [
        (1 << 0) | (1 << 4) | (1 << 7),
        (1 << 1) | (1 << 4) | (1 << 5),
        (1 << 2) | (1 << 5) | (1 << 6),
        (1 << 3) | (1 << 6) | (1 << 7),
        1 << 4,
        1 << 5,
        1 << 6,
        1 << 7,
    ];

    // Height step 0..3 per tile (rivers keep their land height), or Impassable for water.
    private readonly byte[] _static;

    // Allowed directions per tile by the terrain and the raise.
    private readonly byte[] _staticMask;

    // Raise in steps per raised tile index (absent: 0); shared with the twin grids of the other path sides.
    private readonly Dictionary<int, int> _raises;
    private readonly ITileBlocker _blocker;
    private readonly bool _hasBlocker;
    private readonly ITileCost _cost;
    private readonly bool _uniformCost;
    private readonly int[] _indexOffsets;

    /// <summary>Builds the static layers from <paramref name="terrain"/> (two bytes per tile).</summary>
    /// <param name="terrain">Generated terrain; only its heights and features are read, once.</param>
    /// <param name="blocker">Dynamic blocking layer; <see cref="NoTileBlocker"/> when null.</param>
    /// <param name="cost">Tile costs; <see cref="UniformTileCost"/> when null.</param>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ITileCost.MinCost"/> is outside <see cref="PathCosts.MinTileCost"/>..<see cref="PathCosts.MaxTileCost"/>.</exception>
    public PassabilityGrid(TerrainMap terrain, ITileBlocker? blocker = null, ITileCost? cost = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        _blocker = blocker ?? NoTileBlocker.Instance;
        _hasBlocker = _blocker is not NoTileBlocker;
        _cost = cost ?? UniformTileCost.Instance;
        _uniformCost = _cost is UniformTileCost;
        int minCost = _cost.MinCost;
        if (minCost < PathCosts.MinTileCost || minCost > PathCosts.MaxTileCost)
        {
            throw new ArgumentOutOfRangeException(nameof(cost), minCost, $"Minimum tile cost must be {PathCosts.MinTileCost}..{PathCosts.MaxTileCost}.");
        }

        Size = terrain.Size;
        _indexOffsets = new int[DirectionCount];
        for (int d = 0; d < DirectionCount; d++)
        {
            _indexOffsets[d] = (_dy[d] * Size) + _dx[d];
        }

        _raises = [];
        _static = new byte[terrain.TileCount];
        ReadOnlySpan<byte> heights = terrain.Heights;
        ReadOnlySpan<TileFeatures> features = terrain.Features;
        for (int i = 0; i < _static.Length; i++)
        {
            _static[i] = (features[i] & TileFeatures.Water) != 0 ? Impassable : heights[i];
        }

        _staticMask = new byte[terrain.TileCount];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                _staticMask[(y * Size) + x] = (byte)ComputeStaticMask(x, y);
            }
        }
    }

    /// <summary>
    /// A twin of <paramref name="shared"/> with another cost layer (ADR 0014 b: the two path sides differ only in the
    /// cost of gates): it shares the terrain, the masks, the raise and the blocker, so a <see cref="SetRaise"/> on either
    /// changes both, and its connectivity is the same.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ITileCost.MinCost"/> is outside <see cref="PathCosts.MinTileCost"/>..<see cref="PathCosts.MaxTileCost"/>.</exception>
    internal PassabilityGrid(PassabilityGrid shared, ITileCost cost)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(cost);
        int minCost = cost.MinCost;
        if (minCost < PathCosts.MinTileCost || minCost > PathCosts.MaxTileCost)
        {
            throw new ArgumentOutOfRangeException(nameof(cost), minCost, $"Minimum tile cost must be {PathCosts.MinTileCost}..{PathCosts.MaxTileCost}.");
        }

        Size = shared.Size;
        _indexOffsets = shared._indexOffsets;
        _static = shared._static;
        _staticMask = shared._staticMask;
        _raises = shared._raises;
        _blocker = shared._blocker;
        _hasBlocker = shared._hasBlocker;
        _cost = cost;
        _uniformCost = cost is UniformTileCost;
    }

    /// <summary>
    /// A twin of <paramref name="shared"/> with the same costs and another blocker (iteration 2, Б5: the grid of a side with the
    /// other side's whole gates shut, <see cref="GateMode.Closed"/>): it shares the terrain, the masks and the raise, so its
    /// connectivity differs only where <paramref name="blocker"/> blocks more. <paramref name="blocker"/> must block at least
    /// what the blocker of <paramref name="shared"/> blocks.
    /// </summary>
    internal PassabilityGrid(PassabilityGrid shared, ITileBlocker blocker)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(blocker);
        Size = shared.Size;
        _indexOffsets = shared._indexOffsets;
        _static = shared._static;
        _staticMask = shared._staticMask;
        _raises = shared._raises;
        _blocker = blocker;
        _hasBlocker = true;
        _cost = shared._cost;
        _uniformCost = shared._uniformCost;
    }

    /// <summary>The blocking layer of this grid (a twin with more blocked tiles wraps it).</summary>
    internal ITileBlocker Blocker => _blocker;

    /// <summary>Side of the square map in tiles.</summary>
    public int Size { get; }

    /// <summary>Number of raised tiles (<see cref="SetRaise"/>).</summary>
    public int RaisedTiles => _raises.Count;

    /// <summary>Number of tiles.</summary>
    public int TileCount => _static.Length;

    /// <summary>
    /// Lower bound of a straight step's cost right now (<see cref="ITileCost.MinCost"/>; <see cref="PathCosts.Straight"/>
    /// while the costs are uniform); the heuristic uses it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The cost layer reports a minimum outside <see cref="PathCosts.MinTileCost"/>..<see cref="PathCosts.MaxTileCost"/>.</exception>
    public int MinStraightCost
    {
        get
        {
            if (HasUniformCost)
            {
                return PathCosts.Straight;
            }

            int min = _cost.MinCost;
            return min is >= PathCosts.MinTileCost and <= PathCosts.MaxTileCost
                ? min
                : throw new InvalidOperationException($"Minimum tile cost {min} is outside {PathCosts.MinTileCost}..{PathCosts.MaxTileCost}.");
        }
    }

    /// <summary>Lower bound of a diagonal step's cost right now.</summary>
    public int MinDiagonalCost => PathCosts.Diagonal(MinStraightCost);

    /// <summary>True while every tile costs <see cref="PathCosts.Straight"/> (no cost layer, or one that is <see cref="ITileCost.IsUniform"/> now).</summary>
    public bool HasUniformCost => _uniformCost || _cost.IsUniform;

    /// <summary>The rectangle outside which every tile costs at least <see cref="PathCosts.Straight"/> (<see cref="ITileCost.CheapArea"/>); empty while the costs are uniform.</summary>
    public TileArea CheapArea => HasUniformCost ? TileArea.None : _cost.CheapArea;

    /// <summary>X offset of direction <paramref name="direction"/> (0..7).</summary>
    public static int DirectionX(int direction) => _dx[direction];

    /// <summary>Y offset of direction <paramref name="direction"/> (0..7).</summary>
    public static int DirectionY(int direction) => _dy[direction];

    /// <summary>True for the diagonal directions 4..7.</summary>
    public static bool IsDiagonal(int direction) => direction >= 4;

    /// <summary>True when the tile is on the map.</summary>
    public bool Contains(int x, int y) => (uint)x < (uint)Size && (uint)y < (uint)Size;

    /// <summary>Index of tile (<paramref name="x"/>, <paramref name="y"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is outside the map.</exception>
    public int Index(int x, int y)
    {
        if (!Contains(x, y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"Tile ({x}, {y}) is outside the {Size}x{Size} map.");
        }

        return (y * Size) + x;
    }

    /// <summary>Column of tile <paramref name="index"/>.</summary>
    public int XOf(int index) => index % Size;

    /// <summary>Row of tile <paramref name="index"/>.</summary>
    public int YOf(int index) => index / Size;

    /// <summary>True when the index is a tile of the map.</summary>
    public bool ContainsIndex(int index) => (uint)index < (uint)_static.Length;

    /// <summary>Raise of tile (<paramref name="x"/>, <paramref name="y"/>) in height steps (0 when not raised or off the map).</summary>
    public int RaiseAt(int x, int y) => Contains(x, y) && _raises.TryGetValue((y * Size) + x, out int raise) ? raise : 0;

    /// <summary>Height steps of the tile one stands on: the terrain plus the raise; -1 for water and off the map.</summary>
    public int HeightAt(int x, int y) => StaticHeight(x, y);

    /// <summary>
    /// Sets the raise of tile (<paramref name="x"/>, <paramref name="y"/>) to <paramref name="steps"/> (0..<see cref="MaxRaise"/>)
    /// and recomputes the masks of the tile and its eight neighbours. False (nothing changes) when it already has that raise.
    /// The caller tells the connectivity map (<see cref="Pathfinder.SetRaise"/> does both).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is off the map or the steps are outside 0..<see cref="MaxRaise"/>.</exception>
    public bool SetRaise(int x, int y, int steps)
    {
        int index = Index(x, y);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(steps, MaxRaise);
        int old = _raises.TryGetValue(index, out int raise) ? raise : 0;
        if (old == steps)
        {
            return false;
        }

        if (steps == 0)
        {
            _raises.Remove(index);
        }
        else
        {
            _raises[index] = steps;
        }

        for (int ty = y - 1; ty <= y + 1; ty++)
        {
            for (int tx = x - 1; tx <= x + 1; tx++)
            {
                if (Contains(tx, ty))
                {
                    _staticMask[(ty * Size) + tx] = (byte)ComputeStaticMask(tx, ty);
                }
            }
        }

        return true;
    }

    /// <summary>Largest raise of a tile in height steps.</summary>
    public const int MaxRaise = 3;

    /// <summary>
    /// Recomputes the mask of every tile from the terrain and the raise (tests compare it with the masks the
    /// <see cref="SetRaise"/> updates left, ADR 0014 risk 3).
    /// </summary>
    internal void RecomputeAllMasks()
    {
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                _staticMask[(y * Size) + x] = (byte)ComputeStaticMask(x, y);
            }
        }
    }

    /// <summary>True when the tile is on the map, not water and not blocked (a river tile is passable).</summary>
    public bool IsPassable(int x, int y) => Contains(x, y) && _static[(y * Size) + x] != Impassable && !IsBlockedAt(x, y);

    /// <summary>True when the tile is on the map, not water and not blocked (a river tile is passable).</summary>
    public bool IsPassable(int index) => ContainsIndex(index) && IsPassable(index % Size, index / Size);

    /// <summary>True when a step from (<paramref name="x"/>, <paramref name="y"/>) in <paramref name="direction"/> (0..7) is allowed.</summary>
    public bool CanStep(int x, int y, int direction)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)direction, (uint)DirectionCount, nameof(direction));
        return (StepMask(x, y) & (1 << direction)) != 0;
    }

    /// <summary>
    /// Bit <c>d</c> is set when the step from (<paramref name="x"/>, <paramref name="y"/>) in direction <c>d</c> is
    /// allowed (see the class remarks). Zero for an impassable or off-map tile.
    /// </summary>
    public int StepMask(int x, int y) => Contains(x, y) ? StepMaskAt((y * Size) + x, x, y) : 0;

    /// <summary>Like <see cref="StepMask"/> but only the four straight directions (bits 0..3).</summary>
    public int StraightStepMask(int x, int y) => StepMask(x, y) & 0b1111;

    /// <summary>Straight-step cost of entering tile (<paramref name="x"/>, <paramref name="y"/>) from <see cref="ITileCost"/>.</summary>
    /// <exception cref="InvalidOperationException">The cost provider returned a value outside <see cref="MinStraightCost"/>..<see cref="PathCosts.MaxTileCost"/>.</exception>
    public int TileCost(int x, int y) => HasUniformCost ? PathCosts.Straight : CheckedCost(x, y, MinStraightCost);

    /// <summary>Cost of the step into (<paramref name="x"/>, <paramref name="y"/>): the tile cost, or its diagonal for a diagonal step.</summary>
    public int StepCost(int x, int y, bool diagonal)
    {
        int cost = TileCost(x, y);
        return diagonal ? PathCosts.Diagonal(cost) : cost;
    }

    /// <summary>
    /// <see cref="StepCost"/> for a search that already read <paramref name="minCost"/> (<see cref="MinStraightCost"/>)
    /// and knows the costs are not uniform: one call into the cost layer per step.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int StepCost(int x, int y, bool diagonal, int minCost)
    {
        int cost = _cost.GetCost(x, y);
        if ((uint)(cost - minCost) > (uint)(PathCosts.MaxTileCost - minCost))
        {
            ThrowCostOutOfRange(x, y, cost, minCost);
        }

        return diagonal ? PathCosts.Diagonal(cost) : cost;
    }

    /// <summary>
    /// The straight directions (bits 0..3) in which a walker may jump down from the on-map tile <paramref name="index"/> at
    /// (<paramref name="x"/>, <paramref name="y"/>) by <paramref name="drops"/> (iteration 2, Б5, 03_combat_design §7.3): only off a
    /// raised tile (a wall, a tower, stairs, a ladder's foot), onto a passable straight neighbour that lies more than
    /// <see cref="MaxClimb"/> and at most <see cref="DropRule.MaxDrop"/> height steps lower. A drop is one way: the step back up stays
    /// a cliff, so a drop never joins two components of the connectivity map (it links them one way, <see cref="Pathfinder"/>).
    /// Zero while the rule allows no drops or the tile is not raised.
    /// </summary>
    internal int DropMaskAt(int index, int x, int y, in DropRule drops)
    {
        if (!drops.Enabled || _raises.Count == 0 || !_raises.ContainsKey(index) || _static[index] == Impassable || IsBlockedAt(x, y))
        {
            return 0;
        }

        int height = StaticHeight(x, y);
        int mask = 0;
        for (int d = 0; d < 4; d++)
        {
            int nx = x + _dx[d];
            int ny = y + _dy[d];
            int below = StaticHeight(nx, ny);
            int fall = height - below;
            if (below >= 0 && fall > MaxClimb && fall <= drops.MaxDrop && !IsBlockedAt(nx, ny))
            {
                mask |= 1 << d;
            }
        }

        return mask;
    }

    /// <summary>True when the step from tile <paramref name="from"/> to its straight neighbour <paramref name="to"/> is a jump down by <paramref name="drops"/> (<see cref="DropMaskAt"/>).</summary>
    public bool IsDrop(int from, int to, in DropRule drops)
    {
        if (!drops.Enabled || !ContainsIndex(from) || !ContainsIndex(to))
        {
            return false;
        }

        int x = from % Size;
        int y = from / Size;
        int mask = DropMaskAt(from, x, y, drops);
        for (int d = 0; d < 4 && mask != 0; d++)
        {
            if ((mask & (1 << d)) != 0 && to == from + _indexOffsets[d] && Contains(x + _dx[d], y + _dy[d]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The raised tiles (any raise above 0), in ascending index order.</summary>
    internal int[] RaisedTileIndices()
    {
        int[] tiles = [.. _raises.Keys];
        Array.Sort(tiles);
        return tiles;
    }

    /// <summary>Lower bound of the cost from tile (<paramref name="ax"/>, <paramref name="ay"/>) to (<paramref name="bx"/>, <paramref name="by"/>).</summary>
    public int Heuristic(int ax, int ay, int bx, int by) => PathCosts.Octile(bx - ax, by - ay, MinStraightCost, MinDiagonalCost);

    /// <summary>Index offset of direction <paramref name="direction"/> on this map.</summary>
    internal int IndexOffset(int direction) => _indexOffsets[direction];

    /// <summary><see cref="StepMask"/> of an on-map tile given by its index and coordinates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int StepMaskAt(int index, int x, int y)
    {
        int mask = _staticMask[index];
        return _hasBlocker && mask != 0 ? RemoveBlocked(x, y, mask) : mask;
    }

    private int RemoveBlocked(int x, int y, int mask)
    {
        if (_blocker.IsBlocked(x, y))
        {
            return 0;
        }

        for (int d = 0; d < DirectionCount; d++)
        {
            if ((mask & (1 << d)) != 0 && _blocker.IsBlocked(x + _dx[d], y + _dy[d]))
            {
                mask &= ~_blockedNeighbourBits[d];
            }
        }

        return mask;
    }

    private bool IsBlockedAt(int x, int y) => _hasBlocker && _blocker.IsBlocked(x, y);

    private int CheckedCost(int x, int y, int minCost)
    {
        int cost = _cost.GetCost(x, y);
        if (cost < minCost || cost > PathCosts.MaxTileCost)
        {
            ThrowCostOutOfRange(x, y, cost, minCost);
        }

        return cost;
    }

    private static void ThrowCostOutOfRange(int x, int y, int cost, int minCost) =>
        throw new InvalidOperationException($"Tile cost {cost} at ({x}, {y}) is outside {minCost}..{PathCosts.MaxTileCost}.");

    private int ComputeStaticMask(int x, int y)
    {
        int c = StaticHeight(x, y);
        if (c < 0)
        {
            return 0;
        }

        int e = StaticHeight(x + 1, y);
        int s = StaticHeight(x, y + 1);
        int w = StaticHeight(x - 1, y);
        int n = StaticHeight(x, y - 1);
        int mask = (Joins(c, e) ? 1 : 0) | (Joins(c, s) ? 2 : 0) | (Joins(c, w) ? 4 : 0) | (Joins(c, n) ? 8 : 0);
        if ((mask & 0b0011) == 0b0011 && DiagonalJoins(c, e, s, StaticHeight(x + 1, y + 1)))
        {
            mask |= 1 << 4;
        }

        if ((mask & 0b0110) == 0b0110 && DiagonalJoins(c, w, s, StaticHeight(x - 1, y + 1)))
        {
            mask |= 1 << 5;
        }

        if ((mask & 0b1100) == 0b1100 && DiagonalJoins(c, w, n, StaticHeight(x - 1, y - 1)))
        {
            mask |= 1 << 6;
        }

        if ((mask & 0b1001) == 0b1001 && DiagonalJoins(c, e, n, StaticHeight(x + 1, y - 1)))
        {
            mask |= 1 << 7;
        }

        return mask;
    }

    // Height step of a tile the terrain lets one stand on, with its raise; -1 for water and off-map.
    private int StaticHeight(int x, int y)
    {
        if (!Contains(x, y))
        {
            return -1;
        }

        int index = (y * Size) + x;
        byte value = _static[index];
        if (value == Impassable)
        {
            return -1;
        }

        return _raises.Count != 0 && _raises.TryGetValue(index, out int raise) ? value + raise : value;
    }

    private static bool Joins(int a, int b) => a >= 0 && b >= 0 && Math.Abs(a - b) <= MaxClimb;

    // c is the start, a and b the two side tiles, d the diagonal target; c-a and c-b are already known to join.
    private static bool DiagonalJoins(int c, int a, int b, int d) => Joins(a, d) && Joins(b, d) && Joins(c, d);
}
