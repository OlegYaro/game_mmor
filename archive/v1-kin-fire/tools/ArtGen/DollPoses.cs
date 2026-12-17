namespace ArtGen;

/// <summary>
/// One pose of a tool cycle (work, drill, strike): the right hand and the tool tip in upper-body coordinates, and how the whole
/// upper body is moved.
/// </summary>
/// <param name="Hx">Right hand x.</param>
/// <param name="Hy">Right hand y.</param>
/// <param name="Tx">Tool tip x (ignored for tools drawn round the hand).</param>
/// <param name="Ty">Tool tip y.</param>
/// <param name="ShiftX">Upper body shift x.</param>
/// <param name="ShiftY">Upper body shift y.</param>
public readonly record struct JobPose(int Hx, int Hy, int Tx, int Ty, int ShiftX, int ShiftY);

/// <summary>
/// One pose of a body animation (idle, carry, sit, cheer, panic, bow, death; ADR 0018): the legs, the upper body and the head,
/// and where the hands are. A hand at (0, 0) hangs in its usual place.
/// </summary>
/// <param name="LiftLeft">Left leg lifted (walk step), 0 or 1.</param>
/// <param name="LiftRight">Right leg lifted, 0 or 1.</param>
/// <param name="ShiftX">Upper body shift x (lean).</param>
/// <param name="ShiftY">Upper body shift y (positive is down: breathing out, bending, sitting).</param>
/// <param name="HeadDx">Head shift x inside the upper body (a glance).</param>
/// <param name="HeadDy">Head shift y inside the upper body (a nod, a bow).</param>
/// <param name="Blink">Eyes closed (front views only).</param>
/// <param name="LeftX">Left hand x, or 0 for the hanging hand.</param>
/// <param name="LeftY">Left hand y.</param>
/// <param name="RightX">Right hand x, or 0 for the hanging hand with the walk tool.</param>
/// <param name="RightY">Right hand y.</param>
/// <param name="Legs">How the legs stand.</param>
/// <param name="Tool">True when the walk tool stays in the right hand.</param>
public readonly record struct BodyPose(
    int LiftLeft = 0,
    int LiftRight = 0,
    int ShiftX = 0,
    int ShiftY = 0,
    int HeadDx = 0,
    int HeadDy = 0,
    bool Blink = false,
    int LeftX = 0,
    int LeftY = 0,
    int RightX = 0,
    int RightY = 0,
    LegStance Legs = LegStance.Stand,
    bool Tool = true);

/// <summary>How a doll's legs stand in a <see cref="BodyPose"/>.</summary>
public enum LegStance
{
    /// <summary>Upright (a lifted leg steps).</summary>
    Stand,

    /// <summary>Knees bent: the hips 3 px lower.</summary>
    Kneel,

    /// <summary>Sitting on a log: thighs forward, the hips 6 px lower.</summary>
    Sit,
}

/// <summary>
/// The animations of the doll as data (ADR 0018, «позы данными»): the tool cycles of the jobs and the drill, and the body
/// poses of the living-world animations. A new animation is a table here and a row in <see cref="Anims"/>; the drawing code in
/// <see cref="DollArt"/> does not change.
/// </summary>
public static class DollPoses
{
    /// <summary>Who gets an animation: the hero, the residents, the fighters and townsfolk of other settlements.</summary>
    [Flags]
    public enum Cast
    {
        /// <summary>The hero (<c>hero_{name}_{dir}</c>).</summary>
        Hero = 1,

        /// <summary>Every resident profession (<c>resident_{profession}_{name}_{dir}</c>).</summary>
        Residents = 2,

        /// <summary>Every enemy or settlement figure (<c>enemy_{unit}_{name}_{dir}</c>).</summary>
        Others = 4,

        /// <summary>Everyone.</summary>
        All = Hero | Residents | Others,
    }

    /// <summary>One living-world animation: cell name suffix, frame count, frame time, whether it loops, who has it.</summary>
    /// <param name="Name">Name in the cell id (<c>{set}_{name}_{dir}</c>).</param>
    /// <param name="Frames">Frame count.</param>
    /// <param name="FrameMs">Milliseconds per frame.</param>
    /// <param name="Loop">False for a one-shot (the game holds the last frame).</param>
    /// <param name="Who">The sets that have it.</param>
    public sealed record Anim(string Name, int Frames, int FrameMs, bool Loop, Cast Who);

    /// <summary>Standing still: breathing, a glance, a blink.</summary>
    public const string Idle = "idle";

    /// <summary>Walking with a load in both arms.</summary>
    public const string Carry = "carry";

    /// <summary>Sitting on a log by the fire, hands to the flames.</summary>
    public const string Sit = "sit";

