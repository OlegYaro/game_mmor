namespace ArtGen;

/// <summary>Tool a doll holds in its right hand.</summary>
public enum ToolKind
{
    /// <summary>Empty hand.</summary>
    None,

    /// <summary>Sword (carried only).</summary>
    Sword,

    /// <summary>Woodcutting axe.</summary>
    Axe,

    /// <summary>Pickaxe.</summary>
    Pick,

    /// <summary>Hoe.</summary>
    Hoe,

    /// <summary>Stone hammer.</summary>
    Hammer,

    /// <summary>Spear.</summary>
    Spear,

    /// <summary>Burlap sack.</summary>
    Sack,

    /// <summary>Open book.</summary>
    Book,

    /// <summary>Bundle on a stick.</summary>
    Bundle,

    /// <summary>Short bow.</summary>
    Bow,
}

/// <summary>Arm pose of the right hand.</summary>
public enum Stance
{
    /// <summary>Tool held at the side.</summary>
    Carry,

    /// <summary>Wind-up above the shoulder.</summary>
    Raise,

    /// <summary>Strike or push forward.</summary>
    Strike,
}

/// <summary>Look of one doll: colours, headgear and what it carries.</summary>
/// <param name="Cloth">Tunic colour.</param>
/// <param name="Pants">Trousers colour.</param>
/// <param name="Hair">Hair colour; null falls back to dark brown under headgear.</param>
/// <param name="Hat">Headgear drawn over the head; the flag is true for a view from behind.</param>
/// <param name="WalkTool">Tool carried while walking.</param>
/// <param name="WorkTool">Tool used while working.</param>
/// <param name="Apron">Apron colour, if any.</param>
/// <param name="Pack">Backpack colour, if any.</param>
/// <param name="Robe">True for a long robe instead of trousers.</param>
/// <param name="Belt">Belt colour, if any.</param>
/// <param name="SkinColor">Skin colour; null is the default human skin.</param>
public sealed record DollStyle(Rgba Cloth, Rgba Pants, Rgba? Hair, Action<Canvas, bool>? Hat, ToolKind WalkTool, ToolKind WorkTool, Rgba? Apron = null, Rgba? Pack = null, bool Robe = false, Rgba? Belt = null, Rgba? SkinColor = null);

/// <summary>
/// A shared jointed "doll" (legs, torso, arms, head, tool) drawn facing one diagonal and mirrored for the other.
/// The hero and every resident profession are styles of this doll; <c>se</c>/<c>ne</c> are drawn, <c>sw</c>/<c>nw</c> mirrored.
/// </summary>
public static class DollArt
{
    /// <summary>The four screen directions: se = +x on the map, sw = +y, ne = -y, nw = -x.</summary>
    public static readonly IReadOnlyList<string> Directions = ["se", "sw", "ne", "nw"];

    /// <summary>Walk frames per direction.</summary>
    public const int WalkFrames = 4;

    /// <summary>Work frames per direction.</summary>
    public const int WorkFrames = 2;

    private static readonly Rgba Skin = Rgba.Hex(0xF1C27D);
    private static readonly Rgba Boots = Rgba.Hex(0x4A3320);
    private static readonly Rgba Steel = Rgba.Hex(0xC9CED6);
    private static readonly Rgba Haft = Rgba.Hex(0x8A5A2B);
    private static readonly Rgba Black = new(20, 20, 24);

    /// <summary>Hero style (blue tunic, sword when walking, axe when chopping).</summary>
    public static readonly DollStyle Hero = new(Rgba.Hex(0x3A6EEA), Rgba.Hex(0x39476B), Rgba.Hex(0x5B3A1E), null, ToolKind.Sword, ToolKind.Axe, Belt: Rgba.Hex(0x7C521F));

