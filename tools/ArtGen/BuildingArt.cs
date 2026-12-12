namespace ArtGen;

/// <summary>Footprint, level count and sprite headroom of one building; must stay in sync with data/buildings/buildings.json.</summary>
/// <param name="Id">Building id (the data file's <c>id</c>).</param>
/// <param name="Width">Footprint width in tiles.</param>
/// <param name="Height">Footprint height in tiles.</param>
/// <param name="Levels">Number of levels.</param>
/// <param name="Rise">Pixels above the footprint diamond reserved for the building body.</param>
public sealed record BuildingSpec(string Id, int Width, int Height, int Levels, int Rise);

/// <summary>
/// Building frames, four construction stages per level, all drawn on a transparent cell sized to the footprint, in one
/// medieval half-timbered (Fachwerk) style: cream plaster between dark timber posts, rails and diagonal braces on a stone
/// footing, pitched tile roofs drawn in courses with a ridge, shuttered windows, doors with a step, stone chimneys.
/// <para>
/// Frame size: width <c>32 * max(W, H)</c>, height <c>8 * (W + H) + Rise</c> (a tile is 32x16, so the footprint diamond is
/// <c>16 * (W + H)</c> wide and <c>8 * (W + H)</c> tall, with the building body standing above it).
/// Origin: the lowest pixel of the footprint diamond, centred in x, i.e. <c>(Width / 2, Height - 1)</c>. The renderer puts this
/// pixel on the bottom corner of the footprint diamond. The bottom corner of a footprint that is not square (2x1, 3x2) is not
/// below its centre, so such a frame is as wide as twice the longer side (ADR 0010, «Стены, ворота, башня», 24.10.2026): the
/// footprint lies off centre in it and a mirrored frame (a quarter turn) still has its bottom corner on the origin.
/// </para>
/// <para>
/// Stages: <c>s0</c> staked-out footprint over a ghost of the building; <c>s1</c> the stone footing and the lower two thirds
/// of the bare timber frame plus plank piles; <c>s2</c> the walls plastered, the roof battened but not tiled, scaffolding
/// around; <c>s3</c> the finished building. The campfire and the orc buildings keep the cropped stages (lower third, two thirds).
/// </para>
/// <para>
/// Levels: every building with more than one level is drawn per level. The workshops (sawmill, stonecutter, smelter, forge,
/// mill, bakery) grow the same way: level II puts the body on a tall stone base (dressed quoins, stone lintels) and adds an
/// annex or a lean-to and more equipment; level III builds the body in dressed stone or brick, often under slate, with
/// brick chimneys, an extra shed and a yard store.
/// </para>
/// <para>
/// Anchors: a house's finished frame (<c>s3</c>) records the pixel just above its chimney opening as the anchor
/// <c>chimney</c>, an offset from the frame origin (y is negative, upwards); the game puts the <c>chimney_smoke</c> origin there.
/// </para>
/// </summary>
public static partial class BuildingArt
{
    /// <summary>Number of construction stages per level (<c>s0</c>..<c>s3</c>).</summary>
    public const int Stages = 4;

    /// <summary>The buildings in atlas order (the M3b workshops are drawn in BuildingArt.Workshops.cs).</summary>
    public static readonly IReadOnlyList<BuildingSpec> All =
    [
        new("campfire", 1, 1, 1, 14),
        new("house", 2, 2, 3, 32),
        new("storage", 3, 2, 3, 26),
        new("field", 3, 3, 1, 8),
        new("sawmill", 3, 2, 3, 22),
        new("stonecutter", 2, 2, 3, 22),
        new("town_hall", 3, 3, 3, 72), // wave 5a: the castle's turrets and banner rise higher
        new("mine", 2, 2, 1, 30),
        new("smelter", 2, 2, 3, 36),
        new("forge", 2, 2, 3, 40),
        new("mill", 2, 2, 3, 50),
        new("bakery", 2, 2, 3, 32),
        new("wheat_field", 3, 3, 1, 8),
        new("barracks", 3, 2, 3, 44), // wave 5a: the barracks III of the fortress
        new("wall", 1, 1, 2, 24),
        new("gate", 2, 1, 2, 40),
        new("tower", 2, 2, 2, 64),
        new("wall_stairs", 1, 1, 1, 14),
        new("siege_workshop", 3, 3, 1, 48), // wave 4a: the siege engines' hangar
        new("scout_lodge", 2, 2, 1, 40),
        new("outpost", 2, 2, 1, 52),
        new("tavern", 3, 2, 1, 44),
        new("chapel", 3, 3, 1, 58),
        new("human_hall", 3, 3, 3, 64),
        new("market", 2, 2, 1, 30),
        new("orc_bonfire", 1, 1, 1, 26),
        new("orc_hut", 2, 2, 1, 40),
        new("orc_hall", 3, 3, 1, 64),
        new("well", 1, 1, 1, 30), // step 3a (A1-19): the well on the square
        new("infirmary", 3, 3, 2, 40), // step 4, wave 4.17 (A3-29): the infirmary
    ];

    /// <summary>Buildings drawn as a plot (no body, no scaffolding): the construction stages double as growth stages.</summary>
    private static bool IsPlot(string id) => id is "field" or "wheat_field";

    private static readonly Rgba Dirt = Rgba.Hex(0x8B7355);
    private static readonly Rgba Wood = Rgba.Hex(0x6B4A2B);
    private static readonly Rgba Stone = Rgba.Hex(0x8E9094);
    private static readonly Rgba Bark = Rgba.Hex(0x6E4B2A);
    private static readonly Rgba CutWood = Rgba.Hex(0xD9B98A);
    private static readonly Rgba Steel = Rgba.Hex(0xB8BEC6);
    private static readonly Rgba CutStone = Rgba.Hex(0xC9CBCE);

    // The half-timbered palette shared by every building.
    private static readonly Rgba Plaster = Rgba.Hex(0xE9DDC0);
    private static readonly Rgba Timber = Rgba.Hex(0x4A3223);
    private static readonly Rgba Footing = Rgba.Hex(0x8F8A82);
    private static readonly Rgba RoofTile = Rgba.Hex(0xA9533B);
    private static readonly Rgba Ridge = Rgba.Hex(0x6A2C20);
    private static readonly Rgba Glass = Rgba.Hex(0x34506C);
    private static readonly Rgba Shutter = Rgba.Hex(0x4F7A4C);
    private static readonly Rgba DoorWood = Rgba.Hex(0x6A4428);
    private static readonly Rgba Attic = Rgba.Hex(0x3E2C22);
    private static readonly Rgba Lath = Rgba.Hex(0xC79A64);
    private static readonly Rgba RedBrick = Rgba.Hex(0x9E5236);
    private static readonly Rgba Mortar = Rgba.Hex(0x8C7766);
    private static readonly Rgba Thatch = Rgba.Hex(0xBFA04F);

    /// <summary>Frame width in pixels.</summary>
    public static int FrameWidth(BuildingSpec b) => 32 * Math.Max(b.Width, b.Height);

    /// <summary>Frame height in pixels.</summary>
    public static int FrameHeight(BuildingSpec b) => (8 * (b.Width + b.Height)) + b.Rise;

    /// <summary>Origin pixel of every frame of the building.</summary>
    /// <summary>Buildings whose finished frame carries a <c>dust</c> anchor (sawdust, stone dust, flour, spoil).</summary>
    public static readonly IReadOnlyList<string> DustBuildings = ["sawmill", "stonecutter", "mill", "mine"];

    public static Pt Origin(BuildingSpec b) => new(FrameWidth(b) / 2, FrameHeight(b) - 1);

    /// <summary>Frame id; the level is 1-based and the stage 0-based: <c>house_l2_s3</c>.</summary>
    public static string FrameId(string building, int level, int stage) => $"{building}_l{level}_s{stage}";

    /// <summary>Named anchor pixels of a frame as offsets from its origin (finished buildings with a chimney have one: <c>chimney</c>).</summary>
    public static IReadOnlyList<(string Name, int X, int Y)> Anchors(BuildingSpec b, int level, int stage, string? era = null)
    {
        if (stage != Stages - 1 || IsPlot(b.Id) || IsSimple(b.Id))
        {
            return [];
        }

        Sketch s = Final(NeedsMirror(b) ? Design(b) : b, level, Build.Done, era: era);
        Pt origin = Origin(b);
        List<(string Name, int X, int Y)> anchors = [];
        if (s.Chimney is Pt p)
        {
            anchors.Add(("chimney", (NeedsMirror(b) ? origin.X - p.X : p.X - origin.X), p.Y - origin.Y));
        }

        if (GlowCentre(s.C, Glow.Fire) is Pt fire)
        {
            // Where the halo of the hearth or oven stands (ADR 0016): the middle of its fire pixels.
            anchors.Add((GlowAnchor, NeedsMirror(b) ? origin.X - fire.X : fire.X - origin.X, fire.Y - origin.Y));
        }

        if (GlowCentre(s.C, null) is Pt lit)
        {
            // The frame has lit windows or a fire in the light atlas: the middle of them (the game puts the light sprite only on such frames).
            anchors.Add((LitAnchor, NeedsMirror(b) ? origin.X - lit.X : lit.X - origin.X, lit.Y - origin.Y));
        }

        if (b.Id == "tower")
        {
            // The deck height: the soldiers on the tower stand this high (ADR 0010, «Стены, ворота, башня»).
            anchors.Add((DeckAnchor, 0, -TowerDeckHeight(level)));
        }

        if (s.Sails is Pt hub)
        {
            // The hub of the mill's sails (ADR 0018): the turning sails sprite stands here on the bare frame.
            anchors.Add((SailsAnchor, hub.X - origin.X, hub.Y - origin.Y));
        }

        if (DustBuildings.Contains(b.Id))
        {
            // Where the work dust leaves: the yard in front of the building, a little right of the footprint centre.
            Geo g = new(b);
            anchors.Add(("dust", g.Cx + (g.Hw / 5) - origin.X, g.Cy + (g.Hh / 3) - origin.Y));
        }

        return anchors;
    }

    // Buildings whose footprint is longer along x (3x2) than along y. The toolkit below lays a body with its long wall
    // on the right (rising up-right), i.e. along a footprint that is longer along y (2x3). So such a building is drawn
    // for the turned footprint (Design) and the finished picture is mirrored about the origin column.
    private static bool NeedsMirror(BuildingSpec b) => b.Id is "storage" or "sawmill" or "barracks" && b.Width > b.Height;

    // The same building with the footprint turned a quarter (width and height swapped): what is actually drawn.
    private static BuildingSpec Design(BuildingSpec b) => b with { Width = b.Height, Height = b.Width };

    // True for a design-space spec of a mirrored building: lighting is swapped so that after the mirror the left wall is the dark one.
    private static bool IsDesign(BuildingSpec b) => b.Id is "storage" or "sawmill" or "barracks" && b.Width < b.Height;

    // Mirrors a frame about its origin column (pixel x goes to Width - x), so the bottom corner of the footprint stays put.
    /// <summary>Name of the anchor at the middle of a finished frame's fire pixels (the halo of a hearth or oven, ADR 0016).</summary>
    public const string GlowAnchor = "glow";

