using Core.Determinism;
using Core.WorldGen;

namespace Core.Loot;

/// <summary>
/// Which points of interest of the map have been opened (K1, format v9). The points themselves are part of the generated
/// map (<see cref="WorldMap.PointsOfInterest"/>, ordered by row, then column, so their tile indices ascend); this layer
/// only holds the opened flag of each. Part of the state: saved as the opened tiles and hashed (subsystem
/// <see cref="Sim.Simulation.PoisHashName"/>).
/// </summary>
public sealed class PoiStates : IStateHashable
{
    private readonly IReadOnlyList<PointOfInterest> _points;
    private readonly int[] _tiles;
    private readonly bool[] _opened;

    /// <summary>Creates the layer over the points of <paramref name="map"/>, none opened.</summary>
    public PoiStates(WorldMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        Size = map.Size;
        _points = map.PointsOfInterest;
        _tiles = _points.Select(p => (p.Y * map.Size) + p.X).ToArray();
        _opened = new bool[_points.Count];
        for (int i = 1; i < _tiles.Length; i++)
        {
            if (_tiles[i] <= _tiles[i - 1])
            {
                throw new ArgumentException("Points of interest must be ordered by row, then column, one per tile.", nameof(map));
            }
        }
    }

    /// <summary>Side of the map in tiles.</summary>
    public int Size { get; }

    /// <summary>Number of points of interest on the map.</summary>
    public int Count => _points.Count;

    /// <summary>Number of opened points.</summary>
    public int OpenedCount { get; private set; }

    /// <summary>The point with index <paramref name="index"/> (the order of <see cref="WorldMap.PointsOfInterest"/>).</summary>
    public PointOfInterest Get(int index) => _points[index];

    /// <summary>True when the point with index <paramref name="index"/> has been opened.</summary>
    public bool IsOpened(int index) => _opened[index];

    /// <summary>The index of the point on tile (<paramref name="x"/>, <paramref name="y"/>); false when there is none.</summary>
    public bool TryFind(int x, int y, out int index)
    {
        index = -1;
        if ((uint)x >= (uint)Size || (uint)y >= (uint)Size)
        {
            return false;
        }

        int found = Array.BinarySearch(_tiles, (y * Size) + x);
        if (found < 0)
        {
            return false;
        }

        index = found;
        return true;
    }

    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) holds a point that has been opened.</summary>
    public bool IsOpenedAt(int x, int y) => TryFind(x, y, out int index) && _opened[index];

    /// <summary>The tile indices (<c>y * size + x</c>) of the opened points, ascending: the saved form.</summary>
    public int[] CopyOpenedTiles()
    {
        var tiles = new int[OpenedCount];
        int next = 0;
        for (int i = 0; i < _opened.Length; i++)
        {
            if (_opened[i])
            {
                tiles[next++] = _tiles[i];
            }
        }

        return tiles;
    }

    /// <summary>Writes the number of opened points, then their tile indices ascending.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(OpenedCount);
        for (int i = 0; i < _opened.Length; i++)
        {
            if (_opened[i])
            {
                writer.WriteInt32(_tiles[i]);
            }
        }
    }

    /// <summary>Marks the point with index <paramref name="index"/> opened; false when it already was.</summary>
    internal bool MarkOpened(int index)
    {
        if (_opened[index])
        {
            return false;
        }

        _opened[index] = true;
        OpenedCount++;
        return true;
    }

    /// <summary>Loads saved opened tiles into an empty layer.</summary>
    /// <exception cref="ArgumentException">A tile holds no point, or the tiles are not strictly ascending.</exception>
    internal void Load(IReadOnlyList<int> openedTiles)
    {
        ArgumentNullException.ThrowIfNull(openedTiles);
        int previous = -1;
        foreach (int tile in openedTiles)
        {
            int index = tile > previous ? Array.BinarySearch(_tiles, tile) : -1;
            if (index < 0)
            {
                throw new ArgumentException($"Opened tile {tile} holds no point of interest or is out of order.", nameof(openedTiles));
            }

            previous = tile;
            _opened[index] = true;
        }

        OpenedCount = openedTiles.Count;
    }
}
