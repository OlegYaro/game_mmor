namespace Game.World;

/// <summary>
/// Keeps the drawn bodies of the two sides of a fight apart (iteration 2, Б3, 03_combat_design §2.1): every creature shown — a
/// resident, an enemy fighter, the hero — is put in once a frame with the point its feet are drawn at (the tile, its place in the
/// tile, the lunge and the recoil of a blow already in) and its side; <see cref="Solve"/> then pushes every pair of different sides
/// closer than <see cref="MinGap"/> apart, half each way, so no orc is drawn into a guard. Creatures of one side are left where
/// they are (their places in a tile are <see cref="LifeMath.CrowdPlacer"/>'s). Without Godot so the tests can drive it; view only:
/// nothing here touches the simulation, and no position goes back to Core.
/// </summary>
public sealed class CrowdSolver
{
    /// <summary>Least distance in pixels between the drawn feet of two creatures of different sides.</summary>
    public const float MinGap = 6f;

    /// <summary>Rounds of pushing per solve (a crowd of three or four in contact settles within them).</summary>
    public const int Passes = 6;

    // A body pushed this far over the gap still sits within the searched neighbourhood (two cells of MinGap each way).
    private const int SearchCells = 2;
    private const float Slack = 0.05f;

    private float[] _x = new float[64];
    private float[] _y = new float[64];
    private float[] _startX = new float[64];
    private float[] _startY = new float[64];
    private int[] _side = new int[64];
    private long[] _keys = new long[64];
    private int[] _order = new int[64];

    /// <summary>Bodies put in since <see cref="Begin"/>.</summary>
    public int Count { get; private set; }

    /// <summary>
    /// Least distance between two bodies of different sides after the last <see cref="Solve"/>, among the pairs closer than twice
    /// <see cref="MinGap"/>; <see cref="float.PositiveInfinity"/> when no such pair stood that close.
    /// </summary>
    public float LastMinGap { get; private set; } = float.PositiveInfinity;

    /// <summary>Starts a frame: no bodies.</summary>
    public void Begin() => Count = 0;

    /// <summary>Puts in a body whose feet are drawn at (<paramref name="x"/>, <paramref name="y"/>) on <paramref name="side"/>; returns its index.</summary>
    public int Add(float x, float y, int side)
    {
        if (Count == _x.Length)
        {
            int size = Count * 2;
            Array.Resize(ref _x, size);
            Array.Resize(ref _y, size);
            Array.Resize(ref _startX, size);
            Array.Resize(ref _startY, size);
            Array.Resize(ref _side, size);
            Array.Resize(ref _keys, size);
            Array.Resize(ref _order, size);
        }

        _x[Count] = x;
        _y[Count] = y;
        _startX[Count] = x;
        _startY[Count] = y;
        _side[Count] = side;
        return Count++;
    }

    /// <summary>The push in pixels <see cref="Solve"/> gave body <paramref name="index"/> (0 when it stands clear).</summary>
    public (float X, float Y) PushOf(int index) => (_x[index] - _startX[index], _y[index] - _startY[index]);

    /// <summary>Where body <paramref name="index"/> is drawn after <see cref="Solve"/>.</summary>
    public (float X, float Y) PositionOf(int index) => (_x[index], _y[index]);

    /// <summary>Pushes the bodies of different sides apart to at least <see cref="MinGap"/>; same-side bodies only move when pushed.</summary>
    public void Solve()
    {
        for (int pass = 0; pass < Passes; pass++)
        {
            Index();
            if (!PushPass())
            {
                break;
            }
        }

        Index();
        LastMinGap = MeasureGap();
    }

    // Sorts the bodies by their grid cell of MinGap so the neighbours of a cell are found by a binary search.
    private void Index()
    {
        for (int i = 0; i < Count; i++)
        {
            _keys[i] = KeyOf(Cell(_x[i]), Cell(_y[i]));
            _order[i] = i;
        }

        Array.Sort(_keys, _order, 0, Count);
    }

    // One round: every close pair of different sides moves apart, half each way; true when anything moved.
    private bool PushPass()
    {
        bool moved = false;
        for (int i = 0; i < Count; i++)
        {
            int cx = Cell(_x[i]);
            int cy = Cell(_y[i]);
            for (int dx = -SearchCells; dx <= SearchCells; dx++)
            {
                for (int dy = -SearchCells; dy <= SearchCells; dy++)
                {
                    long key = KeyOf(cx + dx, cy + dy);
                    for (int k = First(key); k < Count && _keys[k] == key; k++)
                    {
                        int j = _order[k];
                        if (j <= i || _side[j] == _side[i])
                        {
                            continue;
                        }

                        moved |= Separate(i, j);
                    }
                }
            }
        }

        return moved;
    }

    private bool Separate(int i, int j)
    {
        float ux = _x[j] - _x[i];
        float uy = _y[j] - _y[i];
        float distance = MathF.Sqrt((ux * ux) + (uy * uy));
        if (distance >= MinGap)
        {
            return false;
        }

        if (distance < 0.001f)
        {
            // Drawn on one point: apart along a direction of their own (a hash of the pair, never a random generator).
            double angle = 2 * Math.PI * (LifeMath.Hash((i * 7919) + j, 6) % 360) / 360.0;
            ux = (float)Math.Cos(angle);
            uy = (float)Math.Sin(angle);
            distance = 0f;
        }
        else
        {
            ux /= distance;
            uy /= distance;
        }

        float half = ((MinGap - distance) / 2f) + Slack;
        _x[i] -= ux * half;
        _y[i] -= uy * half;
        _x[j] += ux * half;
        _y[j] += uy * half;
        return true;
    }

    private float MeasureGap()
    {
        float least = float.PositiveInfinity;
        for (int i = 0; i < Count; i++)
        {
            int cx = Cell(_x[i]);
            int cy = Cell(_y[i]);
            for (int dx = -SearchCells; dx <= SearchCells; dx++)
            {
                for (int dy = -SearchCells; dy <= SearchCells; dy++)
                {
                    long key = KeyOf(cx + dx, cy + dy);
                    for (int k = First(key); k < Count && _keys[k] == key; k++)
                    {
                        int j = _order[k];
                        if (j <= i || _side[j] == _side[i])
                        {
                            continue;
                        }

                        float ux = _x[j] - _x[i];
                        float uy = _y[j] - _y[i];
                        float distance = MathF.Sqrt((ux * ux) + (uy * uy));
                        if (distance < 2 * MinGap)
                        {
                            least = Math.Min(least, distance);
                        }
                    }
                }
            }
        }

        return least;
    }

    // The first sorted position with a key not below key.
    private int First(long key)
    {
        int lo = 0;
        int hi = Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (_keys[mid] < key)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    private static int Cell(float value) => (int)MathF.Floor(value / MinGap);

    private static long KeyOf(int cx, int cy) => ((long)cx << 32) + cy;
}