    /// <summary>Profession id to doll style, in atlas order.</summary>
    public static readonly IReadOnlyList<(string Profession, DollStyle Style)> Residents =
    [
        ("lumberjack", new(Rgba.Hex(0xC0392B), Rgba.Hex(0x3C4A5C), Rgba.Hex(0x6B3A1E), Beard, ToolKind.Axe, ToolKind.Axe, Belt: Rgba.Hex(0x1E1E22))),
        ("stonemason", new(Rgba.Hex(0xB9B6AE), Rgba.Hex(0x5C5F6A), Rgba.Hex(0x7A7A7A), null, ToolKind.Hammer, ToolKind.Hammer, Apron: Rgba.Hex(0x7C521F))),
        ("farmer", new(Rgba.Hex(0x5BA24A), Rgba.Hex(0x7A6240), Rgba.Hex(0x5B3A1E), StrawHat, ToolKind.Hoe, ToolKind.Hoe)),
        ("miner", new(Rgba.Hex(0x4B4F63), Rgba.Hex(0x2C2F3B), null, MinerHelmet, ToolKind.Pick, ToolKind.Pick, Belt: Rgba.Hex(0xE8892B))),
        ("guard", new(Rgba.Hex(0x7E2A2F), Rgba.Hex(0x30343F), null, GuardHelmet, ToolKind.Spear, ToolKind.Spear, Belt: Rgba.Hex(0xE8C95A))),
        ("specialist", new(Rgba.Hex(0x7B4FB0), Rgba.Hex(0x7B4FB0), null, WizardHat, ToolKind.Book, ToolKind.Book, Robe: true)),
        ("craftsman", new(Rgba.Hex(0x3E7C8C), Rgba.Hex(0x4A3F34), Rgba.Hex(0x5B3A1E), Headband, ToolKind.Hammer, ToolKind.Hammer, Apron: Rgba.Hex(0x5A3A22))),
        ("builder", new(Rgba.Hex(0xD9A441), Rgba.Hex(0x5E4B33), Rgba.Hex(0x4A3320), BuilderCap, ToolKind.Hammer, ToolKind.Hammer, Apron: Rgba.Hex(0x8A6A3C), Belt: Rgba.Hex(0x3A2A18))),
        ("hunter", new(Rgba.Hex(0x4E6B3A), Rgba.Hex(0x5A4630), Rgba.Hex(0x3B2A1A), HunterCap, ToolKind.Spear, ToolKind.Spear, Pack: Rgba.Hex(0x7A5230))),
        ("archer", new(Rgba.Hex(0x2F6B4F), Rgba.Hex(0x4A4030), Rgba.Hex(0x5B3A1E), ArcherHood, ToolKind.Bow, ToolKind.Bow, Pack: Rgba.Hex(0x8A5A2B), Belt: Rgba.Hex(0x3A2A18))),
        ("unemployed", new(Rgba.Hex(0x9C9684), Rgba.Hex(0x6E6A5C), Rgba.Hex(0x8A8A8A), null, ToolKind.Bundle, ToolKind.Bundle)),
    ];

    private static readonly Rgba OrcSkin = Rgba.Hex(0x7E9468);

    /// <summary>Enemy fighter id (the unit id without the faction prefix) to doll style: orcs are green-grey with tusks.</summary>
    public static readonly IReadOnlyList<(string Unit, DollStyle Style)> Enemies =
    [
        ("orc_warrior", new(Rgba.Hex(0x5A4632), Rgba.Hex(0x3A3328), null, OrcCrest, ToolKind.Axe, ToolKind.Axe, Belt: Rgba.Hex(0x1E1E22), SkinColor: OrcSkin)),
        ("orc_archer", new(Rgba.Hex(0x6B5A3A), Rgba.Hex(0x4A4030), null, OrcCrest, ToolKind.Bow, ToolKind.Bow, Pack: Rgba.Hex(0x4A3320), SkinColor: OrcSkin)),
        ("orc_rider", new(Rgba.Hex(0x7A2E2E), Rgba.Hex(0x30281E), null, OrcCrest, ToolKind.Spear, ToolKind.Spear, Belt: Rgba.Hex(0xE8892B), SkinColor: OrcSkin)),

        // M5 slice C3: the people of a human town: militia and archers of the garrison in blue, peaceful townsfolk with a bundle.
        ("human_militia", new(Rgba.Hex(0x2F5FA8), Rgba.Hex(0x3A3F4F), null, GuardHelmet, ToolKind.Spear, ToolKind.Spear, Belt: Rgba.Hex(0xD8D2C0))),
        ("human_archer", new(Rgba.Hex(0x3B6E9E), Rgba.Hex(0x4A4030), Rgba.Hex(0x6B4A2B), ArcherHood, ToolKind.Bow, ToolKind.Bow, Pack: Rgba.Hex(0x8A5A2B))),
        ("human_townsfolk", new(Rgba.Hex(0xB89B6A), Rgba.Hex(0x6A5A44), Rgba.Hex(0x7A4A24), null, ToolKind.Bundle, ToolKind.Bundle, Apron: Rgba.Hex(0xE9DDC0))),

        // Slice 1d: the orc camp's peaceful peons, in a ragged hide tunic with a bundle, without a crest or weapon.
        ("orc_peon", new(Rgba.Hex(0x8A6E4A), Rgba.Hex(0x4E4234), null, null, ToolKind.Bundle, ToolKind.Bundle, Belt: Rgba.Hex(0x3A2A18), SkinColor: OrcSkin)),
    ];

