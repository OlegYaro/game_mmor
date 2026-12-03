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
/// <param name="Cape">Cape colour (the hero, ADR 0018), if any.</param>
/// <param name="Garb">Clothing details of a profession drawn over the torso after the belt and the apron (UI v2 wave 8:
/// plaid, mail and tabard, suspenders, a vest, a patch); the flag is true for a view from behind.</param>
public sealed record DollStyle(Rgba Cloth, Rgba Pants, Rgba? Hair, Action<Canvas, bool>? Hat, ToolKind WalkTool, ToolKind WorkTool, Rgba? Apron = null, Rgba? Pack = null, bool Robe = false, Rgba? Belt = null, Rgba? SkinColor = null,
    Rgba? Cape = null, Action<Canvas, bool>? Garb = null);

/// <summary>
/// A shared jointed "doll" (legs, torso, arms, head, tool) drawn facing one diagonal and mirrored for the other.
/// The hero and every resident profession are styles of this doll; <c>se</c>/<c>ne</c> are drawn, <c>sw</c>/<c>nw</c> mirrored.
/// The poses come from <see cref="DollPoses"/> (ADR 0018). Hair, skin and trousers carry a palette tag in the alpha channel
/// (<see cref="HairAlpha"/>, <see cref="SkinAlpha"/>, <see cref="PantsAlpha"/>): invisible as they are, the game's creature
/// shader recolours them for the look variants of residents and townsfolk.
/// </summary>
public static class DollArt
{
    /// <summary>The four screen directions: se = +x on the map, sw = +y, ne = -y, nw = -x.</summary>
    public static readonly IReadOnlyList<string> Directions = ["se", "sw", "ne", "nw"];

    /// <summary>Walk frames per direction.</summary>
    public const int WalkFrames = 4;

    /// <summary>Work frames per direction.</summary>
    public const int WorkFrames = 2;

    /// <summary>Alpha of a hair pixel (beard included): the palette tag the creature shader recolours (ADR 0018).</summary>
    public const byte HairAlpha = 254;

    /// <summary>Alpha of a skin pixel (face, hands).</summary>
    public const byte SkinAlpha = 253;

    /// <summary>Alpha of a trousers pixel.</summary>
    public const byte PantsAlpha = 252;

    /// <summary>Alpha of a tunic pixel (torso, sleeves, the guard's tabard): the combat layer gives it the squad's colour (Q18, VIS-20).</summary>
    public const byte TunicAlpha = 251;

    private static readonly Rgba Skin = Rgba.Hex(0xF1C27D);
    private static readonly Rgba Boots = Rgba.Hex(0x4A3320);
    private static readonly Rgba Steel = Rgba.Hex(0xC9CED6);
    private static readonly Rgba Haft = Rgba.Hex(0x8A5A2B);
    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Trim = Rgba.Hex(0xD8A93A);

    /// <summary>Hero style (blue tunic, a crimson cape, sword when walking, axe when chopping).</summary>
    public static readonly DollStyle Hero = new(Rgba.Hex(0x3A6EEA), Rgba.Hex(0x39476B), Rgba.Hex(0x5B3A1E), null, ToolKind.Sword, ToolKind.Axe, Belt: Rgba.Hex(0x7C521F), Cape: Rgba.Hex(0x9B2335));

