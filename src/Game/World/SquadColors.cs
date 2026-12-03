namespace Game.World;

/// <summary>
/// The colours of the squads (third night list, Q18, VIS-20): the tunic a fighter wears and the banner over its squad, chosen
/// by side and squad so a battle reads at a glance. Each side keeps its own family of colours — the player's are blues, violets,
/// gold and white; a human town's are greens; everyone else's (the orcs) are reds and browns — and a squad takes one colour of
/// its family by its number (the player's squads) or its party (a raid, a town's garrison). The creature shader recolours the
/// tunic pixels ArtGen tagged (<c>tunic_color</c>, keeping their shading by <see cref="ShadeOf"/>). The banner is larger than
/// the plaque and falls over while its squad flees (<see cref="Tilt"/>). Godot-free, so it is tested.
/// </summary>
public static class SquadColors
{
    /// <summary>The side of the player.</summary>
    public const int PlayerSide = 0;

    /// <summary>The side of a human town.</summary>
    public const int HumanSide = 1;

    /// <summary>The side of everyone else (the orcs).</summary>
    public const int OtherSide = 2;

    /// <summary>Width of a banner's cloth in pixels (twice the area of the 28×6 plaque).</summary>
    public const float BannerWidth = 22f;

    /// <summary>Height of a banner's cloth in pixels.</summary>
    public const float BannerHeight = 14f;

    /// <summary>Pixels of the pole above the bearer's hand.</summary>
    public const float PoleHeight = 40f;

    /// <summary>Pixels from the bearer's feet up to the hand that holds the pole.</summary>
    public const float HandRise = 14f;

    /// <summary>Degrees a fallen banner lies at (almost on the ground).</summary>
    public const float FallenDegrees = 80f;

    /// <summary>Seconds a banner takes to fall when its squad breaks (and to rise again when it rallies).</summary>
    public const double FallSeconds = 0.6;

    /// <summary>Opacity of a fallen banner's cloth.</summary>
    public const float FallenAlpha = 0.6f;

    // The families of the sides (linear RGB, 0 to 1), by side.
    private static readonly (float R, float G, float B)[][] _families =
    [
        [
            (0.25f, 0.45f, 0.95f), // blue
            (0.95f, 0.78f, 0.25f), // gold
            (0.92f, 0.92f, 0.9f), // white
            (0.58f, 0.36f, 0.92f), // violet
            (0.5f, 0.8f, 1f), // sky
            (0.2f, 0.72f, 0.85f), // cyan
            (0.82f, 0.62f, 1f), // lilac
            (0.2f, 0.25f, 0.6f), // navy
        ],
        [
            (0.45f, 0.8f, 0.25f), // green
            (0.62f, 0.66f, 0.2f), // olive
            (0.22f, 0.55f, 0.28f), // forest
        ],
        [
            (0.86f, 0.2f, 0.17f), // red
            (0.74f, 0.38f, 0.14f), // rust
            (0.55f, 0.1f, 0.13f), // crimson
            (0.3f, 0.24f, 0.22f), // soot
        ],
    ];

    /// <summary>Number of colours of a side's family.</summary>
    public static int CountOf(int side) => _families[Side(side)].Length;

    /// <summary>
    /// The colour index of a squad of <paramref name="side"/>: a squad of the player by its number (1 is the first colour),
    /// a party by its id, anything else (the fighters of no squad) the first colour.
    /// </summary>
    public static int IndexOf(int side, int number) => number <= 0 ? 0 : (number - 1) % CountOf(side);

    /// <summary>The tunic and banner colour of <paramref name="side"/> at <paramref name="index"/> (wrapped into the family).</summary>
    public static (float R, float G, float B) Of(int side, int index)
    {
        (float R, float G, float B)[] family = _families[Side(side)];
        return family[((index % family.Length) + family.Length) % family.Length];
    }

    /// <summary>
    /// The shading factor the shader gives a tagged tunic pixel of luma <paramref name="luma"/> (0 to 1): the doll's own light
    /// and shade stay, whatever colour the tunic was drawn in. The same formula is in <c>creature.gdshader</c>.
    /// </summary>
    public static float ShadeOf(float luma) => Math.Clamp(0.3f + (1.9f * luma), 0.3f, 1.3f);

    /// <summary>
    /// The fall of a banner a frame later: from <paramref name="current"/> (0 standing, 1 fallen) towards fallen while its
    /// squad flees, back up when it rallies, over <see cref="FallSeconds"/>.
    /// </summary>
    public static float Tilt(float current, bool fleeing, double delta)
    {
        float step = (float)(delta / FallSeconds);
        return Math.Clamp(fleeing ? current + step : current - step, 0f, 1f);
    }

    /// <summary>The angle in degrees of a banner fallen by <paramref name="tilt"/> (eased, so it tips slowly and drops fast).</summary>
    public static float AngleOf(float tilt) => FallenDegrees * tilt * tilt;

    private static int Side(int side) => side is >= PlayerSide and <= OtherSide ? side : OtherSide;
}