    /// <summary>Frames of a per-job work cycle (<see cref="Jobs"/>).</summary>
    public const int JobFrames = 4;

    /// <summary>
    /// Job (and hero gathering) animations by name: the job names of <c>JobKinds.Names</c> that have a pose. Each is a
    /// <see cref="JobFrames"/>-frame loop; the hero uses <c>chop</c>, <c>quarry</c>, <c>mine</c> and <c>forage</c>.
    /// </summary>
    public static readonly IReadOnlyList<string> Jobs = ["chop", "plant", "quarry", "forage", "farm", "craft", "mine"];

    /// <summary>Job animations a profession gets besides the generic <c>work</c> cell (an unemployed resident can take any job).</summary>
    public static IReadOnlyList<string> JobsOf(string profession) => profession switch
    {
        "lumberjack" => ["chop", "plant"],
        "stonemason" => ["quarry"],
        "farmer" => ["farm", "forage"],
        "miner" => ["mine"],
        "craftsman" => ["craft"],
        "guard" => [TrainJob],
        "archer" => [TrainJob],
        "unemployed" => Jobs,
        _ => [],
    };

    /// <summary>
    /// The soldiers' drill (<c>JobKind.Train</c>): a guard cuts at a straw dummy standing in front of it, an archer (25.10.2026:
    /// archers drill at the barracks) shoots at a round straw target, in its facing direction (in the same cell: the game turns
    /// the soldier away from its barracks, so the dummy or the target stands outside).
    /// </summary>
    public const string TrainJob = "train";

    // One pose of a job cycle: right hand and tool tip in upper-body coordinates, and how the whole upper body is moved.
    private readonly record struct JobPose(int Hx, int Hy, int Tx, int Ty, int ShiftX, int ShiftY);

    private static readonly JobPose[] ChopPoses =
    [
        new(23, 8, 27, 2, 0, -1),
        new(24, 12, 29, 10, 1, 0),
        new(25, 16, 29, 21, 1, 1),
        new(23, 13, 26, 9, 0, 0),
    ];

    private static readonly JobPose[] OverheadPoses =
    [
        new(23, 6, 24, 1, 0, 0),
        new(24, 10, 25, 5, 0, 0),
        new(24, 16, 26, 22, 1, 1),
        new(23, 13, 24, 8, 0, 0),
    ];

    private static readonly JobPose[] HoePoses =
    [
        new(23, 10, 27, 4, 0, 0),
        new(24, 13, 28, 12, 1, 0),
        new(24, 16, 27, 23, 2, 2),
        new(23, 15, 26, 19, 1, 1),
    ];

    private static readonly JobPose[] CraftPoses =
    [
        new(23, 9, 24, 4, 0, -1),
        new(24, 12, 25, 9, 0, 0),
        new(24, 15, 25, 19, 0, 1),
        new(23, 11, 24, 6, 0, 0),
    ];

    // Bending down to pick or dig: no tool, the hand reaches the ground (upper body shifted down and forward).
    private static readonly JobPose[] GatherPoses =
    [
        new(24, 18, 0, 0, 2, 3),
        new(25, 20, 0, 0, 2, 4),
        new(24, 15, 0, 0, 1, 3),
        new(22, 13, 0, 0, 0, 1),
    ];

    // A sword cut: raised over the head, swinging, the blade level in the dummy, the follow-through.
    private static readonly JobPose[] TrainPoses =
    [
        new(22, 7, 20, 0, 0, -1),
        new(24, 9, 29, 4, 1, 0),
        new(25, 13, 31, 13, 1, 0),
        new(23, 15, 27, 20, 0, 1),
    ];

    // A shot: the bow raised, drawn, loosed (the arrow flies to the target), lowered.
    private static readonly JobPose[] ShootPoses =
    [
        new(23, 12, 0, 0, 0, 0),
        new(24, 11, 0, 0, 0, -1),
        new(24, 11, 0, 0, 1, -1),
        new(23, 13, 0, 0, 0, 0),
    ];