    /// <summary>Profession id to doll style, in atlas order.</summary>
    public static readonly IReadOnlyList<(string Profession, DollStyle Style)> Residents =
    [
        // UI v2 wave 8: the headgear follows the profession portraits of wave 2 (beanie, felt hat, straw hat with a band, the
        // miner's leather cap with a lamp, the hunter's fur cap with ear flaps), and each profession wears its own garb.
        ("lumberjack", new(Rgba.Hex(0xC0392B), Rgba.Hex(0x3C4A5C), Rgba.Hex(0x6B3A1E), Lumberjack, ToolKind.Axe, ToolKind.Axe, Belt: Rgba.Hex(0x1E1E22), Garb: Plaid)),
        ("stonemason", new(Rgba.Hex(0xB9B6AE), Rgba.Hex(0x5C5F6A), Rgba.Hex(0x7A7A7A), FeltHat, ToolKind.Hammer, ToolKind.Hammer, Apron: Rgba.Hex(0x7C521F), Garb: MasonApron)),
        ("farmer", new(Rgba.Hex(0x5BA24A), Rgba.Hex(0x7A6240), Rgba.Hex(0x5B3A1E), StrawHat, ToolKind.Hoe, ToolKind.Hoe, Garb: Suspenders)),
        ("miner", new(Rgba.Hex(0x4B4F63), Rgba.Hex(0x2C2F3B), null, MinerCap, ToolKind.Pick, ToolKind.Pick, Belt: Rgba.Hex(0xE8892B), Garb: MinerHarness)),
        ("guard", new(Rgba.Hex(0x6B727F), Rgba.Hex(0x30343F), null, GuardHelmet, ToolKind.Spear, ToolKind.Spear, Belt: Rgba.Hex(0xE8C95A), Garb: MailAndTabard)),
        ("specialist", new(Rgba.Hex(0x7B4FB0), Rgba.Hex(0x7B4FB0), null, WizardHat, ToolKind.Book, ToolKind.Book, Robe: true, Garb: RobeTrim)),
        ("craftsman", new(Rgba.Hex(0x3E7C8C), Rgba.Hex(0x4A3F34), Rgba.Hex(0x5B3A1E), Headband, ToolKind.Hammer, ToolKind.Hammer, Apron: Rgba.Hex(0x5A3A22), Garb: ToolPocket)),
        ("builder", new(Rgba.Hex(0xD9A441), Rgba.Hex(0x5E4B33), Rgba.Hex(0x4A3320), BuilderCap, ToolKind.Hammer, ToolKind.Hammer, Belt: Rgba.Hex(0x3A2A18), Garb: Vest)),
        ("hunter", new(Rgba.Hex(0x4E6B3A), Rgba.Hex(0x5A4630), Rgba.Hex(0x3B2A1A), FurCap, ToolKind.Spear, ToolKind.Spear, Pack: Rgba.Hex(0x7A5230), Garb: FurCollar)),
        ("archer", new(Rgba.Hex(0x2F6B4F), Rgba.Hex(0x4A4030), Rgba.Hex(0x5B3A1E), ArcherHood, ToolKind.Bow, ToolKind.Bow, Pack: Rgba.Hex(0x8A5A2B), Belt: Rgba.Hex(0x3A2A18), Garb: Arrows)),
        ("unemployed", new(Rgba.Hex(0x9C9684), Rgba.Hex(0x6E6A5C), Rgba.Hex(0x8A8A8A), null, ToolKind.Bundle, ToolKind.Bundle, Garb: Patched)),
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

    /// <summary>The weapon a style fights with: its walk tool when that is a weapon (the hero's sword), else its work tool; a club for empty hands.</summary>
    public static ToolKind WeaponOf(DollStyle style) => style.WalkTool is ToolKind.Sword or ToolKind.Spear or ToolKind.Bow ? style.WalkTool
        : style.WorkTool is ToolKind.Book or ToolKind.Bundle or ToolKind.Sack or ToolKind.None ? ToolKind.Hammer : style.WorkTool;

    /// <summary>Draws one frame of the cycle of <paramref name="job"/> (one of <see cref="Jobs"/>), 32x32, feet on (16, 24).</summary>
    public static Canvas DrawJob(DollStyle style, string dir, string job, int frame)
    {
        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        (JobPose[] poses, ToolKind tool) = job switch
        {
            "chop" => (DollPoses.ChopPoses, ToolKind.Axe),
            "quarry" => (DollPoses.OverheadPoses, ToolKind.Hammer),
            "mine" => (DollPoses.OverheadPoses, ToolKind.Pick),
            "farm" => (DollPoses.HoePoses, ToolKind.Hoe),
            "craft" => (DollPoses.CraftPoses, ToolKind.Hammer),
            "forage" => (DollPoses.GatherPoses, ToolKind.None),
            "plant" => (DollPoses.PlantPoses, ToolKind.None),
            TrainJob when style.WorkTool == ToolKind.Bow => (DollPoses.ShootPoses, ToolKind.Bow),
            TrainJob => (DollPoses.TrainPoses, ToolKind.Sword),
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

        CapeBehind(c, style, back, 0, pose.ShiftY);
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
            LoosedArrow(c, back, pose);
        }

        if (job == "craft" && frame == 2)
        {
            Rgba spark = Rgba.Hex(0xFFD54A);
            c.Set(25, 19, spark);
            c.Set(28, 18, spark);
            c.Set(27, 21, Rgba.Hex(0xFFF2B0));
        }

        return Finish(mirror ? c.FlippedX() : c);
    }

    /// <summary>
    /// Draws one frame of a fight (<see cref="DollPoses.Strike"/>, ADR 0018): a sword cut, a spear thrust, a blow with an axe,
    /// hammer or club, or a shot, by <see cref="WeaponOf"/>; no drill target in the cell.
    /// </summary>
    public static Canvas DrawStrike(DollStyle style, string dir, int frame)
    {
        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        ToolKind weapon = WeaponOf(style);
        JobPose[] poses = weapon switch
        {
            ToolKind.Bow => DollPoses.ShootPoses,
            ToolKind.Spear => DollPoses.ThrustPoses,
            ToolKind.Sword => DollPoses.TrainPoses,
            _ => DollPoses.BlowPoses,
        };
        JobPose pose = poses[frame];
        Canvas c = new(32, 32);
        CapeBehind(c, style, back, frame % 2 == 0 ? 1 : -1, pose.ShiftY);

        // The front foot steps into the blow on the strike frame.
        Legs(c, style, 0, frame == 2 ? 1 : 0);
        Canvas upper = new(32, 32);
        Upper(upper, style, back, 0, Stance.Strike, weapon, new Hand(pose.Hx, pose.Hy, pose.Tx, pose.Ty), capeSway: frame % 2 == 0 ? 1 : -1);
        c.Blit(upper, 0, 0, 32, 32, pose.ShiftX, pose.ShiftY);
        if (weapon == ToolKind.Bow && frame == 2)
        {
            LoosedArrow(c, back, pose);
        }

        return Finish(mirror ? c.FlippedX() : c);
    }

    // The arrow just loosed from the bow.
    private static void LoosedArrow(Canvas c, bool back, JobPose pose)
    {
        int y = back ? 13 : 15;
        c.Line(pose.Hx + 5, y, pose.Hx + 7, y + 1, Haft);
        c.Set(pose.Hx + 8, y + 1, Steel);
    }

    /// <summary>
    /// Draws one frame of a body animation of <see cref="DollPoses.Anims"/> (idle, carry, sit, cheer, panic, bow, death), 32x32,
    /// feet on (16, 24). The poses are <see cref="DollPoses.PosesOf"/>; the hero's cape sways with the frame.
    /// </summary>
    public static Canvas DrawBody(DollStyle style, string dir, string anim, int frame)
    {
        BodyPose pose = DollPoses.PosesOf(anim)[frame];
        if (anim == DollPoses.Death && frame == DollPoses.LyingFrame)
        {
            return Lying(style, dir);
        }

        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        int sway = anim == DollPoses.Idle ? frame switch { 1 => 1, 3 => -1, _ => 0 } : (pose.LiftLeft - pose.LiftRight);
        Canvas c = new(32, 32);
        if (pose.Legs == LegStance.Sit && anim == DollPoses.Sit)
        {
            SitLog(c);
        }

        CapeBehind(c, style, back, sway, pose.ShiftY);
        Legs(c, style, pose.LiftLeft, pose.LiftRight, pose.Legs);
        Canvas upper = new(32, 32);
        Upper(upper, style, back, 0, Stance.Carry, pose.Tool ? style.WalkTool : ToolKind.None, body: pose, capeSway: sway);
        c.Blit(upper, 0, 0, 32, 32, pose.ShiftX, pose.ShiftY);
        return Finish(mirror ? c.FlippedX() : c);
    }

    // The last death frame: the figure lying on its side on the ground, head towards the facing (drawn standing, turned a
    // quarter and squashed to half its height, so it lies flat in the projection).
    private static Canvas Lying(DollStyle style, string dir)
    {
        bool back = dir[0] == 'n';
        bool mirror = dir[1] == 'w';
        Canvas standing = new(32, 32);
        Legs(standing, style, 0, 0);
        Canvas upper = new(32, 32);
        Upper(upper, style, back, 0, Stance.Carry, ToolKind.None, body: new BodyPose(Blink: true, Tool: false));
        standing.Blit(upper, 0, 0, 32, 32, 0, 0);

        // Turn a quarter clockwise (head to the right) and keep every other row.
        Canvas c = new(32, 32);
        for (int y = 0; y < 32; y += 2)
        {
            for (int x = 0; x < 32; x++)
            {
                // Source of the turned pixel (x, y): standing (y, 31 - x); squashed rows y/2, laid on the ground round y 22.
                Rgba p = standing.Get(y, 31 - x);
                if (p.A != 0)
                {
                    c.Set(x, 14 + (y / 2), p);
                }
            }
        }

        // The weapon dropped beside the body.
        if (style.WalkTool is not (ToolKind.None or ToolKind.Bundle or ToolKind.Book or ToolKind.Sack))
        {
            c.Line(6, 27, 14, 26, style.WalkTool == ToolKind.Sword ? Steel : Haft);
        }

        return Finish(mirror ? c.FlippedX() : c);
    }

    // The log a sitting doll sits on, behind its legs.
    private static void SitLog(Canvas c)
    {
        Rgba bark = Rgba.Hex(0x6B4A2B);
        c.FillAndOutline([new Pt(7, 22), new Pt(25, 22), new Pt(25, 26), new Pt(7, 26)], bark, bark.Scale(50));
        c.FillRect(8, 23, 16, 1, bark.Shift(16));
        c.FillAndOutline([new Pt(24, 22), new Pt(27, 22), new Pt(27, 26), new Pt(24, 26)], Rgba.Hex(0xC9A06A), bark.Scale(50));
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
        int sway = work ? 0 : swing;
        CapeBehind(c, style, back, sway, bob);
        Legs(c, style, liftLeft, liftRight);
        Canvas upper = new(32, 32);
        Upper(upper, style, back, swing, stance, tool, capeSway: sway);
        c.Blit(upper, 0, 0, 32, 32, 0, bob);
        return Finish(mirror ? c.FlippedX() : c);
    }

    // A palette-tagged copy of a colour (ADR 0018): the alpha names the part, the shader recolours it.
    private static Rgba Tagged(Rgba c, byte alpha) => c with { A = alpha };

    // Two legs; a lifted leg is raised 2 px and swung 1 px outwards. Kneeling legs are 3 px shorter, sitting ones bent forward
    // (thighs towards the viewer, boots below). A robe hides the trousers.
    private static void Legs(Canvas c, DollStyle s, int liftLeft, int liftRight, LegStance stance = LegStance.Stand)
    {
        Rgba pants = Tagged(s.Pants, PantsAlpha);
        if (stance == LegStance.Sit)
        {
            foreach ((int x0, int x1) in new[] { (12, 15), (17, 20) })
            {
                c.FillAndOutline([new Pt(x0, 25), new Pt(x1, 25), new Pt(x1, 29), new Pt(x0, 29)], Boots, Boots.Scale(45));
                if (!s.Robe)
                {
                    c.FillAndOutline([new Pt(x0 + 1, 22), new Pt(x1 + 1, 22), new Pt(x1, 26), new Pt(x0, 26)], pants, Tagged(s.Pants.Scale(45), PantsAlpha));
                }
            }

            if (s.Robe)
            {
                c.FillAndOutline([new Pt(10, 21), new Pt(22, 21), new Pt(23, 27), new Pt(9, 27)], s.Cloth, s.Cloth.Scale(45));
            }

            return;
        }

        int drop = stance == LegStance.Kneel ? 3 : 0;
        (int X0, int X1, int Lift)[] legs = [(13 - liftLeft, 16 - liftLeft, liftLeft * 2), (16 + liftRight, 19 + liftRight, liftRight * 2)];
        foreach ((int x0, int x1, int lift) in legs)
        {
            c.FillAndOutline([new Pt(x0, 19 + drop - lift), new Pt(x1, 19 + drop - lift), new Pt(x1, 25 - lift), new Pt(x0, 25 - lift)], Boots, Boots.Scale(45));
            if (!s.Robe)
            {
                c.FillAndOutline([new Pt(x0, 17 + drop - lift), new Pt(x1, 17 + drop - lift), new Pt(x1, 22 + drop - lift), new Pt(x0, 22 + drop - lift)], pants, Tagged(s.Pants.Scale(45), PantsAlpha));
            }
        }

        if (s.Robe)
        {
            c.FillAndOutline([new Pt(10, 12 + drop), new Pt(22, 12 + drop), new Pt(23, 23), new Pt(9, 23)], s.Cloth, s.Cloth.Scale(45));
            c.FillRect(10, 22, 13, 1, s.Cloth.Scale(70));

            // The embroidered seam down the front and the hem's border (UI v2 wave 8).
            c.FillRect(16, 13 + drop, 1, 9 - drop, Trim);
            c.FillRect(11, 21, 11, 1, Trim.Scale(80));
        }
    }

    // The hero's cape seen from the front: behind the whole figure (drawn before the legs), its hem swaying by `sway`.
    private static void CapeBehind(Canvas c, DollStyle s, bool back, int sway, int bob)
    {
        if (s.Cape is not Rgba cape || back)
        {
            return;
        }

        Rgba lining = cape.Scale(70);
        c.FillAndOutline([new Pt(9, 10 + bob), new Pt(23, 10 + bob), new Pt(25 + sway, 24), new Pt(7 + sway, 24)], lining, cape.Scale(40));
        c.FillRect(8 + sway, 22, 2, 2, cape);
        c.FillRect(23 + sway, 22, 2, 2, cape);
    }

    // The hero's cape seen from behind: over the back and the legs, folds swaying, a gold clasp line at the shoulders.
    private static void CapeOver(Canvas c, DollStyle s, int sway)
    {
        if (s.Cape is not Rgba cape)
        {
            return;
        }

        c.FillAndOutline([new Pt(10, 9), new Pt(22, 9), new Pt(24 + sway, 23), new Pt(8 + sway, 23)], cape, cape.Scale(40));
        c.Line(13, 12, 12 + sway, 21, cape.Scale(78));
        c.Line(19, 12, 20 + sway, 21, cape.Scale(78));
        c.FillRect(11, 9, 10, 1, Rgba.Hex(0xE8C95A));
    }

    // Torso, arms, head, headgear and tool, drawn on their own canvas so the whole upper body can bob.
    private readonly record struct Hand(int X, int Y, int TipX, int TipY);

    private static void Upper(Canvas c, DollStyle s, bool back, int swing, Stance stance, ToolKind tool, Hand? pose = null, BodyPose? body = null, int capeSway = 0)
    {
        BodyPose b = body ?? new BodyPose();
        Rgba skin = Tagged(s.SkinColor ?? Skin, SkinAlpha);
        Rgba cloth = Tagged(s.Cloth, TunicAlpha);
        Rgba clothEdge = Tagged(s.Cloth.Scale(45), TunicAlpha);
        Rgba sleeve = Tagged(s.Cloth.Scale(88), TunicAlpha);
        if (s.Pack is Rgba pack && !back)
        {
            c.FillAndOutline([new Pt(19, 6), new Pt(27, 6), new Pt(27, 16), new Pt(19, 16)], pack, pack.Scale(45));
            c.FillRect(20, 9, 7, 1, pack.Scale(70));
            c.FillRect(20, 12, 7, 1, pack.Scale(70));
        }

        // Left arm: hangs and swings opposite to the right one, or reaches to the hand of the pose (raised arms come after the head).
        bool leftRaised = b.LeftX != 0 && b.LeftY < 10;
        if (b.LeftX == 0)
        {
            int leftHand = 18 + swing;
            c.FillAndOutline([new Pt(9, 10), new Pt(12, 10), new Pt(12, leftHand), new Pt(9, leftHand)], sleeve, clothEdge);
            c.FillRect(9, leftHand - 2, 3, 3, skin);
        }
        else if (!leftRaised)
        {
            Arm(c, 10, 11, b.LeftX, b.LeftY, sleeve, skin);
        }

        c.FillAndOutline([new Pt(11, 10), new Pt(21, 10), new Pt(21, 18), new Pt(11, 18)], cloth, clothEdge);
        if (s.Belt is Rgba belt)
        {
            c.FillRect(12, 15, 8, 1, belt);
            c.FillRect(15, 15, 2, 1, Rgba.Hex(0xF2C230));
        }

        if (s.Apron is Rgba apron)
        {
            c.FillAndOutline([new Pt(13, 13), new Pt(19, 13), new Pt(19, 21), new Pt(13, 21)], apron, apron.Scale(55));
        }

        if (!back && s.Cape is null)
        {
            // The neck in the collar's notch.
            c.FillRect(15, 10, 2, 1, Tagged(skin.Scale(82), SkinAlpha));
        }

        s.Garb?.Invoke(c, back);

        if (s.Pack is Rgba backPack && back)
        {
            c.FillAndOutline([new Pt(11, 7), new Pt(21, 7), new Pt(21, 19), new Pt(11, 19)], backPack, backPack.Scale(45));
            for (int y = 10; y < 19; y += 3)
            {
                c.FillRect(12, y, 8, 1, backPack.Scale(70));
            }
        }

        if (back)
        {
            CapeOver(c, s, capeSway);
        }

        // Head and headgear on their own canvas: a glance or a nod moves them together.
        Canvas head = new(32, 32);
        Head(head, s, back, skin, b.Blink);
        c.Blit(head, 0, 0, 32, 32, b.HeadDx, b.HeadDy);
        if (s.Cape is Rgba cape && !back)
        {
            // The clasp of the cape at the throat.
            c.FillRect(13, 10, 6, 1, cape.Scale(80));
            c.FillRect(15, 10, 2, 1, Rgba.Hex(0xE8C95A));
        }

        if (leftRaised)
        {
            Arm(c, 10, 11, b.LeftX, b.LeftY, sleeve, skin);
        }

        // Right arm and tool: a hand of the body pose (empty or a gesture), the hand of a tool cycle, or the stance's hand.
        if (b.RightX != 0)
        {
            Arm(c, 21, 11, b.RightX, b.RightY, sleeve, skin);
            return;
        }

        (int hx, int hy) = pose is { } given ? (given.X, given.Y) : stance switch
        {
            Stance.Raise => (23, 8),
            Stance.Strike => (24, 16),
            _ => (22, 18 - swing),
        };
        if (stance == Stance.Carry)
        {
            c.FillAndOutline([new Pt(20, 10), new Pt(23, 10), new Pt(23, hy), new Pt(20, hy)], sleeve, clothEdge);
        }
        else
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                c.Line(21 + dx, 11, hx + dx, hy, sleeve);
            }
        }

