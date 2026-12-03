namespace Game.World;

/// <summary>One cell of the street atlas: its id, place and size of a frame, the frame's pixel on the ground point, frame count and time.</summary>
/// <param name="Id">Art id (<c>child_run_v1</c>).</param>
/// <param name="X">Left edge of the first frame in the atlas.</param>
/// <param name="Y">Top edge in the atlas.</param>
/// <param name="Width">Width of one frame; frames 1.. lie to the right of the first.</param>
/// <param name="Height">Height of a frame.</param>
/// <param name="OriginX">The frame's pixel (x) on the ground point.</param>
/// <param name="OriginY">The frame's pixel (y) on the ground point.</param>
/// <param name="Frames">Frame count.</param>
/// <param name="FrameMs">Milliseconds per frame (0 for a still cell).</param>
public readonly record struct StreetCell(string Id, int X, int Y, int Width, int Height, int OriginX, int OriginY, int Frames, int FrameMs);

/// <summary>
/// The layout of the street atlas <c>src/Game/art/atlas_street.png</c> (VIS-16, «улица живёт»): children at play, the town dog,
/// sheep and a pig in their pens, the pen's fence, a barrow pushed along a trail and a horse cart on a road. Shared by
/// <c>tools/ArtGen</c> (which draws it) and the game (which cuts the cells). Plain C# without Godot. The atlas is kept out of
/// <c>data/art/atlas.json</c> on purpose: the street is only the view, and the table is part of the content hash. Cells are
/// shelf-packed in the order of <see cref="Specs"/>, <see cref="Width"/> pixels wide: adding a cell at the end never moves the others.
/// Every cell is drawn facing right; the game mirrors it for the other way.
/// </summary>
public static class StreetAtlasLayout
{
    /// <summary>Path of the atlas under <c>src/Game/</c>.</summary>
    public const string ResourcePath = "art/atlas_street.png";

    /// <summary>Atlas id of the cells.</summary>
    public const string AtlasId = "street";

    /// <summary>Width of the atlas.</summary>
    public const int Width = 512;

    /// <summary>Looks of a child (tunic and hair).</summary>
    public const int ChildVariants = 3;

    /// <summary>Looks of a sheep (white, black-faced).</summary>
    public const int SheepVariants = 2;

    /// <summary>Loads of a barrow (logs, sacks).</summary>
    public const int BarrowVariants = 2;

    /// <summary>Loads of a cart (hay, barrels).</summary>
    public const int CartVariants = 2;

    /// <summary>Id of a child running, by look: <c>child_run_v0</c>.</summary>
    public const string ChildRun = "child_run_v";

    /// <summary>Id of a child standing and bouncing, by look.</summary>
    public const string ChildIdle = "child_idle_v";

    /// <summary>Id of the dog trotting.</summary>
    public const string DogTrot = "dog_trot";

    /// <summary>Id of the dog sitting and wagging.</summary>
    public const string DogSit = "dog_sit";

    /// <summary>Id of the dog barking.</summary>
    public const string DogBark = "dog_bark";

    /// <summary>Id of a sheep grazing, by look.</summary>
    public const string Sheep = "sheep_v";

    /// <summary>Id of the pig rooting.</summary>
    public const string Pig = "pig";

    /// <summary>Id of the back half of a pen's fence (its origin is the pen's top corner).</summary>
    public const string PenBack = "pen_back";

    /// <summary>Id of the front half of a pen's fence (its origin is the pen's bottom corner).</summary>
    public const string PenFront = "pen_front";

    /// <summary>Id of a resident pushing a barrow, by load.</summary>
    public const string Barrow = "barrow_v";

    /// <summary>Id of a horse cart, by load.</summary>
    public const string Cart = "cart_v";

    /// <summary>Tiles on a side of a pen (a pen covers 2×2 tiles).</summary>
    public const int PenTiles = 2;

    /// <summary>Width of a pen cell: the 2×2 diamond (64 px) with a post's width to spare on each side.</summary>
    public const int PenWidth = 68;

    /// <summary>Height of a pen cell: the diamond (32 px) and the posts above its top corner.</summary>
    public const int PenHeight = 48;

    /// <summary>The pen diamond's centre in the cell.</summary>
    public const int PenCentreX = 34;

    /// <summary>The pen diamond's centre in the cell.</summary>
    public const int PenCentreY = 26;

    private static readonly Dictionary<string, int> _index = [];

    static StreetAtlasLayout()
    {
        List<(string Id, int W, int H, int Ox, int Oy, int Frames, int Ms)> specs = [];
        for (int v = 0; v < ChildVariants; v++)
        {
            specs.Add((ChildRun + v, 32, 32, 16, 24, 4, 110));
        }

        for (int v = 0; v < ChildVariants; v++)
        {
            specs.Add((ChildIdle + v, 32, 32, 16, 24, 2, 380));
        }

        specs.Add((DogTrot, 32, 32, 16, 24, 4, 100));
        specs.Add((DogSit, 32, 32, 16, 24, 2, 320));
        specs.Add((DogBark, 32, 32, 16, 24, 2, 150));
        for (int v = 0; v < SheepVariants; v++)
        {
            specs.Add((Sheep + v, 32, 32, 16, 24, 4, 520));
        }

        specs.Add((Pig, 32, 32, 16, 24, 4, 440));
        specs.Add((PenBack, PenWidth, PenHeight, PenCentreX, PenCentreY - 16, 1, 0));
        specs.Add((PenFront, PenWidth, PenHeight, PenCentreX, PenCentreY + 16, 1, 0));
        for (int v = 0; v < BarrowVariants; v++)
        {
            specs.Add((Barrow + v, 48, 32, 24, 26, 4, 140));
        }

        for (int v = 0; v < CartVariants; v++)
        {
            specs.Add((Cart + v, 64, 48, 30, 40, 4, 150));
        }

        List<StreetCell> cells = [];
        int cx = 0, cy = 0, shelf = 0;
        foreach ((string id, int w, int h, int ox, int oy, int frames, int ms) in specs)
        {
            int span = w * frames;
            if (cx + span > Width)
            {
                cx = 0;
                cy += shelf;
                shelf = 0;
            }

            _index.Add(id, cells.Count);
            cells.Add(new StreetCell(id, cx, cy, w, h, ox, oy, frames, frames > 1 ? ms : 0));
            cx += span;
            shelf = Math.Max(shelf, h);
        }

        Cells = cells;
        Height = cy + shelf;
    }

    /// <summary>Every cell, in atlas order.</summary>
    public static IReadOnlyList<StreetCell> Cells { get; }

    /// <summary>Height of the atlas.</summary>
    public static int Height { get; }

    /// <summary>True when the atlas has a cell <paramref name="id"/>.</summary>
    public static bool Has(string id) => _index.ContainsKey(id);

    /// <summary>The cell <paramref name="id"/>; throws when there is none (a typo is a bug, not data).</summary>
    public static StreetCell Cell(string id) =>
        _index.TryGetValue(id, out int i) ? Cells[i] : throw new KeyNotFoundException($"No cell '{id}' in the street atlas.");
}