    /// <summary>Both arms up, a little jump.</summary>
    public const string Cheer = "cheer";

    /// <summary>Running with the hands over the head (alarm).</summary>
    public const string Panic = "panic";

    /// <summary>A bow to the hero, hand on the chest (one-shot).</summary>
    public const string Bow = "bow";

    /// <summary>A blow with the weapon or a shot (fight).</summary>
    public const string Strike = "strike";

    /// <summary>Falling dead and lying (one-shot, no blood).</summary>
    public const string Death = "death";

    /// <summary>The living-world animations, in atlas order (ADR 0018).</summary>
    public static readonly IReadOnlyList<Anim> Anims =
    [
        new(Idle, 4, 420, true, Cast.All),
        new(Strike, 4, 150, true, Cast.All),
        new(Death, 4, 160, false, Cast.Residents | Cast.Others),
        new(Carry, 4, 160, true, Cast.Residents),
        new(Sit, 2, 700, true, Cast.Residents),
        new(Cheer, 2, 220, true, Cast.Residents | Cast.Others),
        new(Panic, 4, 120, true, Cast.Residents | Cast.Others),
        new(Bow, 3, 260, false, Cast.Residents),
    ];

    /// <summary>The body poses of an animation of <see cref="Anims"/> (not <see cref="Strike"/>, which is a tool cycle).</summary>
    public static IReadOnlyList<BodyPose> PosesOf(string name) => name switch
    {
        Idle => IdlePoses,
        Carry => CarryPoses,
        Sit => SitPoses,
        Cheer => CheerPoses,
        Panic => PanicPoses,
        Bow => BowPoses,
        Death => DeathPoses,
        _ => throw new ArgumentException("No body poses for " + name, nameof(name)),
    };

    /// <summary>Breathing out (the upper body 1 px down), a glance aside while out, a blink (from behind: the head turns back).</summary>
    public static readonly IReadOnlyList<BodyPose> IdlePoses =
    [
        new(),
        new(ShiftY: 1),
        new(ShiftY: 1, HeadDx: 1),
        new(Blink: true, HeadDx: -1),
    ];

    /// <summary>The walk legs with both hands forward at the chest (the load sprite sits in them, ADR 0018).</summary>
    public static readonly IReadOnlyList<BodyPose> CarryPoses =
    [
        new(LeftX: 13, LeftY: 14, RightX: 19, RightY: 14, Tool: false),
        new(LiftLeft: 1, LeftX: 13, LeftY: 14, RightX: 19, RightY: 14, Tool: false),
        new(ShiftY: -1, LeftX: 13, LeftY: 14, RightX: 19, RightY: 14, Tool: false),
        new(LiftRight: 1, LeftX: 13, LeftY: 14, RightX: 19, RightY: 14, Tool: false),
    ];

    /// <summary>Sitting, the hands held out to the fire, then rubbed together.</summary>
    public static readonly IReadOnlyList<BodyPose> SitPoses =
    [
        new(ShiftY: 6, LeftX: 13, LeftY: 14, RightX: 20, RightY: 14, Legs: LegStance.Sit, Tool: false),
        new(ShiftY: 6, HeadDy: 1, LeftX: 15, LeftY: 15, RightX: 18, RightY: 15, Legs: LegStance.Sit, Tool: false),
    ];

    /// <summary>Arms up over the head, the second frame in the air.</summary>
    public static readonly IReadOnlyList<BodyPose> CheerPoses =
    [
        new(LeftX: 9, LeftY: 3, RightX: 23, RightY: 3, Tool: false),
        new(ShiftY: -2, LiftLeft: 1, LiftRight: 1, LeftX: 8, LeftY: 1, RightX: 24, RightY: 1, Tool: false),
    ];

    /// <summary>Running bent forward with both hands over the head.</summary>
    public static readonly IReadOnlyList<BodyPose> PanicPoses =
    [
        new(ShiftX: 1, LeftX: 12, LeftY: 3, RightX: 20, RightY: 3, Tool: false),
        new(LiftLeft: 1, ShiftX: 1, ShiftY: -1, LeftX: 12, LeftY: 2, RightX: 20, RightY: 3, Tool: false),
        new(ShiftX: 1, LeftX: 12, LeftY: 3, RightX: 20, RightY: 2, Tool: false),
        new(LiftRight: 1, ShiftX: 1, ShiftY: -1, LeftX: 12, LeftY: 2, RightX: 20, RightY: 2, Tool: false),
    ];

    /// <summary>A bow: the hand to the chest, the head and the shoulders down, back up.</summary>
    public static readonly IReadOnlyList<BodyPose> BowPoses =
    [
        new(RightX: 17, RightY: 13, Tool: false),
        new(ShiftX: 1, ShiftY: 2, HeadDy: 2, RightX: 17, RightY: 13, Tool: false),
        new(ShiftY: 1, HeadDy: 1, RightX: 17, RightY: 13, Tool: false),
    ];