        DrawTool(c, tool, stance, back, hx, hy, pose);
        c.FillRect(hx - 1, hy - 1, 3, 3, skin);
    }

    // An arm from the shoulder (sx, sy) to the hand (hx, hy): a 3 px sleeve and the hand.
    private static void Arm(Canvas c, int sx, int sy, int hx, int hy, Rgba sleeve, Rgba skin)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            c.Line(sx + dx, sy, hx + dx, hy, sleeve);
        }

        c.FillRect(hx - 1, hy - 1, 3, 3, skin);
    }

    // Head: face and eyes from the front (closed in a blink), plain hair from behind; then the headgear.
    private static void Head(Canvas c, DollStyle s, bool back, Rgba skin, bool blink)
    {
        Pt[] head = [new Pt(14, 2), new Pt(18, 2), new Pt(20, 4), new Pt(20, 8), new Pt(18, 10), new Pt(14, 10), new Pt(12, 8), new Pt(12, 4)];
        Rgba hair = Tagged(s.Hair ?? Rgba.Hex(0x3B2A1A), HairAlpha);
        if (back)
        {
            c.FillAndOutline(head, hair, Tagged(hair.Scale(50), HairAlpha));
            c.FillRect(14, 8, 4, 2, Tagged(hair.Scale(80), HairAlpha));
        }
        else
        {
            c.FillAndOutline(head, skin, Tagged(skin.Scale(45), SkinAlpha));
            if (s.Hair is Rgba h)
            {
                c.FillPolygon([new Pt(13, 4), new Pt(14, 3), new Pt(18, 3), new Pt(19, 4), new Pt(19, 6), new Pt(13, 6)], Tagged(h, HairAlpha));
            }

            Rgba eye = blink ? Tagged(skin.Scale(70), SkinAlpha) : Black;
            c.Set(15, 7, eye);
            c.Set(18, 7, eye);
        }

        s.Hat?.Invoke(c, back);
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

    // A red headband; from behind its knot and two short tails.
    private static void Headband(Canvas c, bool back)
    {
        Rgba band = Rgba.Hex(0xD7263D);
        c.FillRect(12, 4, 8, 2, band);
        c.FillRect(12, 5, 8, 1, band.Scale(78));
        if (back)
        {
            c.FillRect(15, 4, 2, 2, band.Scale(62));
            c.Set(15, 6, band.Scale(78));
            c.Set(17, 7, band.Scale(78));
        }
    }

    // The lumberjack: a wine beanie with a turned-up cuff (as on his portrait) and the beard.
    private static void Lumberjack(Canvas c, bool back)
    {
        Rgba wool = Rgba.Hex(0x8E2A2E);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], wool, wool.Scale(45));
        c.FillRect(12, 4, 8, 2, wool.Scale(78));
        c.FillRect(13, 4, 6, 1, wool.Shift(26));
        c.Set(15, 2, wool.Shift(30));
        if (!back)
        {
            Rgba beard = Tagged(Rgba.Hex(0x6B3A1E), HairAlpha);
            c.FillRect(14, 8, 4, 3, beard);
            c.Set(13, 8, beard);
            c.Set(18, 8, beard);
            c.Set(15, 9, Tagged(Rgba.Hex(0x6B3A1E).Scale(70), HairAlpha));
        }
    }

    // Plaid: darker stripes across the tunic every third pixel, darkest where they cross (the belt row is left alone).
    private static void Plaid(Canvas c, bool back)
    {
        Rgba shirt = Rgba.Hex(0xC0392B);
        for (int y = 11; y <= 16; y++)
        {
            for (int x = 12; x <= 19; x++)
            {
                bool col = (x - 12) % 3 == 1;
                bool row = (y - 11) % 3 == 1;
                if (y != 15 && (col || row))
                {
                    c.Set(x, y, shirt.Scale(col && row ? 48 : 70));
                }
            }
        }
    }

    // The stonemason's felt hat: a low crown with a band and a narrow brim (his portrait's hat).
    private static void FeltHat(Canvas c, bool back)
    {
        Rgba felt = Rgba.Hex(0x5A6070);
        c.FillAndOutline([new Pt(13, 5), new Pt(13, 2), new Pt(14, 1), new Pt(18, 1), new Pt(19, 2), new Pt(19, 5)], felt, felt.Scale(45));
        c.FillRect(14, 2, 3, 1, felt.Shift(28));
        c.FillRect(13, 4, 6, 1, Rgba.Hex(0x2A2C32));
        c.FillAndOutline([new Pt(10, 5), new Pt(22, 5), new Pt(22, 7), new Pt(10, 7)], felt.Scale(85), felt.Scale(40));
    }

    // Stone dust on the apron and a pocket with a chisel.
    private static void MasonApron(Canvas c, bool back)
    {
        if (back)
        {
            c.Line(13, 11, 19, 11, Rgba.Hex(0x7C521F).Scale(70)); // the apron's strings
            return;
        }

        Rgba leather = Rgba.Hex(0x7C521F);
        c.FillRect(14, 17, 3, 2, leather.Scale(70));
        c.Set(17, 16, Steel);
        c.Set(17, 17, Steel.Scale(70));
        c.Set(14, 14, Rgba.Hex(0xC9C2B2));
        c.Set(17, 19, Rgba.Hex(0xC9C2B2));
    }

    // Overall straps over the shirt (tagged as trousers, they take the look's trousers colour) with brass buttons.
    private static void Suspenders(Canvas c, bool back)
    {
        Rgba strap = Tagged(Rgba.Hex(0x7A6240), PantsAlpha);
        if (back)
        {
            c.Line(13, 11, 18, 17, strap);
            c.Line(18, 11, 13, 17, strap);
            return;
        }

        c.FillRect(13, 11, 1, 7, strap);
        c.FillRect(18, 11, 1, 7, strap);
        c.FillRect(13, 16, 6, 2, strap);
        c.Set(13, 12, Rgba.Hex(0xE8C95A));
        c.Set(18, 12, Rgba.Hex(0xE8C95A));
    }

    private static void BuilderCap(Canvas c, bool back)
    {
        Rgba cap = Rgba.Hex(0xC8861E);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], cap, cap.Scale(45));
        c.FillRect(14, 2, 3, 1, cap.Shift(34));
        c.FillRect(11, 5, 10, 2, cap.Scale(80));
        if (!back)
        {
            c.FillRect(17, 6, 5, 1, cap.Scale(62)); // the peak
        }
    }

    // A leather vest over the shirt and a tool belt with pouches and a folding rule.
    private static void Vest(Canvas c, bool back)
    {
        Rgba leather = Rgba.Hex(0x7C4A26);
        if (back)
        {
            c.FillRect(12, 11, 8, 4, leather);
            c.FillRect(12, 11, 8, 1, leather.Shift(24));
            return;
        }

        c.FillRect(12, 11, 3, 4, leather);
        c.FillRect(17, 11, 3, 4, leather);
        c.Set(12, 11, leather.Shift(24));
        c.Set(17, 11, leather.Shift(24));
        c.FillRect(12, 16, 3, 2, leather.Scale(80));
        c.FillRect(17, 16, 3, 2, leather.Scale(80));
        c.Set(16, 16, Rgba.Hex(0xE8C95A));
        c.Set(16, 17, Rgba.Hex(0xE8C95A).Scale(70));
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

    // The archer's arrows over the shoulder: shafts out of the quiver on the back, red and white fletchings.
    private static void Arrows(Canvas c, bool back)
    {
        (int x0, int top) = back ? (19, 3) : (21, 2);
        for (int i = 0; i < 3; i++)
        {
            int x = x0 + (i * 2);
            int y = top + (i % 2);
            c.FillRect(x, y + 2, 1, 4, Haft);
            c.Set(x, y, Rgba.Hex(0xE9E2CF));
            c.Set(x, y + 1, Rgba.Hex(0xC8324B));
        }
    }

    // The hunter's fur cap with ear flaps (his portrait's cap).
    private static void FurCap(Canvas c, bool back)
    {
        Rgba fur = Rgba.Hex(0x86603A);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], fur, fur.Scale(45));
        c.FillRect(12, 4, 8, 2, Rgba.Hex(0xD8BC90));
        c.Set(14, 2, fur.Shift(30));
        c.Set(17, 2, fur.Shift(30));
        c.FillAndOutline([new Pt(11, 4), new Pt(13, 4), new Pt(13, 9), new Pt(11, 9)], fur, fur.Scale(45));
        c.FillAndOutline([new Pt(19, 4), new Pt(21, 4), new Pt(21, 9), new Pt(19, 9)], fur, fur.Scale(45));
    }

    // A fur collar on the shoulders and the quiver strap across the chest.
    private static void FurCollar(Canvas c, bool back)
    {
        Rgba fur = Rgba.Hex(0xAE8A5E);
        c.FillRect(12, 10, 8, 1, fur);
        c.Set(13, 11, fur.Scale(80));
        c.Set(18, 11, fur.Scale(80));
        if (!back)
        {
            c.Line(13, 11, 19, 17, Rgba.Hex(0x55311A));
        }
    }

    private static void StrawHat(Canvas c, bool back)
    {
        Rgba straw = Rgba.Hex(0xE8C95A);
        c.FillAndOutline([new Pt(8, 5), new Pt(12, 2), new Pt(20, 2), new Pt(24, 5), new Pt(24, 6), new Pt(8, 6)], straw, straw.Scale(55));
        c.FillRect(12, 0, 8, 3, straw.Shift(-16));
        c.FillRect(13, 0, 3, 1, straw.Shift(14));

        // The green band of the farmer's portrait and the weave of the brim.
        c.FillRect(12, 2, 8, 1, Rgba.Hex(0x447A30));
        for (int x = 9; x < 24; x += 3)
        {
            c.Set(x, 5, straw.Scale(80));
        }
    }

    // The miner's leather skullcap with an oil lamp on a bracket, its flame burning above the brow (his portrait's cap).
    private static void MinerCap(Canvas c, bool back)
    {
        Rgba leather = Rgba.Hex(0x5A3A22);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], leather, leather.Scale(45));
        c.FillRect(14, 2, 3, 1, leather.Shift(30));
        c.FillRect(12, 5, 8, 1, leather.Scale(70));
        if (!back)
        {
            c.FillRect(15, 3, 2, 2, Rgba.Hex(0xC8901E));
            c.Set(15, 1, Rgba.Hex(0xFFD54A));
            c.Set(16, 1, Rgba.Hex(0xF6903F));
            c.Set(15, 0, Rgba.Hex(0xFFF2A0));
        }
        else
        {
            c.Set(19, 4, Rgba.Hex(0xC8901E));
        }
    }

    // The miner's leather harness with a soot-dark shirt front.
    private static void MinerHarness(Canvas c, bool back)
    {
        Rgba strap = Rgba.Hex(0x55311A);
        c.Line(12, 11, 19, 14, strap);
        if (!back)
        {
            c.Set(14, 16, Rgba.Hex(0x2E2A30));
            c.Set(18, 12, Rgba.Hex(0x2E2A30));
        }
    }

    private static void GuardHelmet(Canvas c, bool back)
    {
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], Steel, Steel.Scale(45));
        c.FillRect(13, 2, 3, 1, Steel.Shift(30));
        c.FillRect(12, 5, 8, 1, Steel.Scale(72));
        if (!back)
        {
            c.FillRect(15, 6, 2, 2, Steel.Scale(70));
        }

        c.FillRect(15, 0, 2, 2, Rgba.Hex(0xD7263D));
    }

    // Mail rings on the tunic and a red tabard with a gold edge down the front and the back.
    private static void MailAndTabard(Canvas c, bool back)
    {
        Rgba mail = Rgba.Hex(0x6B727F);
        for (int y = 11; y <= 16; y++)
        {
            for (int x = 12 + (y % 2); x <= 19; x += 2)
            {
                c.Set(x, y, mail.Shift(30));
            }
        }

        // The tabard is tagged as the tunic: in a squad it takes the squad's colour (Q18), out of one it stays red.
        Rgba tabard = Tagged(Rgba.Hex(0x9B2A2F), TunicAlpha);
        c.FillRect(14, 10, 4, 8, tabard);
        c.FillRect(14, 10, 1, 8, Rgba.Hex(0xC8901E));
        c.FillRect(17, 10, 1, 8, Rgba.Hex(0xC8901E).Scale(80));
        if (!back)
        {
            c.Set(15, 12, Rgba.Hex(0xE8C95A));
            c.Set(16, 12, Rgba.Hex(0xE8C95A));
            c.Set(15, 13, Rgba.Hex(0xE8C95A).Scale(80));
        }
    }

    private static void WizardHat(Canvas c, bool back)
    {
        Rgba hat = Rgba.Hex(0x4B2E83);
        c.FillAndOutline([new Pt(16, 0), new Pt(21, 5), new Pt(11, 5)], hat, hat.Scale(50));
        c.FillRect(10, 4, 12, 2, hat);
        c.FillRect(11, 5, 10, 1, hat.Scale(72));
        c.Set(15, 1, hat.Shift(40));
        if (!back)
        {
            c.FillRect(15, 2, 2, 2, Rgba.Hex(0xF2C230));
        }
    }

    // A gold collar and the seam of the robe's bodice, a rope belt with a pouch.
    private static void RobeTrim(Canvas c, bool back)
    {
        c.FillRect(12, 10, 8, 1, Trim);
        c.FillRect(16, 11, 1, 4, Trim);
        c.FillRect(12, 15, 8, 1, Rgba.Hex(0xC9A448));
        if (!back)
        {
            c.FillRect(13, 16, 2, 2, Rgba.Hex(0x7C4A26));
        }
    }

    // The craftsman's apron pocket with a chisel and a folding rule; rolled sleeves.
    private static void ToolPocket(Canvas c, bool back)
    {
        if (back)
        {
            c.Line(12, 12, 19, 12, Rgba.Hex(0x5A3A22).Scale(70));
            return;
        }

        Rgba leather = Rgba.Hex(0x5A3A22);
        c.FillRect(14, 17, 4, 2, leather.Scale(72));
        c.Set(15, 15, Steel);
        c.Set(15, 16, Haft);
        c.Set(17, 16, Rgba.Hex(0xE8C95A));
    }

    // A patched, worn tunic and a rope for a belt.
    private static void Patched(Canvas c, bool back)
    {
        Rgba patch = Rgba.Hex(0x7C6A4E);
        int x = back ? 13 : 17;
        c.FillRect(x, 12, 2, 2, patch);
        c.Set(x + 2, 12, patch.Scale(60));
        c.FillRect(12, 15, 8, 1, Rgba.Hex(0xC9A448));
        c.Set(back ? 18 : 13, 16, Rgba.Hex(0xC9A448).Scale(80));
    }

    // Light from the top left (the Pix light): the warm tone a lit edge mixes in, and the cool dark of a shaded edge.
    private static readonly Rgba LitTone = new(255, 244, 214);
    private static readonly Rgba ShadeTone = new(36, 28, 52);
    private static readonly Rgba InkTone = new(24, 16, 22);

    /// <summary>
    /// The Pix finish of a doll frame (UI v2 wave 8, FINAL-SPEC §6), applied after the mirroring so the light always comes from
    /// the top left like on the icons and portraits: a pixel of a part whose top or left meets the air or a darker part takes
    /// the lit tone, one whose right or bottom does takes the shade; the silhouette of the thick parts takes the dark ink of
    /// the selective outline (softer on the lit side), while thin parts (hafts, blades, strings, feathers) keep their
    /// colours so they stay readable at map zoom. The alpha (the palette tag of the creature shader) is kept.
    /// </summary>
    public static Canvas Finish(Canvas src)
    {
        Canvas lit = new(src.Width, src.Height);
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                Rgba p = src.Get(x, y);
                if (p.A == 0)
                {
                    continue;
                }

                int l = Luma(p);
                Rgba q = p;
                if (!IsInk(p) && l >= 28)
                {
                    bool tl = Bounds(src, x - 1, y, l) || Bounds(src, x, y - 1, l);
                    bool br = Bounds(src, x + 1, y, l) || Bounds(src, x, y + 1, l);
                    q = tl && !br ? Blend(p, LitTone, 22) : br && !tl ? Blend(p, ShadeTone, 26) : p;
                }

                lit.Set(x, y, q);
            }
        }

        Canvas c = new(src.Width, src.Height);
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                Rgba p = lit.Get(x, y);
                if (p.A == 0)
                {
                    continue;
                }

                bool airR = !src.IsSet(x + 1, y);
                bool airD = !src.IsSet(x, y + 1);
                bool airL = !src.IsSet(x - 1, y);
                bool airU = !src.IsSet(x, y - 1);
                bool edge = airR || airD || airL || airU;
                bool thick = (!airR || Deep(src, x, y, -1, 0)) && (!airL || Deep(src, x, y, 1, 0))
                    && (!airD || Deep(src, x, y, 0, -1)) && (!airU || Deep(src, x, y, 0, 1));
                c.Set(x, y, edge && thick ? Blend(p, InkTone, airR || airD ? 64 : 40) : p);
            }
        }

        return c;
    }

    private static int Luma(Rgba p) => ((299 * p.R) + (587 * p.G) + (114 * p.B)) / 1000;

    // The eyes and the hammer's outline are pure ink: they bound nothing (a face is not shaded round its eyes).
    private static bool IsInk(Rgba p) => p.R == Black.R && p.G == Black.G && p.B == Black.B;

    // True when the neighbour ends the part: the air, or a clearly darker pixel (the part's own outline or the next part).
    private static bool Bounds(Canvas c, int x, int y, int luma)
    {
        Rgba n = c.Get(x, y);
        return n.A == 0 || (!IsInk(n) && Luma(n) * 100 < luma * 62);
    }

    // True when two more opaque pixels lie inward from (x, y) in the direction (dx, dy): the part is at least 3 px thick there.
    private static bool Deep(Canvas c, int x, int y, int dx, int dy) => c.IsSet(x + dx, y + dy) && c.IsSet(x + (2 * dx), y + (2 * dy));

    // Mixes `percent` of `to` into `p` (integer, rounded), keeping p's alpha.
    private static Rgba Blend(Rgba p, Rgba to, int percent) => new(
        (byte)(((p.R * (100 - percent)) + (to.R * percent) + 50) / 100),
        (byte)(((p.G * (100 - percent)) + (to.G * percent) + 50) / 100),
        (byte)(((p.B * (100 - percent)) + (to.B * percent) + 50) / 100),
        p.A);
}