    private static readonly JobPose[] PlantPoses =
    [
        new(23, 17, 0, 0, 1, 5),
        new(24, 19, 0, 0, 2, 5),
        new(24, 19, 0, 0, 2, 5),
        new(23, 18, 0, 0, 1, 5),
    ];

    /// <summary>Draws one frame of the cycle of <paramref name="job"/> (one of <see cref="Jobs"/>), 32x32, feet on (16, 24).</summary>
    public static Canvas DrawJob(DollStyle style, string dir, string job, int frame)
    {
        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        (JobPose[] poses, ToolKind tool) = job switch
        {
            "chop" => (ChopPoses, ToolKind.Axe),
            "quarry" => (OverheadPoses, ToolKind.Hammer),
            "mine" => (OverheadPoses, ToolKind.Pick),
            "farm" => (HoePoses, ToolKind.Hoe),
            "craft" => (CraftPoses, ToolKind.Hammer),
            "forage" => (GatherPoses, ToolKind.None),
            "plant" => (PlantPoses, ToolKind.None),
            TrainJob when style.WorkTool == ToolKind.Bow => (ShootPoses, ToolKind.Bow),
            TrainJob => (TrainPoses, ToolKind.Sword),
            _ => throw new ArgumentException("Unknown job animation " + job, nameof(job)),
        };
        bool shoots = job == TrainJob && tool == ToolKind.Bow;
        JobPose pose = poses[frame];
        Canvas c = new(32, 32);
        if (job == "craft" && back)
        {
            Anvil(c);
        }

        if (job == TrainJob && back)
        {
            DrillTarget(c, shoots, back, frame);
        }

        Legs(c, style, 0, 0);
        if (job == "craft" && !back)
        {
            Anvil(c);
        }

        Canvas upper = new(32, 32);
        Upper(upper, style, back, 0, Stance.Strike, tool, new Hand(pose.Hx, pose.Hy, pose.Tx, pose.Ty));
        if (job == "forage" && frame >= 2)
        {
            upper.FillRect(pose.Hx, pose.Hy - 2, 2, 2, Rgba.Hex(0xC8324B));
            upper.Set(pose.Hx + 2, pose.Hy - 1, Rgba.Hex(0x7A2E8E));
        }

        if (job == "plant" && frame >= 2)
        {
            Rgba green = Rgba.Hex(0x4E9A3C);
            upper.FillRect(pose.Hx + 3, pose.Hy - 4, 1, 5, green.Scale(70));
            upper.FillRect(pose.Hx + 2, pose.Hy - 5, 3, 2, green);
        }

        c.Blit(upper, 0, 0, 32, 32, pose.ShiftX, pose.ShiftY);
        if (job == TrainJob && !back)
        {
            DrillTarget(c, shoots, back, frame);
        }

        if (shoots && frame == 2)
        {
            // The loosed arrow on its way to the target.
            int y = back ? 13 : 15;
            c.Line(pose.Hx + 5, y, pose.Hx + 7, y + 1, Haft);
            c.Set(pose.Hx + 8, y + 1, Steel);
        }

        if (job == "craft" && frame == 2)
        {
            Rgba spark = Rgba.Hex(0xFFD54A);
            c.Set(25, 19, spark);
            c.Set(28, 18, spark);
            c.Set(27, 21, Rgba.Hex(0xFFF2B0));
        }

        return mirror ? c.FlippedX() : c;
    }

    // The dummy of a guard, or the round target of an archer.
    private static void DrillTarget(Canvas c, bool shoots, bool back, int frame)
    {
        if (shoots)
        {
            ArcheryTarget(c, back, frame);
        }
        else
        {
            Dummy(c, back, frame);
        }
    }

    // A round straw target on two legs at the cell's edge, rings painted on it; it shakes when the arrow hits (frame 3).
    private static void ArcheryTarget(Canvas c, bool back, int frame)
    {
        Rgba straw = Rgba.Hex(0xD8B45A);
        int x = back ? 26 : 28;
        int foot = back ? 19 : 28;
        int shake = frame == 3 ? 1 : 0;
        c.Line(x - 2, foot, x - 1, foot - 7, Haft.Scale(80));
        c.Line(x + 2, foot, x + 1, foot - 7, Haft.Scale(80));
        int cy = foot - 11;
        c.FillAndOutline([new Pt(x - 3 + shake, cy - 4), new Pt(x + 3 + shake, cy - 4), new Pt(x + 3 + shake, cy + 4), new Pt(x - 3 + shake, cy + 4)], straw, straw.Scale(50));
        c.FillRect(x - 2 + shake, cy - 2, 5, 5, Rgba.Hex(0xE9E2CF));
        c.FillRect(x - 1 + shake, cy - 1, 3, 3, Rgba.Hex(0xC8324B));
        if (frame == 3)
        {
            c.Line(x - 4 + shake, cy, x - 1 + shake, cy, Haft); // the arrow stuck in it
        }
    }

