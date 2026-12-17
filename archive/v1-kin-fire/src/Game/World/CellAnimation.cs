using Godot;

namespace Game.World;

/// <summary>
/// The four isometric directions a creature sprite faces (ADR 0010). On the map: <see cref="SE"/> is +x, <see cref="SW"/> +y,
/// <see cref="NE"/> −y and <see cref="NW"/> −x; on screen they are the four diagonals the names say.
/// </summary>
public enum Facing : byte
{
    /// <summary>Towards +x (screen down-right).</summary>
    SE = 0,

    /// <summary>Towards +y (screen down-left).</summary>
    SW = 1,

    /// <summary>Towards −y (screen up-right).</summary>
    NE = 2,

    /// <summary>Towards −x (screen up-left).</summary>
    NW = 3,
}

/// <summary>
/// Frame maths of animated atlas cells (ADR 0010): a cell with <see cref="AtlasCell.Frames"/> &gt; 1 has its frames side by side
/// to the right of <see cref="AtlasCell.Region"/>, each as wide, shown <see cref="AtlasCell.FrameMs"/> each. Pure functions.
/// </summary>
public static class CellAnimation
{
    /// <summary>Art id suffixes of the facings, indexed by <see cref="Facing"/> value.</summary>
    public static IReadOnlyList<string> FacingSuffixes { get; } = ["se", "sw", "ne", "nw"];

    /// <summary>Number of facings.</summary>
    public const int FacingCount = 4;

    /// <summary>
    /// The facing of a move or a look by (<paramref name="dx"/>, <paramref name="dy"/>) in map units: the larger axis wins. A
    /// diagonal (equal axes) keeps <paramref name="previous"/> when it is one of its two facings, so a diagonal walk does not
    /// flicker; no move keeps <paramref name="previous"/>.
    /// </summary>
    public static Facing FacingOf(long dx, long dy, Facing previous)
    {
        if (dx == 0 && dy == 0)
        {
            return previous;
        }

        Facing alongX = dx > 0 ? Facing.SE : Facing.NW;
        Facing alongY = dy > 0 ? Facing.SW : Facing.NE;
        long ax = Math.Abs(dx);
        long ay = Math.Abs(dy);
        if (ax != ay)
        {
            return ax > ay ? alongX : alongY;
        }

        return previous == alongY ? alongY : alongX;
    }

    /// <summary>The frame of <paramref name="cell"/> shown <paramref name="seconds"/> after its loop started (0 for a still cell).</summary>
    public static int FrameAt(AtlasCell cell, double seconds)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.Frames <= 1 || cell.FrameMs <= 0 || seconds <= 0)
        {
            return 0;
        }

        return (int)((long)(seconds * 1000.0) / cell.FrameMs % cell.Frames);
    }

    /// <summary>Tiles one pass of a walk cycle covers: the feet go through the whole loop every two steps.</summary>
    public const int WalkCycleTiles = 2;

    /// <summary>
    /// Speed scale of a walk <paramref name="cell"/> that keeps the feet in step with the movement: one pass over its frames
    /// covers <see cref="WalkCycleTiles"/> straight steps. A straight step lasts <c>stepTicks × 1000 / rate</c> ticks of
    /// <paramref name="tickSeconds"/> (<paramref name="rate"/>: progress units per tick, more when sprinting), so the scale is
    /// <c>loop seconds / (2 × step seconds)</c>; game speed ×2 or ×4 shortens <paramref name="tickSeconds"/> and speeds the feet up
    /// with the body. 1 for a still cell or a pace that is not positive.
    /// </summary>
    public static double WalkSpeedScale(AtlasCell cell, int stepTicks, int rate, double tickSeconds)
    {
        ArgumentNullException.ThrowIfNull(cell);
        double loop = LoopSeconds(cell);
        double stepSeconds = stepTicks * tickSeconds * 1000.0 / Math.Max(rate, 1);
        return loop <= 0 || stepSeconds <= 0 ? 1.0 : loop / (WalkCycleTiles * stepSeconds);
    }

    /// <summary>Seconds one pass over all frames of <paramref name="cell"/> takes (0 for a still cell).</summary>
    public static double LoopSeconds(AtlasCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.Frames <= 1 ? 0 : cell.Frames * cell.FrameMs / 1000.0;
    }

    /// <summary>The atlas rectangle of frame <paramref name="frame"/> of <paramref name="cell"/>.</summary>
    public static Rect2 FrameRegion(AtlasCell cell, int frame)
    {
        ArgumentNullException.ThrowIfNull(cell);
        Rect2I region = cell.Region;
        return new Rect2(region.Position.X + (region.Size.X * frame), region.Position.Y, region.Size.X, region.Size.Y);
    }

    /// <summary>
    /// Looks up the four facing cells <c>{prefix}_{se|sw|ne|nw}</c> into <paramref name="cells"/> (indexed by <see cref="Facing"/>).
    /// False when any is missing.
    /// </summary>
    public static bool TryGetFacingCells(AtlasTable table, string prefix, AtlasCell[] cells)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(cells);
        for (int f = 0; f < FacingCount; f++)
        {
            if (!table.TryGet($"{prefix}_{FacingSuffixes[f]}", out AtlasCell cell))
            {
                return false;
            }

            cells[f] = cell;
        }

        return true;
    }

    /// <summary>The atlas image an art cell lives in, loaded as a texture; null (with an error pushed) when it cannot be.</summary>
    public static Texture2D? LoadAtlas(AtlasTable table, string atlasId)
    {
        ArgumentNullException.ThrowIfNull(table);
        AtlasImage? image = table.Images.FirstOrDefault(i => i.Id == atlasId);
        Texture2D? texture = image is not null && ResourceLoader.Exists(image.ResourcePath) ? GD.Load<Texture2D>(image.ResourcePath) : null;
        if (texture is null)
        {
            GD.PushError($"The atlas image '{atlasId}' cannot be loaded.");
        }

        return texture;
    }
}