    /// <summary>Name of the anchor at the middle of a finished frame's glowing pixels (windows and fires), present only when it has some.</summary>
    public const string LitAnchor = "lit";

    // The middle of the pixels of a canvas with glow `kind` (any glow when null), or null when it has none.
    private static Pt? GlowCentre(Canvas c, Glow? kind)
    {
        long sx = 0, sy = 0, n = 0;
        for (int y = 0; y < c.Height && c.HasGlow; y++)
        {
            for (int x = 0; x < c.Width; x++)
            {
                Glow glow = c.GlowAt(x, y);
                if (glow != Glow.None && (kind is null || glow == kind))
                {
                    sx += x;
                    sy += y;
                    n++;
                }
            }
        }

        return n == 0 ? null : new Pt((int)(sx / n), (int)(sy / n));
    }

    private static Canvas MirrorAboutOrigin(Canvas c)
    {
        Canvas r = new(c.Width, c.Height);
        for (int y = 0; y < c.Height; y++)
        {
            for (int x = 1; x < c.Width; x++)
            {
                r.Tag = c.GlowAt(x, y);
                r.Mat = c.MaterialAt(x, y);
                r.Set(c.Width - x, y, c.Get(x, y));
            }
        }

        r.Tag = Glow.None;
        r.Mat = Material.None;
        return r;
    }

    /// <summary>Name of the anchor at the hub of a mill's sails (ADR 0018).</summary>
    public const string SailsAnchor = "sails";

    /// <summary>Buildings whose finished frame has a bare twin without the sails (<see cref="BareFrameId"/>; the game turns the sails).</summary>
    public static readonly IReadOnlyList<string> SailBuildings = ["mill"];

    /// <summary>Id of the finished frame without the sails: <c>mill_l2_s3_bare</c>.</summary>
    public static string BareFrameId(string building, int level) => FrameId(building, level, Stages - 1) + "_bare";

    /// <summary>The finished frame of a mill without its sails (the anchors are those of the finished frame).</summary>
    public static Canvas DrawBare(BuildingSpec b, int level) => Final(b, level, Build.Done, noSails: true).C;

    /// <summary>Draws one frame.</summary>
    public static Canvas Draw(BuildingSpec b, int level, int stage) =>
        NeedsMirror(b) ? MirrorAboutOrigin(Draw(Design(b), level, stage)) : DrawAs(b, level, stage);

    /// <summary>
    /// Step 3a (VIS-11): the eras a house has a finished frame of besides the village one (the plain frames): the town's stone ground
    /// floor under tiles, the fortress's walls of stone under slate.
    /// </summary>
    public static readonly IReadOnlyList<string> HouseEras = ["town", "fortress"];

    /// <summary>Id of the finished frame of a house in an era: <c>house_l2_s3_town</c>.</summary>
    public static string EraFrameId(string building, int level, string era) => FrameId(building, level, Stages - 1) + "_" + era;

    /// <summary>The finished frame of a house in one of the <see cref="HouseEras"/>.</summary>
    public static Canvas DrawEra(BuildingSpec b, int level, string era) => Final(b, level, Build.Done, era: era).C;

    private static Canvas DrawAs(BuildingSpec b, int level, int stage)
    {
        Geo g = new(b);
        if (IsPlot(b.Id))
        {
            return Field(g, stage, b.Id == "wheat_field");
        }

        if (IsSimple(b.Id))
        {
            Canvas fire = Final(b, level, Build.Done).C;
            return stage switch
            {
                0 => Staked(fire, g),
                1 => Planks(b, Crop(fire, 1), g),
                2 => Crop(fire, 2),
                3 => fire,
                _ => throw new ArgumentOutOfRangeException(nameof(stage)),
            };
        }

        Sketch done = Final(b, level, Build.Done);
        return stage switch
        {
            0 => Staked(done.C, g),
            1 => Planks(b, Crop(Final(b, level, Build.Frame).C, 2), g),
            2 => Scaffold(Final(b, level, Build.Shell)),
            3 => done.C,
            _ => throw new ArgumentOutOfRangeException(nameof(stage)),
        };
    }

    // Footprint geometry shared by every stage. (Cx, Cy) is the footprint's centre, Hw/Hh the half extents of its bounding
    // box; Tw x Th is the footprint in tiles. The bottom corner lies (Tw - Th) * 8 pixels right of the centre, on the origin.
    private readonly record struct Geo(int W, int H, int Cx, int Cy, int Hw, int Hh, int Tw, int Th)
    {
        public Geo(BuildingSpec b)
            : this(FrameWidth(b), FrameHeight(b), (FrameWidth(b) / 2) - (8 * (b.Width - b.Height)), b.Rise + (4 * (b.Width + b.Height)),
                8 * (b.Width + b.Height), 4 * (b.Width + b.Height), b.Width, b.Height)
        {
        }

        public bool Small => Hw <= 16;
    }

    // How far a building is built: bare timber frame (s1), plastered walls under a battened roof (s2), finished (s3).
    private enum Build
    {
        Frame,
        Shell,
        Done,
    }

    // One drawing in progress: the canvas, the build mode and what the drawing reports back (main body, wall height, chimney).
    private sealed class Sketch(Canvas canvas, Build mode)
    {
        public Canvas C { get; } = canvas;

        public Build Mode { get; } = mode;

        public Box? Body { get; set; }

        public int WallH { get; set; }

        public Pt? Chimney { get; set; }

        // Drawn for a footprint that is mirrored afterwards: the shading of the two walls is swapped.
        public bool Flipped { get; init; }

        // The mill's sails are left out (the game turns them as a sprite of their own, ADR 0018); Sails records their hub.
        public bool NoSails { get; init; }

        public Pt? Sails { get; set; }

        // Step 3a (VIS-11): the era look of a house (null: the village look, <see cref="HouseEras"/> for the others).
        public string? Era { get; init; }

        // The roof is thatch (a straw roof, drawn in strands instead of tile courses).
        public bool Thatch { get; set; }
    }

    /// <summary>
    /// A wall seen in the 2:1 projection: wall-space column <c>u</c> (0..Length-1, left to right on screen) and height <c>v</c>
    /// (0 at the ground). A left wall descends to the right (from the left corner to the front corner), a right wall ascends
    /// (from the front corner to the right corner); both step one pixel every two columns, meeting in a 2 px flat bottom.
    /// </summary>
    private readonly record struct Wall(Pt Start, int Length, bool Left)
    {
        public Pt At(int u, int v) => new(Start.X + u, (Left ? Start.Y + ((u + 1) / 2) : Start.Y - ((u + 1) / 2)) - v);

        // Screen offset of a point pushed `k` pixels out of the wall plane, towards the viewer.
        public Pt Out(Pt p, int k) => new(p.X + (Left ? -k : k), p.Y + ((k + 1) / 2));
    }

    /// <summary>A rectangular body on the ground: front corner, left wall length A and right wall length B (screen x pixels).</summary>
    private readonly record struct Box(Pt Front, int A, int B)
    {
        public Pt Left => new(Front.X - A, Front.Y - (A / 2));

        public Pt Right => new(Front.X + B, Front.Y - (B / 2));

        public Wall LeftWall => new(Left, A, true);

        public Wall RightWall => new(Front, B, false);

        // A box whose ground rectangle is centred on (cx, cy).
        public static Box Centred(int cx, int cy, int a, int b) => new(new Pt(cx - ((b - a) / 2), cy + ((a + b) / 4)), a, b);
    }

    // The ground outline of the footprint (top, right, bottom, left corner); a diamond for a square footprint.
    private static Pt[] Foot(Geo g) => [Ground(g, 0, 0), Ground(g, 16 * g.Tw, 0), Ground(g, 16 * g.Tw, 16 * g.Th), Ground(g, 0, 16 * g.Th)];

    private static Pt[] Diamond(int cx, int cy, int hw, int hh) => [new Pt(cx, cy - hh), new Pt(cx + hw, cy), new Pt(cx, cy + hh), new Pt(cx - hw, cy)];

    private static Pt Lerp(Pt a, Pt b, int num, int den) => new(a.X + ((b.X - a.X) * num / den), a.Y + ((b.Y - a.Y) * num / den));

    private static Pt Up(Pt p, int dy) => new(p.X, p.Y - dy);

    private static Pt Add(Pt a, int dx, int dy) => new(a.X + dx, a.Y + dy);

    private static Sketch Final(BuildingSpec b, int level, Build mode, bool noSails = false, string? era = null)
    {
        Geo g = new(b);
        Sketch s = new(new Canvas(g.W, g.H), mode) { Flipped = IsDesign(b), NoSails = noSails, Era = era };
        if (b.Id is not ("wall" or "gate") || mode == Build.Frame)
        {
            // Ramparts stand on the bare tile: no patch of earth round them, so joined pieces form one line.
            s.C.FillAndOutline(Foot(g), Dirt, Dirt.Scale(70));
        }

        switch (b.Id)
        {
            case "campfire": Campfire(s.C, g); break;
            case "house": House(s, g, level); break;
            case "storage": Storage(s, g, level); break;
            case "sawmill": Sawmill(s, g, level); break;
            case "stonecutter": Stonecutter(s, g, level); break;
            case "town_hall" when level == 3: Castle(s, g); break; // wave 5a (CON-010): the fortress's castle
            case "town_hall": TownHall(s, g, level); break;
            case "mine": Mine(s, g); break;
            case "smelter": Smelter(s, g, level); break;
            case "forge": Forge(s, g, level); break;
            case "barracks": Barracks(s, g, level); break;
            case "mill": Mill(s, g, level); break;
            case "bakery": Bakery(s, g, level); break;
            case "wall": Wall1x1(s, g, level); break;
            case "gate": Gate(s, g, level); break;
            case "tower": Tower(s, g, level); break;
            case "wall_stairs": Stairs(s, g, true); break;
            case "siege_workshop": SiegeWorkshop(s, g); break;
            case "scout_lodge": ScoutLodge(s, g); break;
            case "outpost": Outpost(s, g); break;
            case "tavern": Tavern(s, g); break;
            case "chapel": Chapel(s, g); break;
            case "infirmary": Infirmary(s, g, level); break;
            case "human_hall": HumanHall(s, g, level); break;
            case "market": Market(s, g); break;
            case "well": Well(s, g); break;
            case "orc_bonfire": OrcBonfire(s.C, g); break;
            case "orc_hut": OrcHut(s.C, g); break;
            case "orc_hall": OrcHall(s.C, g); break;
            default: throw new ArgumentException("Unknown building id " + b.Id, nameof(b));
        }

        return s;
    }

    // ---- Half-timbered toolkit ------------------------------------------------------------------------------------

    private enum Hole
    {
        Window,
        Door,
        BarnDoor,
        Hayloft,
        Loft,
        Hearth,
    }

    private sealed record Opening(Hole Kind, int U, int V, int W, int H);

    // One storey band [V0, V1) of a wall with its openings.
    private sealed record Storey(int V0, int V1, Opening[] Openings);

    private static void Put(Sketch s, Wall w, int u, int v, Rgba c) => s.C.Set(w.At(u, v).X, w.At(u, v).Y, w.Left != s.Flipped ? c.Scale(80) : c);