    // A straw training dummy on a post at the sword's reach: in front of the guard (lower in the cell) seen from the front,
    // behind it seen from the back. It rocks and sheds straw on the cut (frame 2).
    private static void Dummy(Canvas c, bool back, int frame)
    {
        Rgba straw = Rgba.Hex(0xD8B45A);
        Rgba sack = Rgba.Hex(0xC9A86A);
        int x = back ? 25 : 27;
        int foot = back ? 20 : 29;
        int lean = frame == 2 ? 1 : 0;
        c.FillRect(x, foot - 15, 1, 15, Haft.Scale(80));
        c.FillRect(x - 1, foot - 1, 3, 1, Haft.Scale(60));
        c.FillRect(x - 3 + lean, foot - 12, 7, 1, Haft);
        c.FillAndOutline([new Pt(x - 2 + lean, foot - 13), new Pt(x + 2 + lean, foot - 13), new Pt(x + 2 + lean, foot - 6), new Pt(x - 2 + lean, foot - 6)], straw, straw.Scale(50));
        c.FillRect(x - 1 + lean, foot - 10, 3, 1, Haft.Scale(70));
        c.FillAndOutline([new Pt(x - 1 + lean, foot - 17), new Pt(x + 1 + lean, foot - 17), new Pt(x + 1 + lean, foot - 14), new Pt(x - 1 + lean, foot - 14)], sack, sack.Scale(50));
        if (frame == 2)
        {
            c.Set(x + 4, foot - 12, straw);
            c.Set(x + 3, foot - 15, straw.Shift(20));
            c.Set(x + 5, foot - 9, straw.Scale(80));
        }
    }

    // A small anvil block in front of the craftsman, at the hammer's reach.
    private static void Anvil(Canvas c)
    {
        Rgba iron = Rgba.Hex(0x50545C);
        c.FillAndOutline([new Pt(21, 21), new Pt(29, 21), new Pt(28, 23), new Pt(22, 23)], iron.Shift(20), Black);
        c.FillRect(23, 23, 4, 3, iron);
        c.FillRect(22, 25, 6, 1, iron.Scale(70));
    }

    /// <summary>Draws one frame (32x32, feet on (16, 24)) of a walk (<paramref name="work"/> false) or work/chop cycle.</summary>
    public static Canvas Draw(DollStyle style, string dir, bool work, int frame)
    {
        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        int liftLeft = 0;
        int liftRight = 0;
        int bob = 0;
        int swing = 0;
        Stance stance = Stance.Carry;
        ToolKind tool = style.WalkTool;
        if (work)
        {
            stance = frame == 0 ? Stance.Raise : Stance.Strike;
            bob = frame == 0 ? -1 : 1;
            tool = style.WorkTool;
        }
        else
        {
            switch (frame)
            {
                case 1: liftLeft = 1; swing = 1; break;
                case 2: bob = -1; break;
                case 3: liftRight = 1; swing = -1; break;
            }
        }

        Canvas c = new(32, 32);
        Legs(c, style, liftLeft, liftRight);
        Canvas upper = new(32, 32);
        Upper(upper, style, back, swing, stance, tool);
        c.Blit(upper, 0, 0, 32, 32, 0, bob);
        return mirror ? c.FlippedX() : c;
    }

    // Two legs; a lifted leg is raised 2 px and swung 1 px outwards. A robe hides the trousers.
    private static void Legs(Canvas c, DollStyle s, int liftLeft, int liftRight)
    {
        (int X0, int X1, int Lift)[] legs = [(13 - liftLeft, 16 - liftLeft, liftLeft * 2), (16 + liftRight, 19 + liftRight, liftRight * 2)];
        foreach ((int x0, int x1, int lift) in legs)
        {
            c.FillAndOutline([new Pt(x0, 19 - lift), new Pt(x1, 19 - lift), new Pt(x1, 25 - lift), new Pt(x0, 25 - lift)], Boots, Boots.Scale(45));
            if (!s.Robe)
            {
                c.FillAndOutline([new Pt(x0, 17 - lift), new Pt(x1, 17 - lift), new Pt(x1, 22 - lift), new Pt(x0, 22 - lift)], s.Pants, s.Pants.Scale(45));
            }
        }

        if (s.Robe)
        {
            c.FillAndOutline([new Pt(10, 12), new Pt(22, 12), new Pt(23, 23), new Pt(9, 23)], s.Cloth, s.Cloth.Scale(45));
            c.FillRect(10, 22, 13, 1, s.Cloth.Scale(70));
        }
    }