/// <summary>
/// Plays animated atlas cells on one <see cref="AtlasTexture"/> by moving its <see cref="AtlasTexture.Region"/> (ADR 0010). The
/// texture belongs to one sprite alone. <see cref="Play"/> switches the cell (the loop restarts, except between two running cells
/// of the same timing, such as the walk cells of two facings), <see cref="Advance"/> moves the clock on, scaled by
/// <see cref="SpeedScale"/>; the region is only written when the frame changes, and nothing is allocated after construction.
/// </summary>
public sealed class CellPlayer
{
    private bool _animate;
    private bool _loop = true;

    /// <summary>A player drawing on a new texture over <paramref name="atlas"/>.</summary>
    public CellPlayer(Texture2D atlas) => Texture = new AtlasTexture { Atlas = atlas };

    /// <summary>The texture the sprite shows.</summary>
    public AtlasTexture Texture { get; }

    /// <summary>The cell being played, or null before the first <see cref="Play"/>.</summary>
    public AtlasCell? Cell { get; private set; }

    /// <summary>The frame shown.</summary>
    public int Frame { get; private set; }

    /// <summary>Seconds since the cell started.</summary>
    public double Elapsed { get; private set; }

    /// <summary>
    /// How fast the clock runs against wall time (1: the cell's own <see cref="AtlasCell.FrameMs"/>). The creature layers set it
    /// from the walking pace (<see cref="CellAnimation.WalkSpeedScale"/>) and back to 1 for other cells.
    /// </summary>
    public double SpeedScale { get; set; } = 1.0;

    /// <summary>True once a one-shot pass (see <see cref="LoopSeconds"/>) is over.</summary>
    public bool Finished => Cell is not null && Elapsed >= CellAnimation.LoopSeconds(Cell);

    /// <summary>
    /// Shows <paramref name="cell"/>: animated from its first frame (or <paramref name="startSeconds"/> into its loop, so
    /// neighbours do not move in step, ADR 0018), or held on frame 0 when <paramref name="animate"/> is false. Without
    /// <paramref name="loop"/> the last frame stays once the pass is over. Playing the cell already shown only changes the hold
    /// flag (the loop runs on). Switching from a running looped cell to another running looped cell with the same frame count
    /// and frame time (a walk turning to a new facing) keeps the clock, so the cycle does not restart.
    /// </summary>
    public void Play(AtlasCell cell, bool animate, bool loop = true, double startSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (ReferenceEquals(cell, Cell))
        {
            if (_animate != animate)
            {
                _animate = animate;
                Elapsed = 0;
                Show(0);
            }

            return;
        }

        bool keepClock = Cell is not null && _animate && animate && _loop && loop && cell.Frames > 1
            && cell.Frames == Cell.Frames && cell.FrameMs == Cell.FrameMs;
        Cell = cell;
        _animate = animate;
        _loop = loop;
        Elapsed = keepClock ? Elapsed : animate && loop ? Math.Max(startSeconds, 0) : 0;
        Frame = -1;
        Show(CellAnimation.FrameAt(cell, Elapsed));
    }

    /// <summary>Moves the clock on by <paramref name="delta"/> seconds and shows the frame of that moment.</summary>
    public void Advance(double delta)
    {
        if (Cell is null || !_animate)
        {
            return;
        }

        Elapsed += Math.Max(delta, 0) * Math.Max(SpeedScale, 0);
        Show(!_loop && Finished ? Cell.Frames - 1 : CellAnimation.FrameAt(Cell, Elapsed));
    }

    private void Show(int frame)
    {
        if (frame != Frame && Cell is not null)
        {
            Frame = frame;
            Texture.Region = CellAnimation.FrameRegion(Cell, frame);
        }
    }
}