    private static Rgba PlasterAt(Wall w, int u, int v) => Plaster.Shift((int)(TileArt.Hash(300, (uint)(u + (w.Left ? 100 : 0)), (uint)v) % 5) - 2);

    // A wall: stone footing, then per storey plaster between a sill beam, a top plate, posts (corners, beside every
    // opening, at most 8 px apart), rails at window sill and lintel height and a diagonal brace in each blank panel;
    // then the openings. A bare frame (s1) leaves the plaster out. A footing of 6 px or more is a masonry ground floor
    // (an upgraded workshop): dressed quoins at the corners and stone lintels over its openings; `brick` lays it in brick.
    // A footing as tall as the wall makes the whole wall masonry, with no timbering.
    private static void Facade(Sketch s, Wall w, int footing, IReadOnlyList<Storey> storeys, bool brick = false)
    {
        int top = storeys[^1].V1;
        for (int u = 0; u < w.Length; u++)
        {
            for (int v = 0; v < top; v++)
            {
                if (v < footing)
                {
                    s.C.Mat = Material.Stone;
                    Put(s, w, u, v, brick ? RedBrickAt(u, v, footing) : FootingAt(u, v, footing));
                }
                else if (s.Mode != Build.Frame)
                {
                    s.C.Mat = Material.None;
                    Put(s, w, u, v, PlasterAt(w, u, v));
                }
            }
        }

        s.C.Mat = Material.None;
        bool masonry = footing >= 6;
        if (masonry)
        {
            Quoins(s, w, Math.Min(footing, top));
        }

        foreach (Storey st in storeys.Where(st => st.V1 > footing))
        {
            Timbering(s, w, st, footing);
        }

        if (s.Mode == Build.Frame)
        {
            return;
        }

        foreach (Storey st in storeys)
        {
            foreach (Opening o in st.Openings)
            {
                DrawOpening(s, w, o);
                if (masonry && o.Kind is Hole.Window or Hole.Door && o.V + o.H < footing)
                {
                    for (int u = o.U - 1; u <= o.U + o.W; u++)
                    {
                        Put(s, w, u, o.V + o.H, u == o.U - 1 || u == o.U + o.W ? CutStone.Scale(76) : CutStone.Shift(-6));
                    }
                }
            }
        }
    }

    // Brick courses: 2 px of brick over 1 px of mortar, joints every 6 px staggered by half a brick; a lit top row.
    private static Rgba RedBrickAt(int u, int v, int top)
    {
        int course = v / 3;
        int stagger = (course % 2) * 3;
        if (v % 3 == 2 || (u + stagger) % 6 == 0)
        {
            return Mortar.Shift((int)(TileArt.Hash(304, (uint)u, (uint)v) % 5) - 2);
        }

        Rgba c = RedBrick.Shift((int)(TileArt.Hash(305, (uint)((u + stagger) / 6), (uint)course) % 17) - 8);
        return v == top - 1 ? c.Shift(14) : v % 3 == 1 ? c.Scale(90) : c;
    }

    // Dressed corner stones up a masonry wall: blocks 3 px tall, alternately 3 and 2 px wide, with a dark bed joint.
    private static void Quoins(Sketch s, Wall w, int top)
    {
        s.C.Mat = Material.Stone;
        for (int v = 0; v < top; v++)
        {
            int width = (v / 3) % 2 == 0 ? 3 : 2;
            Rgba c = v % 3 == 0 ? CutStone.Scale(66) : v == top - 1 ? CutStone.Shift(-4) : CutStone.Shift(-22);
            for (int k = 0; k < width; k++)
            {
                Put(s, w, k, v, c);
                Put(s, w, w.Length - 1 - k, v, c);
            }
        }

        s.C.Mat = Material.None;
    }

    // Stone courses 2 px tall with staggered joints, a lit top row.
    private static Rgba FootingAt(int u, int v, int footing)
    {
        uint h = TileArt.Hash(301, (uint)u, (uint)v);
        Rgba c = Footing.Shift((int)(TileArt.Hash(302, (uint)((u + (v / 2 * 3)) / 4), (uint)(v / 2)) % 13) - 6);
        if ((u + ((v / 2) * 3)) % 4 == 0 || v % 2 == 0)
        {
            c = c.Shift(-16);
        }

        return v == footing - 1 ? c.Shift(12) : c.Shift((int)(h % 3) - 1);
    }

    private static void Timbering(Sketch s, Wall w, Storey st, int footing)
    {
        int v0 = Math.Max(st.V0, footing);
        int v1 = st.V1;
        Rgba beam = Timber;
        s.C.Mat = Material.Wood;
        List<int> posts = [0, w.Length - 1];
        foreach (Opening o in st.Openings)
        {
            posts.Add(o.U - 1);
            posts.Add(o.U + o.W);
        }

        posts = [.. posts.Where(p => p >= 0 && p < w.Length).Distinct().Order()];
        for (int i = 0; i + 1 < posts.Count; i++)
        {
            int gap = posts[i + 1] - posts[i];
            if (gap > 9 && !InsideOpening(st, posts[i] + 1))
            {
                int extra = (gap - 1) / 8;
                for (int k = 1; k <= extra; k++)
                {
                    posts.Add(posts[i] + (gap * k / (extra + 1)));
                }
            }
        }

        posts = [.. posts.Distinct().Order()];

        // Rails at every window sill and lintel, broken by doors.
        HashSet<int> rails = [v0, v1 - 1];
        foreach (Opening o in st.Openings.Where(o => o.Kind == Hole.Window))
        {
            rails.Add(o.V - 1);
            rails.Add(o.V + o.H);
        }

        foreach (int r in rails.Order())
        {
            if (r < v0 || r >= v1)
            {
                continue;
            }

            for (int u = 0; u < w.Length; u++)
            {
                if (!st.Openings.Any(o => o.Kind is Hole.Door or Hole.BarnDoor or Hole.Hearth && u >= o.U && u < o.U + o.W && r < o.V + o.H))
                {
                    Put(s, w, u, r, r == v1 - 1 ? beam.Scale(85) : beam);
                }
            }
        }

        foreach (int p in posts)
        {
            for (int v = v0; v < v1; v++)
            {
                Put(s, w, p, v, p == 0 || p == w.Length - 1 ? beam.Scale(90) : beam);
            }
        }

        // Braces: blank panels at least 4 px wide get a diagonal, alternating direction along the wall.
        for (int i = 0; i + 1 < posts.Count; i++)
        {
            int a = posts[i] + 1;
            int b = posts[i + 1] - 1;
            if (b - a < 3 || st.Openings.Any(o => o.U <= b && o.U + o.W - 1 >= a))
            {
                continue;
            }

            Canvas tmp = new(b - a + 1, v1 - v0);
            if (i % 2 == 0)
            {
                tmp.Line(0, 0, b - a, v1 - v0 - 1, beam);
            }
            else
            {
                tmp.Line(0, v1 - v0 - 1, b - a, 0, beam);
            }

            for (int y = 0; y < tmp.Height; y++)
            {
                for (int x = 0; x < tmp.Width; x++)
                {
                    if (tmp.IsSet(x, y))
                    {
                        Put(s, w, a + x, v0 + y, beam);
                    }
                }
            }
        }

        s.C.Mat = Material.None;
    }

    private static bool InsideOpening(Storey st, int u) => st.Openings.Any(o => u >= o.U && u < o.U + o.W);

    private static void DrawOpening(Sketch s, Wall w, Opening o)
    {
        switch (o.Kind)
        {
            case Hole.Window:
            case Hole.Loft:
                for (int u = o.U; u < o.U + o.W; u++)
                {
                    for (int v = o.V; v < o.V + o.H; v++)
                    {
                        bool mullion = o.W >= 4 && u == o.U + (o.W / 2);
                        bool transom = o.H >= 5 && v == o.V + (o.H / 2);
                        Rgba glass = v == o.V + o.H - 1 ? Glass.Shift(-10) : Glass;
                        s.C.Tag = mullion || transom ? Glow.None : Glow.Window;
                        Put(s, w, u, v, mullion || transom ? Lath.Scale(90) : glass);
                        s.C.Tag = Glow.None;
                    }
                }

                Put(s, w, o.U, o.V + o.H - 1, Rgba.Hex(0xA9CDE0));
                if (o.Kind == Hole.Window)
                {
                    for (int v = o.V; v < o.V + o.H; v++)
                    {
                        Rgba sh = v % 2 == 0 ? Shutter : Shutter.Shift(-14);
                        s.C.Mat = Material.Door;
                        Put(s, w, o.U - 2, v, sh);
                        Put(s, w, o.U + o.W + 1, v, sh);
                        s.C.Mat = Material.None;
                    }

                    // A flower box under the ground-floor windows of the front wall.
                    if (!w.Left && o.V < 8 && o.W >= 4)
                    {
                        for (int u = o.U; u < o.U + o.W; u++)
                        {
                            Put(s, w, u, o.V - 1, u % 2 == 0 ? Rgba.Hex(0xD9473A) : Rgba.Hex(0x5BA04A));
                        }
                    }
                }

                break;
            case Hole.Door:
                for (int u = o.U; u < o.U + o.W; u++)
                {
                    for (int v = o.V; v < o.V + o.H; v++)
                    {
                        Rgba plank = (u - o.U) % 2 == 0 ? DoorWood : DoorWood.Shift(-14);
                        s.C.Mat = v == o.V + o.H - 1 ? Material.Wood : Material.Door;
                        Put(s, w, u, v, v == o.V + o.H - 1 ? Timber : plank);
                        s.C.Mat = Material.None;
                    }
                }

                Put(s, w, o.U + o.W - 2, o.V + (o.H / 2), Rgba.Hex(0xE2C060));
                Step(s, w, o.U - 1, o.U + o.W, Footing.Shift(18));
                break;
            case Hole.BarnDoor:
                int half = o.W / 2;
                for (int u = o.U; u < o.U + o.W; u++)
                {
                    int leaf = u < o.U + half ? 0 : 1;
                    int lu = leaf == 0 ? u - o.U : u - o.U - half;
                    for (int v = o.V; v < o.V + o.H; v++)
                    {
                        Rgba plank = lu % 2 == 0 ? DoorWood.Shift(8) : DoorWood.Shift(-4);
                        bool frame = lu == 0 || lu == half - 1 || v == o.V || v == o.V + o.H - 1;
                        int dv = (lu * (o.H - 1) / Math.Max(1, half - 1)) + o.V;
                        bool brace = leaf == 0 ? v == dv : v == o.V + o.H - 1 - (dv - o.V);
                        Put(s, w, u, v, frame || brace ? Lath.Scale(78) : plank);
                    }
                }

                for (int v = o.V; v < o.V + o.H; v++)
                {
                    Put(s, w, o.U + half, v, Timber.Scale(70));
                }

                break;
            case Hole.Hearth:
                Firebox(s, w, o.U, o.W, o.H);
                break;
            case Hole.Hayloft:
                for (int u = o.U; u < o.U + o.W; u++)
                {
                    for (int v = o.V; v < o.V + o.H; v++)
                    {
                        Put(s, w, u, v, v <= o.V + 1 ? Rgba.Hex(0xD8B84E).Shift((u % 2) * -18) : Rgba.Hex(0x2A1E16));
                    }
                }

                // The hoist beam sticks out above the opening.
                Pt beamRoot = w.At(o.U + (o.W / 2), o.V + o.H + 1);
                for (int k = 0; k <= 3; k++)
                {
                    Pt p = w.Out(beamRoot, k);
                    s.C.Set(p.X, p.Y, Timber);
                }

                Pt hookTop = w.Out(beamRoot, 3);
                s.C.Set(hookTop.X, hookTop.Y + 1, Rgba.Hex(0xC8B890));
                s.C.Set(hookTop.X, hookTop.Y + 2, Rgba.Hex(0xC8B890));
                break;
        }
    }