    // Torso, arms, head, headgear and tool, drawn on their own canvas so the whole upper body can bob.
    private readonly record struct Hand(int X, int Y, int TipX, int TipY);

    private static void Upper(Canvas c, DollStyle s, bool back, int swing, Stance stance, ToolKind tool, Hand? pose = null)
    {
        if (s.Pack is Rgba pack && !back)
        {
            c.FillAndOutline([new Pt(19, 6), new Pt(27, 6), new Pt(27, 16), new Pt(19, 16)], pack, pack.Scale(45));
            c.FillRect(20, 9, 7, 1, pack.Scale(70));
            c.FillRect(20, 12, 7, 1, pack.Scale(70));
        }

        // Left arm hangs and swings opposite to the right one.
        int leftHand = 18 + swing;
        c.FillAndOutline([new Pt(9, 10), new Pt(12, 10), new Pt(12, leftHand), new Pt(9, leftHand)], s.Cloth.Scale(88), s.Cloth.Scale(45));
        Rgba skin = s.SkinColor ?? Skin;
        c.FillRect(9, leftHand - 2, 3, 3, skin);

        c.FillAndOutline([new Pt(11, 10), new Pt(21, 10), new Pt(21, 18), new Pt(11, 18)], s.Cloth, s.Cloth.Scale(45));
        if (s.Belt is Rgba belt)
        {
            c.FillRect(12, 15, 8, 1, belt);
            c.FillRect(15, 15, 2, 1, Rgba.Hex(0xF2C230));
        }

        if (s.Apron is Rgba apron)
        {
            c.FillAndOutline([new Pt(13, 13), new Pt(19, 13), new Pt(19, 21), new Pt(13, 21)], apron, apron.Scale(55));
        }

        if (s.Pack is Rgba backPack && back)
        {
            c.FillAndOutline([new Pt(11, 7), new Pt(21, 7), new Pt(21, 19), new Pt(11, 19)], backPack, backPack.Scale(45));
            for (int y = 10; y < 19; y += 3)
            {
                c.FillRect(12, y, 8, 1, backPack.Scale(70));
            }
        }

        // Head: face and eyes from the front, plain hair from behind.
        Pt[] head = [new Pt(14, 2), new Pt(18, 2), new Pt(20, 4), new Pt(20, 8), new Pt(18, 10), new Pt(14, 10), new Pt(12, 8), new Pt(12, 4)];
        Rgba hair = s.Hair ?? Rgba.Hex(0x3B2A1A);
        if (back)
        {
            c.FillAndOutline(head, hair, hair.Scale(50));
            c.FillRect(14, 8, 4, 2, hair.Scale(80));
        }
        else
        {
            c.FillAndOutline(head, skin, skin.Scale(45));
            if (s.Hair is Rgba h)
            {
                c.FillPolygon([new Pt(13, 4), new Pt(14, 3), new Pt(18, 3), new Pt(19, 4), new Pt(19, 6), new Pt(13, 6)], h);
            }

            c.Set(15, 7, Black);
            c.Set(18, 7, Black);
        }

        s.Hat?.Invoke(c, back);

        // Right arm and tool.
        (int hx, int hy) = pose is { } given ? (given.X, given.Y) : stance switch
        {
            Stance.Raise => (23, 8),
            Stance.Strike => (24, 16),
            _ => (22, 18 - swing),
        };
        if (stance == Stance.Carry)
        {
            c.FillAndOutline([new Pt(20, 10), new Pt(23, 10), new Pt(23, hy), new Pt(20, hy)], s.Cloth.Scale(88), s.Cloth.Scale(45));
        }
        else
        {
            Rgba sleeve = s.Cloth.Scale(88);
            for (int dx = -1; dx <= 1; dx++)
            {
                c.Line(21 + dx, 11, hx + dx, hy, sleeve);
            }
        }

        DrawTool(c, tool, stance, back, hx, hy, pose);
        c.FillRect(hx - 1, hy - 1, 3, 3, s.SkinColor ?? Skin);
    }