    /// <summary>Struck: reeling back, on the knees, falling, lying (the last frame is drawn lying on the ground).</summary>
    public static readonly IReadOnlyList<BodyPose> DeathPoses =
    [
        new(ShiftX: -1, HeadDx: -1, LeftX: 7, LeftY: 12, RightX: 25, RightY: 12, Tool: false),
        new(ShiftY: 3, HeadDy: 1, LeftX: 10, LeftY: 18, RightX: 22, RightY: 18, Legs: LegStance.Kneel, Tool: false),
        new(ShiftX: 2, ShiftY: 6, HeadDy: 2, LeftX: 12, LeftY: 20, RightX: 23, RightY: 20, Legs: LegStance.Sit, Tool: false),
        new(Tool: false),
    ];

    /// <summary>The death frame drawn as the figure lying on the ground.</summary>
    public const int LyingFrame = 3;

    /// <summary>Axe swing (chop).</summary>
    public static readonly JobPose[] ChopPoses =
    [
        new(23, 8, 27, 2, 0, -1),
        new(24, 12, 29, 10, 1, 0),
        new(25, 16, 29, 21, 1, 1),
        new(23, 13, 26, 9, 0, 0),
    ];

    /// <summary>Hammer or pick over the head (quarry, mine).</summary>
    public static readonly JobPose[] OverheadPoses =
    [
        new(23, 6, 24, 1, 0, 0),
        new(24, 10, 25, 5, 0, 0),
        new(24, 16, 26, 22, 1, 1),
        new(23, 13, 24, 8, 0, 0),
    ];

    /// <summary>Hoeing a field.</summary>
    public static readonly JobPose[] HoePoses =
    [
        new(23, 10, 27, 4, 0, 0),
        new(24, 13, 28, 12, 1, 0),
        new(24, 16, 27, 23, 2, 2),
        new(23, 15, 26, 19, 1, 1),
    ];

    /// <summary>A small hammer on the anvil (craft).</summary>
    public static readonly JobPose[] CraftPoses =
    [
        new(23, 9, 24, 4, 0, -1),
        new(24, 12, 25, 9, 0, 0),
        new(24, 15, 25, 19, 0, 1),
        new(23, 11, 24, 6, 0, 0),
    ];

    /// <summary>Bending down to pick or dig: no tool, the hand reaches the ground (upper body shifted down and forward).</summary>
    public static readonly JobPose[] GatherPoses =
    [
        new(24, 18, 0, 0, 2, 3),
        new(25, 20, 0, 0, 2, 4),
        new(24, 15, 0, 0, 1, 3),
        new(22, 13, 0, 0, 0, 1),
    ];

    /// <summary>A sword cut: raised over the head, swinging, the blade level in the dummy, the follow-through.</summary>
    public static readonly JobPose[] TrainPoses =
    [
        new(22, 7, 20, 0, 0, -1),
        new(24, 9, 29, 4, 1, 0),
        new(25, 13, 31, 13, 1, 0),
        new(23, 15, 27, 20, 0, 1),
    ];

    /// <summary>A shot: the bow raised, drawn, loosed, lowered.</summary>
    public static readonly JobPose[] ShootPoses =
    [
        new(23, 12, 0, 0, 0, 0),
        new(24, 11, 0, 0, 0, -1),
        new(24, 11, 0, 0, 1, -1),
        new(23, 13, 0, 0, 0, 0),
    ];

    /// <summary>Kneeling to set a sapling.</summary>
    public static readonly JobPose[] PlantPoses =
    [
        new(23, 17, 0, 0, 1, 5),
        new(24, 19, 0, 0, 2, 5),
        new(24, 19, 0, 0, 2, 5),
        new(23, 18, 0, 0, 1, 5),
    ];

    /// <summary>A spear thrust in a fight: drawn back, lunging, at full reach, back on guard.</summary>
    public static readonly JobPose[] ThrustPoses =
    [
        new(21, 13, 27, 7, -1, 0),
        new(24, 13, 31, 10, 1, 0),
        new(26, 13, 33, 12, 2, 1),
        new(22, 14, 28, 8, 0, 0),
    ];

    /// <summary>A blow with an axe, a hammer or a club in a fight: wind-up held a moment, the blow, the recoil.</summary>
    public static readonly JobPose[] BlowPoses =
    [
        new(22, 6, 23, 0, -1, -1),
        new(23, 7, 25, 1, 0, -1),
        new(25, 15, 30, 19, 2, 1),
        new(23, 14, 27, 13, 1, 0),
    ];
}