    // A stone step in front of wall columns [u0, u1], two pixels deep.
    private static void Step(Sketch s, Wall w, int u0, int u1, Rgba stone)
    {
        for (int u = u0; u <= u1; u++)
        {
            for (int k = 1; k <= 2; k++)
            {
                Pt p = w.Out(w.At(u, 0), k);
                s.C.Set(p.X, p.Y, k == 2 ? stone.Scale(70) : stone);
                s.C.Set(p.X, p.Y - 1, stone.Shift(14));
            }
        }
    }

    // The gable triangle over a wall of height h: plaster with a sill beam, a king post, a collar beam and two struts;
    // an optional opening (loft window or hayloft); `masonry` builds the triangle in stone instead (a fortress house).
    private static void Gable(Sketch s, Wall w, int h, int roofH, Opening? opening, bool masonry = false)
    {
        int len = w.Length;
        int Rise(int u) => roofH * Math.Min((2 * u) + 1, (2 * len) - (2 * u) - 1) / len;
        int mid = len / 2;
        int collar = h + (roofH / 2);
        if (masonry)
        {
            s.C.Mat = Material.Stone;
            for (int u = 0; u < len; u++)
            {
                for (int v = h; v < h + Rise(u); v++)
                {
                    Put(s, w, u, v, FootingAt(u, v, 1000));
                }
            }

            s.C.Mat = Material.None;
            if (opening is not null && s.Mode != Build.Frame)
            {
                DrawOpening(s, w, opening);
            }

            return;
        }

        for (int u = 0; u < len; u++)
        {
            for (int v = h; v < h + Rise(u); v++)
            {
                bool king = u == mid - 1 || u == mid;
                bool beam = v == h || v == collar || king;
                if (beam)
                {
                    Put(s, w, u, v, Timber);
                }
                else if (s.Mode != Build.Frame)
                {
                    Put(s, w, u, v, PlasterAt(w, u, v));
                }
            }
        }

        // Struts from the collar ends up to the king post.
        int quarter = len / 4;
        Canvas tmp = new(len, roofH + 1);
        tmp.Line(quarter, collar - h, mid - 2, roofH - 2, Timber);
        tmp.Line(len - 1 - quarter, collar - h, mid + 1, roofH - 2, Timber);
        for (int y = 0; y < tmp.Height; y++)
        {
            for (int x = 0; x < tmp.Width; x++)
            {
                if (tmp.IsSet(x, y) && y < Rise(x))
                {
                    Put(s, w, x, h + y, Timber);
                }
            }
        }

        if (opening is not null && s.Mode != Build.Frame)
        {
            DrawOpening(s, w, opening);
        }
    }

    // A tiled plane (roof slope) inside `poly`. Coordinates are decomposed along the eave direction `e` and the up-slope
    // vector `d` (eave to ridge): tile courses 3 px tall run parallel to the eave with a dark lower edge, a lit row and
    // staggered seams. A bare frame (s1) shows only rafters; a shell (s2) battens over a dark attic.
    private static void TiledPlane(Sketch s, Pt[] poly, Pt eave, Pt e, Pt d, Rgba tile, int shade)
    {
        Canvas mask = new(s.C.Width, s.C.Height);
        mask.FillPolygon(poly, tile);
        long det = ((long)e.X * d.Y) - ((long)e.Y * d.X);
        int steps = Math.Max(1, Math.Abs(d.Y));
        for (int y = 0; y < mask.Height; y++)
        {
            for (int x = 0; x < mask.Width; x++)
            {
                if (!mask.IsSet(x, y))
                {
                    continue;
                }

                long rx = x - eave.X;
                long ry = y - eave.Y;
                int t = (int)FloorDiv(((e.X * ry) - (e.Y * rx)) * steps, det) + 30;
                int along = (int)FloorDiv(((rx * d.Y) - (ry * d.X)) * e.X, det) + 60;
                int course = t / 3;
                int row = t % 3;
                Rgba p;
                switch (s.Mode)
                {
                    case Build.Frame:
                        if (along % 6 != 0)
                        {
                            continue;
                        }

                        p = Timber;
                        break;
                    case Build.Shell:
                        p = along % 6 == 0 ? Timber : row == 0 ? Lath : Attic;
                        break;
                    default:
                        uint h = TileArt.Hash(303, (uint)along, (uint)course);
                        Rgba c = tile.Shift((int)(h % 7) - 3);
                        if (s.Thatch)
                        {
                            // Straw in strands: a dark ragged lower edge, lit stalks running down the slope, a bundle band now and then.
                            uint stalk = TileArt.Hash(306, (uint)along, (uint)(course * 3 + row));
                            p = row == 0 ? c.Scale(stalk % 3 == 0 ? 60 : 74) : along % 2 == 0 ? c.Shift(stalk % 4 == 0 ? 18 : 8) : c.Scale(stalk % 3 == 0 ? 82 : 92);
                            if (course % 4 == 3 && row == 1)
                            {
                                p = Rgba.Hex(0x7A5A2E);
                            }

                            break;
                        }

                        bool seam = (along + ((course % 2) * 3)) % 6 == 0;
                        p = row == 0 ? c.Scale(68) : seam ? c.Scale(82) : row == 1 ? c.Shift(16, 10, 6) : c;
                        break;
                }

                s.C.Mat = s.Mode == Build.Done ? Material.Roof : Material.None;
                s.C.Set(x, y, p.Scale(shade));
                s.C.Mat = Material.None;
            }
        }
    }