    // The tool in the right hand (hx, hy); the tip position depends on the stance and on the view direction.
    private static void DrawTool(Canvas c, ToolKind tool, Stance stance, bool back, int hx, int hy, Hand? pose = null)
    {
        if (tool == ToolKind.None)
        {
            return;
        }

        (int tx, int ty) = pose is { } given ? (given.TipX, given.TipY) : stance switch
        {
            Stance.Raise => (hx + 3, hy - 7),
            Stance.Strike => back ? (hx + 3, hy - 3) : (hx + 3, hy + 7),
            _ => (hx + 1, hy - 10),
        };
        switch (tool)
        {
            case ToolKind.Sack:
            {
                (int cx, int cy) = stance switch
                {
                    Stance.Raise => (hx + 1, hy - 4),
                    Stance.Strike => (hx + 3, back ? hy - 4 : hy + 4),
                    _ => (hx + 2, hy + 4),
                };
                Rgba burlap = Rgba.Hex(0xC9A86A);
                c.FillAndOutline([new Pt(cx - 3, cy - 3), new Pt(cx + 3, cy - 3), new Pt(cx + 4, cy + 3), new Pt(cx - 4, cy + 3)], burlap, burlap.Scale(45));
                c.FillRect(cx - 1, cy - 4, 3, 1, burlap.Scale(70));
                break;
            }

            case ToolKind.Book:
            {
                (int cx, int cy) = stance switch
                {
                    Stance.Raise => (hx + 1, hy - 4),
                    Stance.Strike => (hx + 2, hy + 2),
                    _ => (hx + 2, hy - 1),
                };
                Rgba book = Rgba.Hex(0xE9E2CF);
                c.FillAndOutline([new Pt(cx - 4, cy - 3), new Pt(cx + 4, cy - 3), new Pt(cx + 4, cy + 3), new Pt(cx - 4, cy + 3)], book, Rgba.Hex(0x7C521F));
                c.FillRect(cx, cy - 3, 1, 6, Rgba.Hex(0x7C521F));
                break;
            }

            case ToolKind.Bow:
            {
                (int bx, int by) = stance == Stance.Carry ? (hx + 2, hy - 6) : (hx + 3, hy - 1);
                c.Line(bx, by - 6, bx + 2, by, Haft);
                c.Line(bx + 2, by, bx, by + 6, Haft);
                c.Line(bx, by - 6, bx, by + 6, Steel.Scale(75));
                break;
            }

            case ToolKind.Sword:
                c.Line(hx, hy, tx, ty, Steel);
                c.Line(hx + 1, hy, tx + 1, ty, Steel.Scale(70));
                c.FillRect(hx - 2, hy - 1, 5, 1, Rgba.Hex(0xF2C230));
                break;
            default:
                c.Line(hx, hy, tx, ty, Haft);
                c.Line(hx + 1, hy, tx + 1, ty, Haft.Scale(70));
                ToolHead(c, tool, tx, ty);
                break;
        }
    }

    private static void ToolHead(Canvas c, ToolKind tool, int tx, int ty)
    {
        switch (tool)
        {
            case ToolKind.Axe:
                c.FillAndOutline([new Pt(tx - 1, ty - 1), new Pt(tx + 4, ty - 2), new Pt(tx + 4, ty + 4), new Pt(tx - 1, ty + 3)], Steel, Steel.Scale(45));
                c.FillRect(tx, ty - 1, 4, 1, Steel.Shift(30));
                break;
            case ToolKind.Pick:
                c.FillAndOutline([new Pt(tx - 5, ty), new Pt(tx, ty - 2), new Pt(tx + 6, ty), new Pt(tx + 6, ty + 2), new Pt(tx, ty), new Pt(tx - 5, ty + 2)], Steel, Steel.Scale(45));
                break;
            case ToolKind.Hoe:
                c.FillAndOutline([new Pt(tx, ty), new Pt(tx + 5, ty + 1), new Pt(tx + 5, ty + 5), new Pt(tx + 2, ty + 5), new Pt(tx + 2, ty + 2), new Pt(tx, ty + 2)], Steel.Scale(80), Steel.Scale(40));
                break;
            case ToolKind.Hammer:
                Rgba iron = Rgba.Hex(0x4A4D55);
                c.FillAndOutline([new Pt(tx - 2, ty - 2), new Pt(tx + 5, ty - 2), new Pt(tx + 5, ty + 4), new Pt(tx - 2, ty + 4)], iron, Black);
                c.FillRect(tx - 1, ty - 1, 5, 1, iron.Shift(40));
                break;
            case ToolKind.Spear:
                c.FillAndOutline([new Pt(tx, ty - 5), new Pt(tx + 3, ty + 1), new Pt(tx - 1, ty + 1)], Steel, Steel.Scale(45));
                break;
            case ToolKind.Bundle:
                Rgba cloth = Rgba.Hex(0xC9B98A);
                c.FillAndOutline([new Pt(tx - 3, ty - 3), new Pt(tx + 4, ty - 3), new Pt(tx + 4, ty + 3), new Pt(tx - 3, ty + 3)], cloth, cloth.Scale(50));
                break;
        }
    }

    // Dark mohawk and two tusks; the thick brow makes the head read as an orc's.
    private static void OrcCrest(Canvas c, bool back)
    {
        Rgba hair = Rgba.Hex(0x1C1A18);
        c.FillRect(14, 1, 4, 3, hair);
        c.FillRect(15, 0, 2, 1, hair);
        if (!back)
        {
            c.FillRect(13, 5, 6, 1, Rgba.Hex(0x3E4A30));
            c.Set(14, 9, Rgba.Hex(0xF2EEDC));
            c.Set(17, 9, Rgba.Hex(0xF2EEDC));
        }
    }

    private static void Headband(Canvas c, bool back) => c.FillRect(12, 4, 8, 2, Rgba.Hex(0xD7263D));

    private static void Beard(Canvas c, bool back)
    {
        if (!back)
        {
            c.FillRect(14, 8, 4, 3, Rgba.Hex(0x6B3A1E));
        }
    }

    private static void BuilderCap(Canvas c, bool back)
    {
        Rgba cap = Rgba.Hex(0x8A5A2B);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], cap, cap.Scale(50));
        c.FillRect(11, 5, 10, 2, cap.Scale(85));
    }

    // A hood with a feather, a quiver strap across the chest from the front.
    private static void ArcherHood(Canvas c, bool back)
    {
        Rgba hood = Rgba.Hex(0x234F3A);
        c.FillAndOutline([new Pt(12, 7), new Pt(12, 3), new Pt(15, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 7)], hood, hood.Scale(50));
        c.FillRect(19, 0, 1, 3, Rgba.Hex(0xD7263D));
        if (!back)
        {
            c.Line(12, 11, 20, 17, Rgba.Hex(0x5A3A22));
        }
    }

    private static void HunterCap(Canvas c, bool back)
    {
        Rgba hood = Rgba.Hex(0x3C5430);
        c.FillAndOutline([new Pt(12, 7), new Pt(12, 3), new Pt(15, 1), new Pt(19, 2), new Pt(20, 4), new Pt(20, 7)], hood, hood.Scale(50));
        c.FillRect(18, 0, 1, 3, Rgba.Hex(0xE8E2CF));
    }

    private static void StrawHat(Canvas c, bool back)
    {
        Rgba straw = Rgba.Hex(0xE8C95A);
        c.FillAndOutline([new Pt(8, 5), new Pt(12, 2), new Pt(20, 2), new Pt(24, 5), new Pt(24, 6), new Pt(8, 6)], straw, straw.Scale(55));
        c.FillRect(12, 0, 8, 3, straw.Shift(-16));
    }

    private static void MinerHelmet(Canvas c, bool back)
    {
        Rgba helmet = Rgba.Hex(0xF2C230);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], helmet, helmet.Scale(50));
        c.FillRect(11, 5, 10, 2, helmet.Scale(85));
        if (!back)
        {
            c.FillRect(15, 2, 2, 2, new Rgba(250, 250, 250));
        }
    }

    private static void GuardHelmet(Canvas c, bool back)
    {
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], Steel, Steel.Scale(45));
        c.FillRect(15, 6, 2, 2, Steel.Scale(70));
        c.FillRect(15, 0, 2, 2, Rgba.Hex(0xD7263D));
    }

    private static void WizardHat(Canvas c, bool back)
    {
        Rgba hat = Rgba.Hex(0x4B2E83);
        c.FillAndOutline([new Pt(16, 0), new Pt(21, 5), new Pt(11, 5)], hat, hat.Scale(50));
        c.FillRect(10, 4, 12, 2, hat);
        if (!back)
        {
            c.FillRect(15, 2, 2, 2, Rgba.Hex(0xF2C230));
        }
    }
}