    private static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
    }

    // Key points of a gable roof whose ridge runs parallel to the right wall (the left wall carries the gable).
    private readonly record struct Roof(Pt Lt, Pt Ft, Pt Rt, Pt Bt, Pt RidgeStart, Pt RidgeEnd, Pt D)
    {
        public static Roof Of(Box box, int h, int roofH)
        {
            Pt lt = box.LeftWall.At(0, h);
            Pt ft = box.RightWall.At(0, h);
            Pt rt = box.RightWall.At(box.B, h);
            Pt bt = new(lt.X + box.B, lt.Y - (box.B / 2));
            Pt ridgeStart = box.LeftWall.At(box.A / 2, h + roofH);
            Pt ridgeEnd = new(ridgeStart.X + box.B, ridgeStart.Y - (box.B / 2));
            return new Roof(lt, ft, rt, bt, ridgeStart, ridgeEnd, new Pt(ridgeStart.X - ft.X, ridgeStart.Y - ft.Y));
        }

        // A point on the ridge, `u` pixels right of its start.
        public Pt RidgeAt(int u) => new(RidgeStart.X + u, RidgeStart.Y - ((u + 1) / 2));
    }

    // The overhang offsets: front eave, back eave, gable end.
    private static readonly Pt FrontEave = new(1, 1);
    private static readonly Pt BackEave = new(-1, 1);
    private static readonly Pt GableOut = new(-2, 1);

    // Back slope first (it shows only as the overhang strip along the gable and above a steep ridge).
    private static void BackSlope(Sketch s, Roof r, Rgba tile)
    {
        Pt[] poly = [Add(r.Lt, BackEave.X + GableOut.X, BackEave.Y + GableOut.Y), Add(r.Bt, BackEave.X - GableOut.X, BackEave.Y - GableOut.Y),
            Add(r.RidgeEnd, -GableOut.X, -GableOut.Y), Add(r.RidgeStart, GableOut.X, GableOut.Y)];
        TiledPlane(s, poly, Add(r.Lt, BackEave.X, BackEave.Y), new Pt(2, -1), new Pt(r.RidgeStart.X - r.Lt.X, r.RidgeStart.Y - r.Lt.Y), tile, 70);
    }

    // Front slope, barge boards along the gable and the ridge cap.
    private static void FrontSlope(Sketch s, Roof r, Rgba tile)
    {
        Pt eave0 = Add(r.Ft, FrontEave.X + GableOut.X, FrontEave.Y + GableOut.Y);
        Pt[] poly = [eave0, Add(r.Rt, FrontEave.X - GableOut.X, FrontEave.Y - GableOut.Y),
            Add(r.RidgeEnd, -GableOut.X, -GableOut.Y + 1), Add(r.RidgeStart, GableOut.X, GableOut.Y + 1)];
        TiledPlane(s, poly, Add(r.Ft, FrontEave.X, FrontEave.Y), new Pt(2, -1), r.D, tile, s.Flipped ? 86 : 100);

        Pt top = Add(r.RidgeStart, GableOut.X, GableOut.Y);
        Pt backFoot = Add(r.Lt, BackEave.X + GableOut.X, BackEave.Y + GableOut.Y);
        Rgba board = s.Mode == Build.Done ? Timber.Shift(10) : Timber;
        s.C.Line(backFoot.X, backFoot.Y, top.X, top.Y, board.Scale(80));
        s.C.Line(backFoot.X, backFoot.Y + 1, top.X, top.Y + 1, board.Scale(60));
        s.C.Line(top.X, top.Y, eave0.X, eave0.Y, board);
        s.C.Line(top.X, top.Y + 1, eave0.X, eave0.Y + 1, board.Scale(70));
        Pt end = Add(r.RidgeEnd, -GableOut.X, -GableOut.Y);
        if (s.Mode == Build.Done)
        {
            Rgba ridge = s.Thatch ? Rgba.Hex(0x8A6A34) : s.Era == "fortress" ? Rgba.Hex(0x383D4A) : Ridge;
            s.C.Mat = Material.Roof;
            s.C.Line(top.X, top.Y, end.X, end.Y, ridge);
            s.C.Line(top.X, top.Y - 1, end.X, end.Y - 1, ridge.Shift(34));
            s.C.Mat = Material.None;
        }
        else
        {
            s.C.Line(top.X, top.Y, end.X, end.Y, Timber);
        }
    }

    // A square stone chimney standing on the ridge `u` pixels from its gable end, `rise` pixels tall; records its anchor.
    private static void Chimney(Sketch s, Roof r, int u, int rise) => StoneStack(s, r.RidgeAt(u), rise, true);

    // A square stone stack 6 px wide whose base centre is `p`, `rise` pixels tall; on a ridge its foot follows the two
    // slopes, otherwise it stands on a flat base. Skipped on a bare frame; records the chimney anchor above its cap.
    // A brick stack (an upgraded workshop) is laid in red brick under the same stone cap.
    private static void StoneStack(Sketch s, Pt p, int rise, bool ridge, bool brick = false)
    {
        if (s.Mode == Build.Frame)
        {
            return;
        }

        int top = p.Y - rise;
        Rgba stone = Footing.Shift(6);
        for (int x = p.X - 3; x <= p.X + 2; x++)
        {
            bool left = x < p.X;
            int bottom = !ridge ? p.Y + 2 : left ? p.Y + 2 + ((x - (p.X - 3)) / 2) : p.Y + 3 - ((x - p.X) / 2);
            for (int y = top; y <= bottom; y++)
            {
                Rgba c = brick ? RedBrickAt(x - p.X + 3 + (left ? 0 : 1), bottom - y, -1) : (y - top) % 3 == 2 ? stone.Shift(-18) : stone;
                s.C.Mat = Material.Stone;
                s.C.Set(x, y, left != s.Flipped ? c.Scale(82) : c);
                s.C.Mat = Material.None;
            }
        }

        // Cap: a lit rim with a dark opening.
        s.C.FillRect(p.X - 3, top - 1, 6, 1, stone.Shift(22));
        s.C.FillRect(p.X - 2, top - 2, 4, 1, stone.Shift(22));
        s.C.FillRect(p.X - 1, top - 2, 2, 1, Rgba.Hex(0x241A16));
        s.C.FillRect(p.X - 3, top, 6, 1, stone.Shift(-24));
        s.Chimney = new Pt(p.X, top - 3);
    }

    // A small gabled dormer on the front slope, `u` pixels along the eave and `upPercent` of the way up the slope.
    private static void Dormer(Sketch s, Roof r, int u, int upPercent, Rgba? roofColor = null)
    {
        if (s.Mode != Build.Done)
        {
            return;
        }

        Rgba roofTile = roofColor ?? RoofTile;
        Pt eave = Add(r.Ft, FrontEave.X, FrontEave.Y);
        Pt start = new(eave.X + u + (r.D.X * upPercent / 100), eave.Y - ((u + 1) / 2) + (r.D.Y * upPercent / 100));
        Wall face = new(start, 8, false);
        // Cheek: the shadowed side of the dormer running back into the roof.
        for (int v = 0; v < 6; v++)
        {
            for (int k = 1; k <= 3; k++)
            {
                Pt p = face.At(0, v);
                s.C.Set(p.X - k, p.Y - ((k + 1) / 2), roofTile.Scale(60));
            }
        }

        Facade(s, face, 0, [new Storey(0, 6, [new Opening(Hole.Loft, 3, 1, 2, 3)])]);
        // Little gable roof: two tiled edges meeting over the face, a plaster triangle inside.
        for (int uu = -1; uu <= 8; uu++)
        {
            int peak = 4 - Math.Abs((2 * uu) - 7) / 2;
            for (int v = 6; v < 6 + peak + 2; v++)
            {
                Rgba c = v >= 6 + peak ? roofTile.Shift(v == 6 + peak + 1 ? 16 : 0) : uu is >= 1 and <= 6 ? PlasterAt(face, uu, v) : roofTile.Scale(80);
                Pt p = face.At(uu, v);
                s.C.Set(p.X, p.Y, c);
            }
        }
    }

    // A two-storey bay window on the right wall: front face pushed `depth` px out, glazed, under a small tiled cap.
    private static void Oriel(Sketch s, Wall w, int u0, int width, int v0, int height, Rgba? capColor = null)
    {
        if (s.Mode == Build.Frame)
        {
            return;
        }

        Rgba cover = capColor ?? RoofTile;
        const int depth = 3;
        for (int v = v0; v < v0 + height; v++)
        {
            for (int k = 1; k < depth; k++)
            {
                Pt p = w.Out(w.At(u0, v), k);
                s.C.Set(p.X, p.Y, Plaster.Scale(72));
            }
        }

        for (int u = u0; u < u0 + width; u++)
        {
            for (int v = v0; v < v0 + height; v++)
            {
                bool post = u == u0 || u == u0 + width - 1 || (u - u0) % 3 == 0;
                bool rail = v == v0 || v == v0 + height - 1;
                bool glass = !post && !rail && v >= v0 + 2 && v < v0 + height - 1;
                Rgba c = post || rail ? Timber : glass ? (v == v0 + height - 2 ? Glass.Shift(-10) : Glass) : PlasterAt(w, u, v);
                Pt p = w.Out(w.At(u, v), depth);
                s.C.Tag = glass ? Glow.Window : Glow.None;
                s.C.Set(p.X, p.Y, c);
                s.C.Tag = Glow.None;
            }

            // Cap and a corbel below.
            for (int k = 0; k <= depth; k++)
            {
                Pt cap = w.Out(w.At(u, v0 + height), k);
                s.C.Set(cap.X, cap.Y, k == depth ? cover.Scale(70) : cover.Shift(k * 4));
                s.C.Set(cap.X, cap.Y - 1, cover.Shift(14));
            }

            for (int k = 0; k < depth; k++)
            {
                if (u - u0 >= k && u0 + width - 1 - u >= k)
                {
                    Pt corbel = w.Out(w.At(u, v0 - 1 - k), depth - k);
                    s.C.Set(corbel.X, corbel.Y, Timber.Scale(80));
                }
            }
        }
    }

    // ---- Buildings ------------------------------------------------------------------------------------------------

    // Level I a small single-storey cottage, II taller with a dormer, III two storeys with a jettied upper floor and an
    // oriel; all half-timbered on a stone footing under a gable roof with a chimney.
    // Step 3a (VIS-11): the look follows the era, not the level. The village (the plain frames, `s.Era` null): timber and plaster
    // on a low footing under thatch. The town: a stone ground floor under tiles. The fortress: walls of stone all the way up under
    // slate, no timber or bay.
    private static void House(Sketch s, Geo g, int level)
    {
        (int a, int b, int h, int footing, int roofH) = level switch
        {
            1 => (18, 24, 11, 2, 10),
            2 => (20, 28, 14, 3, 12),
            3 => (22, 28, 22, 3, 12),
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
        bool fortress = s.Era == "fortress";
        Rgba tile = s.Era is null ? Thatch : fortress ? Slate : RoofTile;
        s.Thatch = s.Era is null;
        footing = fortress ? h : s.Era == "town" ? (level == 1 ? 6 : 7) : footing;
        Box box = Box.Centred(g.Cx, g.Cy, a, b);
        Roof roof = Roof.Of(box, h, roofH);
        s.Body = box;
        s.WallH = h;
        BackSlope(s, roof, tile);
        switch (level)
        {
            case 1:
                Facade(s, box.LeftWall, footing, [new Storey(0, h, [new Opening(Hole.Window, 7, 4, 4, 4)])]);
                Gable(s, box.LeftWall, h, roofH, new Opening(Hole.Loft, 8, h + 3, 2, 2), fortress);
                Facade(s, box.RightWall, footing, [new Storey(0, h, [new Opening(Hole.Door, 4, 0, 4, 7), new Opening(Hole.Window, 15, 4, 4, 4)])]);
                break;
            case 2:
                Facade(s, box.LeftWall, footing, [new Storey(0, h, [new Opening(Hole.Window, 8, 6, 4, 5)])]);
                Gable(s, box.LeftWall, h, roofH, new Opening(Hole.Loft, 9, h + 3, 2, 3), fortress);
                Facade(s, box.RightWall, footing, [new Storey(0, h, [new Opening(Hole.Door, 4, 0, 4, 9), new Opening(Hole.Window, 13, 6, 4, 5), new Opening(Hole.Window, 21, 6, 4, 5)])]);
                break;
            default:
                Storey[] left = [new Storey(0, 11, [new Opening(Hole.Window, 9, 4, 4, 4)]), new Storey(11, h, [new Opening(Hole.Window, 4, 14, 4, 5), new Opening(Hole.Window, 14, 14, 4, 5)])];
                Storey[] right = [new Storey(0, 11, [new Opening(Hole.Door, 4, 0, 4, 9), new Opening(Hole.Window, 13, 4, 4, 4), new Opening(Hole.Window, 21, 4, 4, 4)]),
                    new Storey(11, h, [new Opening(Hole.Window, 4, 14, 4, 5)])];
                Facade(s, box.LeftWall, footing, left);
                Gable(s, box.LeftWall, h, roofH, new Opening(Hole.Loft, 10, h + 3, 2, 3), fortress);
                Facade(s, box.RightWall, footing, right);
                if (!fortress)
                {
                    Jetty(s, box.LeftWall, 11);
                    Jetty(s, box.RightWall, 11);
                    Oriel(s, box.RightWall, 13, 11, 13, 8, tile);
                }

                break;
        }

        FrontSlope(s, roof, tile);
        if (level == 2)
        {
            Dormer(s, roof, 8, 38, tile);
        }

        Chimney(s, roof, box.B * 2 / 3, level == 1 ? 5 : 6);
    }

    // The beam between the storeys: a doubled timber band with a shadow line under it.
    private static void Jetty(Sketch s, Wall w, int v)
    {
        for (int u = 0; u < w.Length; u++)
        {
            Put(s, w, u, v, Timber);
            Put(s, w, u, v - 1, Timber.Scale(80));
            if (u % 3 == 1)
            {
                Put(s, w, u, v - 2, Timber.Scale(60));
            }
        }
    }

    // A half-timbered barn: wide double doors on the long wall, a gable end with a loft window (level I) or an open
    // hayloft with a hoist beam (level II); barrels and crates in the yard.
    private static void Storage(Sketch s, Geo g, int level)
    {
        (int a, int b, int h, int footing, int roofH) = level switch { 1 => (22, 34, 12, 2, 13), 2 => (24, 38, 16, 3, 15), _ => (24, 38, 16, 5, 15) };
        Box box = Box.Centred(g.Cx + 2, g.Cy - 1, a, b);
        Roof roof = Roof.Of(box, h, roofH);
        s.Body = box;
        s.WallH = h;

        // Back yard first: a crate stack behind the right end.
        if (s.Mode == Build.Done && level >= 2)
        {
            Crate(s.C, box.Right.X + 1, box.Right.Y + 2, 7);
        }

        BackSlope(s, roof, RoofTile);
        Opening door = level == 1 ? new Opening(Hole.BarnDoor, 12, 0, 10, 10) : new Opening(Hole.BarnDoor, 13, 0, 12, 12);
        Opening[] rightOpenings = level == 1 ? [door, new Opening(Hole.Window, 27, 5, 3, 3)] : [new Opening(Hole.Window, 4, 7, 3, 4), door, new Opening(Hole.Window, 30, 7, 3, 4)];
        Facade(s, box.LeftWall, footing, [new Storey(0, h, level == 1 ? [] : [new Opening(Hole.Window, 10, 7, 3, 4)])]);
        Gable(s, box.LeftWall, h, roofH, level == 1 ? new Opening(Hole.Loft, a / 2 - 1, h + 3, 2, 3) : new Opening(Hole.Hayloft, (a / 2) - 3, h + 2, 6, 6));
        Facade(s, box.RightWall, footing, [new Storey(0, h, rightOpenings)]);
        FrontSlope(s, roof, RoofTile);

        if (s.Mode != Build.Done)
        {
            return;
        }

        // Yard: barrels by the gable end, crates in front.
        Barrel(s.C, box.Left.X + 2, box.Left.Y + 8);
        Barrel(s.C, box.Left.X + 8, box.Left.Y + 11);
        if (level >= 2)
        {
            Barrel(s.C, box.Left.X - 3, box.Left.Y + 4);
            Crate(s.C, box.Front.X - 9, box.Front.Y + 4, 6);
            Crate(s.C, box.Front.X + 31, box.Front.Y - 6, 6);
            Crate(s.C, box.Front.X + 31, box.Front.Y - 12, 5);
        }
        else
        {
            Crate(s.C, box.Front.X + 29, box.Front.Y - 5, 6);
        }
    }

    // An open timber shed at the back of the yard (a half-timbered back wall seen from inside, a stack of logs under a
    // tiled roof on posts); in front a saw bench with a circular blade cutting a log, a log pile on the left and sawn
    // boards stacked on the right. Level II closes the gable end into a half-timbered saw room on a stone footing and adds
    // a sawhorse with a log and a second board stack; level III builds the back wall and the saw room in dressed stone
    // under a slate roof and puts a tiled shed over the board stacks.
    private static void Sawmill(Sketch s, Geo g, int level)
    {
        const int a = 16;
        const int b = 28;
        const int h = 14;
        const int roofH = 10;
        Rgba tile = level == 3 ? Slate : RoofTile;
        Box box = Box.Centred(g.Cx - 2, g.Cy - 7, a, b);
        Roof roof = Roof.Of(box, h, roofH);
        s.Body = box;
        s.WallH = h;

        BackSlope(s, roof, tile);
        Wall back = new(box.Left, b, false);
        Facade(s, back, level switch { 1 => 2, 2 => 5, _ => h }, [new Storey(0, h, [])]);
        if (s.Mode != Build.Frame)
        {
            // Seasoning logs stacked against the back wall.
            for (int i = 0; i < 3; i++)
            {
                Log(s.C, Add(box.Left, 22 - (i * 2), -8 - (i * 3) + 2), Add(box.Left, 8 - (i * 2), -1 - (i * 3) + 2), 3);
            }
        }

        foreach (Pt foot in new[] { box.Left, box.Front, box.Right, box.RightWall.At(b / 2, 0) })
        {
            Post(s.C, foot, h);
        }

        if (level >= 2)
        {
            // The gable end closed into a saw room with a door and a window: half-timbered on stone (II), dressed stone (III).
            Facade(s, box.LeftWall, level == 2 ? 5 : h, [new Storey(0, h, [new Opening(Hole.Door, 3, 0, 4, 8), new Opening(Hole.Window, 10, 5, 3, 4)])]);
        }

        for (int u = 0; u < b; u++)
        {
            Put(s, box.RightWall, u, h - 1, Timber);
        }

        for (int u = 0; u < a; u++)
        {
            Put(s, box.LeftWall, u, h - 1, Timber);
        }

        Gable(s, box.LeftWall, h, roofH, level >= 2 ? new Opening(Hole.Loft, 7, h + 3, 2, 3) : null);
        FrontSlope(s, roof, tile);

        // Log pile by the gable end: three logs below, two on top, cut ends towards the viewer. The saw room of an upgraded
        // mill has its door there, so the pile moves out towards the yard's left corner and keeps only the bottom row.
        (int, int)[] pile = level == 1 ? [(-29, 6), (-24, 8), (-19, 10), (-27, 2), (-22, 4)] : [(-31, 8), (-26, 10), (-21, 12)];
        foreach ((int dx, int dy) in pile)
        {
            Log(s.C, new Pt(g.Cx + dx + 12, g.Cy + dy - 6), new Pt(g.Cx + dx, g.Cy + dy), 4);
        }

        if (s.Mode == Build.Frame)
        {
            return;
        }

        if (level >= 2 && s.Mode == Build.Done)
        {
            // A sawhorse in front of the log pile with a log across it, ready for the cross-cut saw.
            Pt horse = new(g.Cx - 13, g.Cy + 15);
            foreach (int dx in new[] { 0, 7 })
            {
                s.C.Line(horse.X + dx - 2, horse.Y, horse.X + dx + 2, horse.Y - 5, Wood.Scale(80));
                s.C.Line(horse.X + dx + 2, horse.Y, horse.X + dx - 2, horse.Y - 5, Wood);
            }

            Log(s.C, Add(horse, 11, -6), Add(horse, -3, -2), 3);
        }

        // Saw bench in the open yard, parallel to the shed: a plank top on two legs, a log on it, the blade through the top.
        Pt benchLeft = new(g.Cx - 4, g.Cy + 11);
        Pt benchRight = new(g.Cx + 14, g.Cy + 2);
        foreach (Pt leg in new[] { benchLeft, benchRight })
        {
            s.C.FillRect(leg.X, leg.Y - 4, 2, 5, Wood.Scale(70));
        }

        for (int i = 0; i < 2; i++)
        {
            s.C.Line(benchLeft.X - 1, benchLeft.Y - 5 + i, benchRight.X + 2, benchRight.Y - 5 + i, i == 0 ? CutWood : CutWood.Scale(70));
        }

        Blade(s.C, new Pt(g.Cx + 6, g.Cy + 1), 5);
        Log(s.C, Add(benchLeft, 9, -10), Add(benchLeft, 1, -6), 4);
        s.C.FillRect(g.Cx + 2, g.Cy + 10, 4, 1, CutWood.Shift(14));
        s.C.FillRect(g.Cx + 1, g.Cy + 11, 6, 1, CutWood.Scale(90));

        // Finished boards stacked by the front right: higher in an upgraded mill, under a tiled shed at level III.
        if (level == 1)
        {
            BoardStack(s.C, new Pt(g.Cx + 19, g.Cy + 9), 4);
        }
        else
        {
            BoardStack(s.C, new Pt(g.Cx + 19, g.Cy + 5), 6);
            BoardStack(s.C, new Pt(g.Cx + 25, g.Cy + 3), 3);
        }

        if (level == 3)
        {
            Canopy(s, Box.Centred(g.Cx + 26, g.Cy, 8, 14), 14, RoofTile);
        }
    }

    // Sawn boards stacked `layers` high, running up-right from the front end at `front`.
    private static void BoardStack(Canvas c, Pt front, int layers)
    {
        for (int layer = 0; layer < layers; layer++)
        {
            Rgba board = layer % 2 == 0 ? CutWood : CutWood.Shift(-18);
            Pt backEnd = new(front.X + 11, front.Y - 6 - (2 * layer));
            Pt frontEnd = new(front.X, front.Y - (2 * layer));
            c.Line(backEnd.X, backEnd.Y, frontEnd.X, frontEnd.Y, board);
            c.Line(backEnd.X, backEnd.Y + 1, frontEnd.X, frontEnd.Y + 1, board.Scale(70));
        }
    }

    // A free-standing open shed over the ground rectangle `ground`: a tiled mono-pitch roof `h` px up at the front edge
    // and 3 px higher at the back, on three posts (the back one is hidden). Draw what stands under it first.
    private static void Canopy(Sketch s, Box ground, int h, Rgba tile)
    {
        Pt back = new(ground.Left.X + ground.B, ground.Left.Y - (ground.B / 2));
        Pt front = Up(ground.Front, h);
        Pt[] poly = [Add(Up(ground.Left, h + 3), -1, 0), Add(front, 0, 1), Add(Up(ground.Right, h), 1, 0), Up(back, h + 3)];
        TiledPlane(s, poly, front, new Pt(2, -1), new Pt(ground.Left.X - ground.Front.X, ground.Left.Y - ground.Front.Y - 3), tile, s.Flipped ? 86 : 100);
        Pt right = Up(ground.Right, h);
        Pt left = Up(ground.Left, h + 3);
        s.C.Line(front.X, front.Y + 1, right.X + 1, right.Y + 1, Timber.Shift(10));
        s.C.Line(front.X, front.Y + 2, right.X + 1, right.Y + 2, Timber.Scale(70));
        s.C.Line(left.X - 1, left.Y, front.X, front.Y + 1, Timber.Shift(10));
        foreach (Pt foot in new[] { ground.Left, ground.Front, ground.Right })
        {
            Post(s.C, foot, foot == ground.Left ? h + 2 : h);
        }
    }

    // A stone yard: a lean-to (a half-timbered back wall with a mono-pitch tiled roof on posts) over a workbench with a
    // half-cut block; cut blocks stacked in a pyramid on the left, rough stones on the right. Level II puts the walls on a
    // tall stone base, adds a second bench and a timber derrick lifting a block; level III builds the walls in dressed
    // stone under a slate roof and adds a hand cart loaded with blocks.
    private static void Stonecutter(Sketch s, Geo g, int level)
    {
        const int a = 12;
        const int b = 30;
        const int high = 16;
        const int low = 10;
        Box box = Box.Centred(g.Cx + 1, g.Cy - 7, a, b);
        s.Body = box;
        s.WallH = high;
        Wall back = new(box.Left, b, false);
        int footing = level switch { 1 => 2, 2 => 7, _ => high };
        Facade(s, back, footing, [new Storey(0, high, [new Opening(Hole.Window, 12, 8, 4, 4)])]);

        // Side wall at the left end, its top sloping from the back wall down to the front post.
        Wall side = box.LeftWall;
        for (int u = 0; u < a; u++)
        {
            int top = high - ((high - low) * u / a);
            for (int v = 0; v < top; v++)
            {
                bool beam = v < 2 || v == top - 1 || u == 0 || u == a - 1 || v == low / 2;
                if (level >= 2 && v < Math.Min(footing, top))
                {
                    bool quoin = u < ((v / 3) % 2 == 0 ? 3 : 2) || u == a - 1 || (u == a - 2 && (v / 3) % 2 == 0);
                    Put(s, side, u, v, quoin ? (v % 3 == 0 ? CutStone.Scale(70) : CutStone.Shift(-10)) : FootingAt(u, v, footing));
                }
                else if (v < 2)
                {
                    Put(s, side, u, v, FootingAt(u, v, 2));
                }
                else if (beam)
                {
                    Put(s, side, u, v, Timber);
                }
                else if (s.Mode != Build.Frame)
                {
                    Put(s, side, u, v, PlasterAt(side, u, v));
                }
            }
        }

        if (s.Mode != Build.Frame)
        {
            // Workbench under the roof: a rough slab with a half-cut block and a chisel on it.
            Cube(s.C, box.Front.X + 10, box.Front.Y - 2, 10, Stone, 50);
            Cube(s.C, box.Front.X + 9, box.Front.Y - 9, 6, CutStone, 62);
            s.C.Line(box.Front.X + 13, box.Front.Y - 12, box.Front.X + 16, box.Front.Y - 15, Steel.Scale(70));
            s.C.Set(box.Front.X + 16, box.Front.Y - 15, Wood);
            if (level >= 2)
            {
                // Level 2 (village era): a second bench for the third worker, with a squared block on it.
                Cube(s.C, box.Front.X + 2, box.Front.Y + 3, 8, Stone, 50);
                Cube(s.C, box.Front.X + 2, box.Front.Y - 3, 5, CutStone, 62);
            }
        }

        foreach (Pt foot in new[] { box.Front, box.Right, box.RightWall.At(b / 2, 0) })
        {
            Post(s.C, foot, low);
        }

        // Mono-pitch roof from the back wall top down to the front plate.
        Pt lt = Up(box.Left, high);
        Pt ft = Up(box.Front, low);
        Pt d = new(lt.X - ft.X, lt.Y - ft.Y);
        Pt[] poly = [Add(ft, -1, 2), Add(box.Right, 3, -low + 1), Add(lt, b + 3, -(b / 2) - 1), Add(lt, -1, 0)];
        TiledPlane(s, poly, Add(ft, 0, 1), new Pt(2, -1), d, level == 3 ? Slate : RoofTile, 100);
        s.C.Line(ft.X - 1, ft.Y + 1, box.Right.X + 2, box.Right.Y - low, Timber.Shift(10));
        s.C.Line(ft.X - 1, ft.Y + 2, box.Right.X + 2, box.Right.Y - low + 1, Timber.Scale(70));
        s.C.Line(lt.X - 1, lt.Y, ft.X - 1, ft.Y + 1, Timber.Shift(10));

        if (s.Mode == Build.Frame)
        {
            return;
        }

        // Rough stones: irregular lumps.
        foreach ((int dx, int dy, int r) in new[] { (19, 7, 3), (24, 5, 3), (22, 10, 2), (27, 8, 2) })
        {
            Disc(s.C, new Pt(g.Cx + dx, g.Cy + dy - r), r, Stone.Shift(-10), Stone.Scale(55));
            s.C.Set(g.Cx + dx - 1, g.Cy + dy - (2 * r) + 1, Stone.Shift(26));
        }

        if (level >= 2 && s.Mode == Build.Done)
        {
            Derrick(s.C, new Pt(g.Cx + 21, g.Cy + 2), new Pt(g.Cx + 11, g.Cy - 16));
        }

        // Cut blocks: three, two and one, back to front within each row.
        foreach ((int dx, int dy) in new[] { (-22, 7), (-18, 9), (-14, 11), (-20, 2), (-16, 4), (-18, -3) })
        {
            Cube(s.C, g.Cx + dx, g.Cy + dy, 8, CutStone, 62);
        }

        if (level == 3 && s.Mode == Build.Done)
        {
            // A two-wheeled hand cart in the front yard with two dressed blocks on its bed.
            Pt cart = new(g.Cx + 4, g.Cy + 12);
            s.C.Line(cart.X - 10, cart.Y - 1, cart.X - 4, cart.Y - 4, Wood.Scale(80));
            Cube(s.C, cart.X, cart.Y, 10, Wood.Shift(10), 50);
            Cube(s.C, cart.X - 1, cart.Y - 6, 5, CutStone, 62);
            Cube(s.C, cart.X + 3, cart.Y - 8, 4, CutStone, 62);
            Disc(s.C, new Pt(cart.X + 3, cart.Y - 1), 2, Wood.Scale(70), Timber);
        }
    }

    // A timber derrick: a mast standing on `foot` and a boom from its foot up to `tip`, with a stay rope from the mast top,
    // a hoist rope from the tip and a dressed block hanging on it.
    private static void Derrick(Canvas c, Pt foot, Pt tip)
    {
        Pt top = Up(foot, 22);
        c.FillRect(foot.X - 1, top.Y, 1, 23, Wood.Shift(14));
        c.FillRect(foot.X, top.Y, 1, 23, Wood.Scale(80));
        c.Line(foot.X - 2, foot.Y, foot.X - 5, foot.Y + 2, Wood.Scale(70));
        c.Line(foot.X + 1, foot.Y, foot.X + 4, foot.Y + 2, Wood.Scale(70));
        Beam(c, Up(foot, 4), tip, 0, Wood);
        Beam(c, Up(foot, 5), Up(tip, 1), 0, Wood.Shift(16));
        c.Line(top.X, top.Y, tip.X, tip.Y - 1, CutWood.Scale(70));
        c.Set(top.X, top.Y - 1, Timber);
        Disc(c, Add(top, 0, 3), 1, Steel.Scale(70), Steel.Scale(45));
        int hang = tip.Y + 12;
        c.Line(tip.X, tip.Y + 1, tip.X, hang - 5, CutWood.Scale(70));
        Cube(c, tip.X, hang, 6, CutStone, 62);
    }

    private static void Post(Canvas c, Pt foot, int height)
    {
        c.FillRect(foot.X - 1, foot.Y - height, 1, height + 1, Timber.Shift(18));
        c.FillRect(foot.X, foot.Y - height, 1, height + 1, Timber);
    }

    // Field stages: s0 pegged-out plot, s1 tidy furrows, s2 green sprouts, s3 ripe wheat. Furrows run parallel to the
    // top-right edge; a grass rim frames the plot. A wheat field grows instead: s1 green shoots in the furrows, s2 tall
    // green wheat, s3 golden ears.
    private static Canvas Field(Geo g, int stage, bool wheat)
    {
        if (stage == 0)
        {
            return Staked(new Canvas(g.W, g.H), g);
        }

        if (wheat)
        {
            return WheatField(g, stage);
        }

        Canvas c = new(g.W, g.H);
        Rgba soil = Rgba.Hex(0x7A5A3A);
        Rgba rim = Rgba.Hex(0x5E9A44);
        c.FillPolygon(Diamond(g.Cx, g.Cy, g.Hw, g.Hh), rim);
        c.FillAndOutline(Diamond(g.Cx, g.Cy, g.Hw - 4, g.Hh - 2), soil, soil.Scale(60));
        Pt[] d = Diamond(g.Cx, g.Cy, g.Hw - 6, g.Hh - 3);
        const int rows = 9;
        const int steps = 14;
        for (int i = 1; i < rows; i++)
        {
            Pt a = Lerp(d[0], d[3], i, rows);
            Pt z = Lerp(d[1], d[2], i, rows);
            c.Line(a.X, a.Y + 1, z.X, z.Y + 1, soil.Scale(62));
            c.Line(a.X, a.Y, z.X, z.Y, soil.Shift(10));
            c.Line(a.X, a.Y - 1, z.X, z.Y - 1, soil.Shift(24));
        }

        if (stage == 1)
        {
            return c;
        }

        Rgba sprout = Rgba.Hex(0x5BB04A);
        for (int i = 1; i < rows; i++)
        {
            Pt a = Lerp(d[0], d[3], i, rows);
            Pt z = Lerp(d[1], d[2], i, rows);
            for (int u = 1; u < steps; u++)
            {
                Pt p = Lerp(a, z, u, steps);
                uint h = TileArt.Hash(310, (uint)i, (uint)u);
                if (stage == 2)
                {
                    c.FillRect(p.X, p.Y - 2, 1, 2, sprout.Scale(80));
                    c.Set(p.X - 1, p.Y - 3, sprout.Shift(24));
                    c.Set(p.X + 1, p.Y - 3, sprout);
                }
                else if (u % 2 == i % 2 || h % 5 == 0)
                {
                    // The ripe vegetable patch (UI v2 wave 2): rows of cabbages, carrots and beets in the icon ramps.
                    Vegetable(c, p, i % 3, h);
                }
            }
        }

        return c;
    }

    // One ripe vegetable standing on soil point p: 0 cabbage, 1 carrot, 2 beet. Lit from the top left like the icons.
    private static void Vegetable(Canvas c, Pt p, int kind, uint h)
    {
        int x = p.X, y = p.Y;
        Rgba dirt = Rgba.Hex(0x4E3420);
        c.FillRect(x - 2, y, 5, 1, dirt);
        switch (kind)
        {
            case 0:
                // Spread outer leaves, a pale round head, a highlight on its top left.
                foreach ((int dx, int dy) in new[] { (-3, -1), (3, -1), (-2, -2), (2, -2) })
                {
                    c.Set(x + dx, y + dy, Ramps.LeafD[3]);
                }

                c.FillRect(x - 2, y - 1, 5, 1, Ramps.Cabb[1]);
                c.FillRect(x - 1, y - 3, 3, 2, Ramps.Cabb[2]);
                c.FillRect(x - 1, y - 4, 2, 1, Ramps.Cabb[3]);
                c.Set(x - 1, y - 3, Ramps.Cabb[3]);
                c.Set(x - 1, y - 4, Ramps.Cabb[4]);
                c.Set(x + 1, y - 2, Ramps.Cabb[1]);
                c.Set(x, y - 2, Ramps.Cabb[0]);
                break;
            case 1:
                // Feathery tops and an orange shoulder showing above the soil.
                int lean = (int)(h % 3) - 1;
                c.Set(x + lean, y - 6, Ramps.Leaf[4]);
                c.Set(x - 1, y - 5, Ramps.Leaf[3]);
                c.Set(x + 1, y - 5, Ramps.Leaf[3]);
                c.Set(x, y - 4, Ramps.Leaf[2]);
                c.Set(x - 1, y - 3, Ramps.Leaf[2]);
                c.Set(x + 1, y - 3, Ramps.Leaf[1]);
                c.Set(x, y - 2, Ramps.LeafD[2]);
                c.FillRect(x - 1, y - 1, 2, 1, Ramps.Carrot[3]);
                c.Set(x + 1, y - 1, Ramps.Carrot[2]);
                c.Set(x, y, Ramps.Carrot[1]);
                break;
            default:
                // Dark leaves on red stems over a round red root.
                c.Set(x - 2, y - 5, Ramps.Leaf[2]);
                c.Set(x - 1, y - 5, Ramps.Leaf[3]);
                c.Set(x + 1, y - 6, Ramps.LeafD[3]);
                c.Set(x + 2, y - 5, Ramps.LeafD[2]);
                c.Set(x - 1, y - 4, Ramps.Wine[3]);
                c.Set(x + 1, y - 4, Ramps.Wine[2]);
                c.Set(x, y - 3, Ramps.Wine[3]);
                c.FillRect(x - 1, y - 2, 3, 2, Ramps.Wine[2]);
                c.Set(x - 1, y - 2, Ramps.Wine[4]);
                c.Set(x + 1, y - 1, Ramps.Wine[1]);
                break;
        }
    }

    // Ring of rounded stones with lit tops around an ash bed, crossed logs and a low ember glow (the animated flame
    // campfire_fire is drawn over it by the game).
    private static void Campfire(Canvas c, Geo g)
    {
        c.FillEllipse(g.Cx - 8, g.Cy - 4, 16, 8, Rgba.Hex(0x4A4440));
        c.FillEllipse(g.Cx - 6, g.Cy - 3, 12, 6, Rgba.Hex(0x5E5650));
        int[,] ring = { { -10, -1 }, { -8, 3 }, { -3, 5 }, { 3, 5 }, { 8, 3 }, { 10, -1 }, { 7, -4 }, { 2, -5 }, { -3, -5 }, { -8, -4 } };
        for (int i = 0; i < ring.GetLength(0); i++)
        {
            int x = g.Cx + ring[i, 0] - 2;
            int y = g.Cy + ring[i, 1] - 1;
            Rgba stone = i % 3 == 0 ? Stone.Shift(-10) : i % 3 == 1 ? Stone : Stone.Shift(8);
            c.FillRect(x, y, 4, 3, stone);
            c.FillRect(x + 1, y - 1, 2, 1, stone);
            c.FillRect(x + 1, y - 1, 2, 1, stone.Shift(26));
            c.Set(x, y, stone.Shift(18));
            c.FillRect(x, y + 2, 4, 1, stone.Scale(62));
            c.Set(x + 3, y + 1, stone.Scale(75));
        }

        Rgba log = Rgba.Hex(0x7C521F);
        for (int k = -1; k <= 0; k++)
        {
            c.Line(g.Cx - 6, g.Cy + 2 + k, g.Cx + 5, g.Cy - 3 + k, k == 0 ? log : log.Scale(60));
            c.Line(g.Cx - 5, g.Cy - 3 + k, g.Cx + 6, g.Cy + 2 + k, k == 0 ? log.Shift(14) : log.Scale(60));
        }

        c.Set(g.Cx - 6, g.Cy + 2, CutWood);
        c.Set(g.Cx + 6, g.Cy + 2, CutWood);
        Rgba ember = Rgba.Hex(0xE8641B);
        Rgba yellow = Rgba.Hex(0xFFD23F);
        c.FillPolygon([new Pt(g.Cx - 3, g.Cy), new Pt(g.Cx, g.Cy - 6), new Pt(g.Cx + 3, g.Cy)], ember);
        c.FillPolygon([new Pt(g.Cx - 1, g.Cy), new Pt(g.Cx, g.Cy - 3), new Pt(g.Cx + 2, g.Cy)], yellow);
    }

    // A log lying from `back` to `front`, `thick` pixels tall, its light cut end facing the viewer.
    private static void Log(Canvas c, Pt back, Pt front, int thick)
    {
        for (int i = 0; i < thick; i++)
        {
            Rgba shade = i == 0 ? Bark.Shift(26) : i == thick - 1 ? Bark.Scale(60) : Bark;
            c.Line(back.X, back.Y - thick + 1 + i, front.X, front.Y - thick + 1 + i, shade);
        }

        int r = (thick / 2) + 1;
        Pt end = new(front.X, front.Y - (thick / 2));
        Disc(c, end, r, CutWood, Bark.Scale(60));
        c.Set(end.X, end.Y, CutWood.Scale(75));
    }

    // Circular saw blade standing upright with its centre at `hub`: steel disc, darker teeth on the rim, dark hub.
    private static void Blade(Canvas c, Pt hub, int r)
    {
        Disc(c, hub, r, Steel, Steel.Scale(55));
        foreach ((int dx, int dy) in new[] { (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1) })
        {
            int len = dx != 0 && dy != 0 ? r * 3 / 4 : r;
            c.Set(hub.X + (dx * (len + 1)), hub.Y + (dy * (len + 1)), Steel.Scale(45));
        }

        c.Line(hub.X - (r / 2), hub.Y - (r / 2), hub.X + (r / 2), hub.Y + (r / 2), Steel.Shift(30));
        c.FillRect(hub.X - 1, hub.Y - 1, 2, 2, Timber);
    }

    // Filled disc of radius `r` around `centre` with a 1px rim; all integer.
    private static void Disc(Canvas c, Pt centre, int r, Rgba fill, Rgba rim)
    {
        int outer = (r * r) + r;
        int inner = ((r - 1) * (r - 1)) + r - 1;
        for (int dy = -r; dy <= r; dy++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                int d = (dx * dx) + (dy * dy);
                if (d <= outer)
                {
                    c.Set(centre.X + dx, centre.Y + dy, d <= inner ? fill : rim);
                }
            }
        }
    }

    // An upright barrel standing on (x, y) (its bottom-left): staves, two iron hoops and a lit lid.
    private static void Barrel(Canvas c, int x, int y)
    {
        Rgba wood = Rgba.Hex(0x9A6A3A);
        for (int i = 0; i < 6; i++)
        {
            Rgba stave = i == 0 ? wood.Scale(75) : i >= 4 ? wood.Scale(70 + ((5 - i) * 10)) : i == 1 ? wood.Shift(14) : wood;
            int bulge = i is 0 or 5 ? 1 : 0;
            c.FillRect(x + i, y - 7 + bulge, 1, 7 - (2 * bulge) + 1, stave);
        }

        c.FillRect(x, y - 5, 6, 1, Rgba.Hex(0x4A4A50));
        c.FillRect(x, y - 2, 6, 1, Rgba.Hex(0x4A4A50));
        c.FillEllipse(x, y - 9, 6, 3, wood.Shift(26));
        c.Set(x + 1, y - 8, wood.Scale(70));
        c.Set(x + 4, y - 8, wood.Scale(70));
    }

    // A small cube whose bottom corner is at (x, y).
    private static void Crate(Canvas c, int x, int y, int size) => Cube(c, x, y, size, Rgba.Hex(0xA9783F), 40);

    // A small cube of `color` whose bottom corner is at (x, y): darker left face, full right face, lighter top; the
    // outline is `color` scaled to `outlinePercent`.
    private static void Cube(Canvas c, int x, int y, int size, Rgba color, int outlinePercent)
    {
        int hw = size / 2;
        int hh = Math.Max(1, size / 4);
        Pt bottom = new(x, y);
        Pt left = new(x - hw, y - hh);
        Pt right = new(x + hw, y - hh);
        Rgba outline = color.Scale(outlinePercent);
        c.FillAndOutline([left, bottom, Up(bottom, size - hh), Up(left, size - hh)], color.Scale(78), outline);
        c.FillAndOutline([bottom, right, Up(right, size - hh), Up(bottom, size - hh)], color, outline);
        Pt tb = Up(bottom, size - hh);
        c.FillAndOutline([Up(left, size - hh), new Pt(tb.X, tb.Y - hh), Up(right, size - hh), tb], color.Shift(22), outline);
    }

    // ---- Construction stages ---------------------------------------------------------------------------------------

    // Index of the first pixel row that has any opaque pixel.
    private static int FirstRow(Canvas c)
    {
        for (int y = 0; y < c.Height; y++)
        {
            for (int x = 0; x < c.Width; x++)
            {
                if (c.Get(x, y).A != 0)
                {
                    return y;
                }
            }
        }

        return c.Height - 1;
    }

    // Keeps the bottom `thirds`/3 of the silhouette (rows from the first opaque row down to the frame bottom).
    private static Canvas Crop(Canvas final, int thirds)
    {
        int first = FirstRow(final);
        int span = final.Height - first;
        int cut = final.Height - (span * thirds / 3);
        Canvas c = new(final.Width, final.Height);
        c.Blit(final, 0, cut, final.Width, final.Height - cut, 0, cut);
        return c;
    }

    // Footprint pegged out with rope and four stakes, over a faint ghost of the finished building.
    private static Canvas Staked(Canvas final, Geo g)
    {
        Canvas c = new(final.Width, final.Height);
        for (int y = 0; y < final.Height; y++)
        {
            for (int x = 0; x < final.Width; x++)
            {
                Rgba p = final.Get(x, y);
                if (p.A != 0)
                {
                    c.Set(x, y, p with { A = (byte)(p.A * 30 / 100) });
                }
            }
        }

        Pt[] foot = Foot(g);
        c.FillPolygon(foot, Dirt with { A = 150 });
        Rgba rope = Rgba.Hex(0xE6D8A8);
        Pt[] ring = [foot[0], foot[1] with { X = foot[1].X - 1 }, foot[2] with { Y = foot[2].Y - 1 }, foot[3]];
        c.Outline(ring, rope);
        Rgba red = Rgba.Hex(0xD7263D);
        foreach (Pt corner in ring)
        {
            Pt tip = Up(corner, 5);
            c.Line(corner.X, corner.Y, tip.X, tip.Y, Wood);
            c.Set(tip.X, tip.Y, red);
            c.Set(tip.X, tip.Y + 1, red);
        }

        return c;
    }

    private static Canvas Planks(BuildingSpec b, Canvas c, Geo g)
    {
        int pw = 4 + (2 * (b.Width + b.Height));
        (int Dx, int Dy)[] piles = g.Small ? [(0, g.Hh / 3)] : [(-g.Hw * 2 / 3, g.Hh / 4), (g.Hw * 2 / 3, g.Hh / 4)];
        Rgba[] shades = [Rgba.Hex(0xD8B27A), Rgba.Hex(0xC59A5E), Rgba.Hex(0xB68A50)];
        foreach ((int dx, int dy) in piles)
        {
            int baseY = g.Cy + dy;
            for (int i = 0; i < 3; i++)
            {
                int x = g.Cx + dx - (pw / 2) + (i == 1 ? 1 : 0);
                int y = baseY - (2 * i) - 2;
                c.FillRect(x, y, pw, 2, shades[i]);
                c.FillRect(x, y + 1, pw, 1, shades[i].Scale(72));
                c.Set(x, y, shades[i].Scale(55));
                c.Set(x + pw - 1, y, shades[i].Scale(55));
            }
        }

        return c;
    }

    // Scaffolding around the plastered shell: poles a little out from the left, front and right corners, ledgers at the
    // wall top and half way, planks on the upper ledger, a ladder against the front wall.
    private static Canvas Scaffold(Sketch s)
    {
        Canvas c = s.C;
        Box box = s.Body ?? throw new InvalidOperationException("A building shell reports its body.");
        int height = s.WallH + 2;
        Pt[] posts = [Add(box.Left, -2, 2), Add(box.Front, 0, 3), Add(box.Right, 2, 2)];
        Rgba light = Rgba.Hex(0xC9A06A);
        Pt[] tops = posts.Select(p => Up(p, height)).ToArray();
        Pt[] mids = posts.Select(p => Up(p, height / 2)).ToArray();

        c.Line(posts[0].X, posts[0].Y, tops[1].X, tops[1].Y, light.Scale(85));
        c.Line(posts[1].X, posts[1].Y, tops[2].X, tops[2].Y, light.Scale(85));
        foreach (Pt[] row in new[] { tops, mids })
        {
            c.Line(row[0].X, row[0].Y, row[1].X, row[1].Y, light);
            c.Line(row[1].X, row[1].Y, row[2].X, row[2].Y, light);
            c.Line(row[0].X, row[0].Y + 1, row[1].X, row[1].Y + 1, Wood);
            c.Line(row[1].X, row[1].Y + 1, row[2].X, row[2].Y + 1, Wood);
        }

        for (int i = 0; i < posts.Length; i++)
        {
            c.Line(posts[i].X, posts[i].Y, tops[i].X, tops[i].Y, Wood);
            c.Line(posts[i].X + 1, posts[i].Y, tops[i].X + 1, tops[i].Y, light);
        }

        // Ladder leaning on the right wall.
        Pt foot = box.RightWall.Out(box.RightWall.At(box.B / 3, 0), 4);
        Pt head = box.RightWall.At(box.B / 3, height / 2 + 2);
        c.Line(foot.X, foot.Y, head.X, head.Y, Wood);
        c.Line(foot.X + 3, foot.Y - 1, head.X + 3, head.Y - 1, Wood);
        for (int k = 1; k < 5; k++)
        {
            Pt a = Lerp(foot, head, k, 5);
            c.Line(a.X, a.Y, a.X + 3, a.Y - 1, light);
        }

        return c;
    }
}
