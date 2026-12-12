using Core.Determinism;

namespace Game.World;

/// <summary>The beast or sign painted on a clan's shield (VIS-26).</summary>
public enum ClanTotem
{
    /// <summary>A skull.</summary>
    Skull = 0,

    /// <summary>A wolf's head.</summary>
    Wolf = 1,

    /// <summary>A red hand.</summary>
    RedHand = 2,

    /// <summary>Two tusks.</summary>
    Tusks = 3,

    /// <summary>A crow.</summary>
    Crow = 4,

    /// <summary>An axe.</summary>
    Axe = 5,

    /// <summary>A crescent moon.</summary>
    Moon = 6,

    /// <summary>An eye.</summary>
    Eye = 7,
}

/// <summary>How a clan's shield is split between its field and the war paint (VIS-26).</summary>
public enum ShieldDivision
{
    /// <summary>One colour, the paint only as a rim.</summary>
    Plain = 0,

    /// <summary>Split down the middle.</summary>
    PerPale = 1,

    /// <summary>Split across.</summary>
    PerFess = 2,

    /// <summary>A chevron of paint.</summary>
    Chevron = 3,
}

/// <summary>A clan's arms: the totem, the shield's field, its division, the war paint of its fighters (VIS-26).</summary>
/// <param name="Totem">The beast or sign.</param>
/// <param name="Field">Index of the field colour (<see cref="ClanCrest.FieldOf"/>).</param>
/// <param name="Division">How the shield is split.</param>
/// <param name="Paint">Index of the war paint in the orcs' family of <see cref="SquadColors"/>: the raiders' tunics and banners.</param>
public readonly record struct ClanHeraldry(ClanTotem Totem, int Field, ShieldDivision Division, int Paint);

/// <summary>
/// The arms of the orc camps (fifth night list, Q28, VIS-26): every camp is known by its shield — a totem, a field colour, a division
/// — and its fighters wear its war paint, so the raiders' shields and tunics say which camp they came from. Nothing is stored: like
/// the camp's character and its clan name (<c>CampNames</c>), the arms are a hash of the game's seed and the camp's settlement number,
/// offset by the number, so camps whose numbers lie closer than <see cref="TotemCount"/> never share a totem and those closer than
/// <see cref="PaintCount"/> never share a paint. Only the look changes; the camp is the same. Godot-free (tested).
/// </summary>
public static class ClanCrest
{
    /// <summary>Number of totems.</summary>
    public const int TotemCount = 8;

    /// <summary>Number of field colours.</summary>
    public const int FieldCount = 6;

    /// <summary>Number of divisions.</summary>
    public const int DivisionCount = 4;

    // Salts of the hashes (odd constants, fixed so a seed keeps its arms).
    private const ulong TotemSalt = 0x9E37_79B9_7F4A_7C15UL;
    private const ulong FieldSalt = 0xD1B5_4A32_D192_ED03UL;
    private const ulong DivisionSalt = 0x8CB9_2BA7_2F3D_8DD7UL;
    private const ulong PaintSalt = 0xF135_7AEA_2E62_A9C5UL;

    // Steps between neighbouring numbers: coprime with the counts, so neighbours differ.
    private const ulong FieldStep = 5;
    private const ulong DivisionStep = 3;

    // The shield's fields (linear RGB, 0 to 1): dark hides and stained wood, so the paint and the totem stand out on them.
    private static readonly (float R, float G, float B)[] _fields =
    [
        (0.16f, 0.14f, 0.12f), // soot
        (0.42f, 0.33f, 0.22f), // hide
        (0.24f, 0.3f, 0.16f), // moss
        (0.78f, 0.72f, 0.58f), // bone
        (0.3f, 0.2f, 0.28f), // bruise
        (0.36f, 0.26f, 0.14f), // stained oak
    ];

    /// <summary>Number of war paints (the orcs' family of <see cref="SquadColors"/>).</summary>
    public static int PaintCount => SquadColors.CountOf(SquadColors.OtherSide);

    /// <summary>The arms of settlement <paramref name="settlement"/> in a game of <paramref name="seed"/>.</summary>
    public static ClanHeraldry Of(ulong seed, int settlement)
    {
        ulong number = (uint)Math.Max(0, settlement);
        return new ClanHeraldry(
            (ClanTotem)(int)((SplitMix64.Mix(seed ^ TotemSalt) + number) % TotemCount),
            (int)((SplitMix64.Mix(seed ^ FieldSalt) + (number * FieldStep)) % FieldCount),
            (ShieldDivision)(int)((SplitMix64.Mix(seed ^ DivisionSalt) + (number * DivisionStep)) % DivisionCount),
            (int)((SplitMix64.Mix(seed ^ PaintSalt) + number) % (ulong)PaintCount));
    }

    /// <summary>The field colour at <paramref name="index"/> (wrapped).</summary>
    public static (float R, float G, float B) FieldOf(int index) => _fields[((index % FieldCount) + FieldCount) % FieldCount];

    /// <summary>The war paint at <paramref name="index"/>: the orcs' tunic and banner colour.</summary>
    public static (float R, float G, float B) PaintOf(int index) => SquadColors.Of(SquadColors.OtherSide, index);

    /// <summary>
    /// The colour of the totem on a shield: the paint, or the bone of a pale paint's field when paint and field are too close to tell
    /// apart (the luma of the two closer than a fifth), so the totem always reads.
    /// </summary>
    public static (float R, float G, float B) TotemColourOf(ClanHeraldry arms)
    {
        (float R, float G, float B) paint = PaintOf(arms.Paint);
        (float R, float G, float B) field = FieldOf(arms.Field);
        if (arms.Totem == ClanTotem.RedHand)
        {
            paint = PaintOf(0); // the red hand is red whatever the paint
        }

        return MathF.Abs(Luma(paint) - Luma(field)) >= 0.2f ? paint : Luma(field) > 0.5f ? _fields[0] : _fields[3];
    }

    /// <summary>Perceived brightness of a colour, 0 to 1.</summary>
    public static float Luma((float R, float G, float B) c) => (0.299f * c.R) + (0.587f * c.G) + (0.114f * c.B);

    /// <summary>
    /// The arms of settlement <paramref name="settlement"/> of <paramref name="sim"/>: a settlement of an AI faction whose race raids (the
    /// orc camps); null for any other (the player's, a town of the people) or without a world.
    /// </summary>
    public static ClanHeraldry? OfSettlement(Core.Sim.Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        foreach (Core.Factions.SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Id == settlement)
            {
                return IsRaidingCamp(sim, s.Faction) ? Of(sim.Seed, s.IsStand ? s.Owner : s.Id) : null; // step 3b, wave 3б.8: a stand bears its camp's arms
            }
        }

        return null;
    }

    /// <summary>The arms of the camp party <paramref name="party"/> set out from (a raid, a retaliation), or null.</summary>
    public static ClanHeraldry? OfParty(Core.Sim.Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        foreach (Core.Factions.PartyRecord p in world.Factions.Parties)
        {
            if (p.Id == party)
            {
                return IsRaidingCamp(sim, p.Faction) ? OfSettlement(sim, p.Source) : null;
            }
        }

        return null;
    }

    /// <summary>
    /// The arms of the raid on the player a letter of <paramref name="tick"/> is about: the party aimed at the player's settlement that
    /// arrives at <paramref name="arriveTick"/> (when it is known, above 0), else the one decided last up to <paramref name="tick"/>; null
    /// without one or when it comes from no orc camp.
    /// </summary>
    public static ClanHeraldry? OfRaidOnPlayer(Core.Sim.Simulation sim, long tick, long arriveTick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        Core.Factions.PartyRecord? best = null;
        foreach (Core.Factions.PartyRecord p in world.Factions.Parties)
        {
            if (p.Target != Core.Buildings.Building.PlayerSettlement || !IsRaidingCamp(sim, p.Faction))
            {
                continue;
            }

            if (arriveTick > 0 && p.ArriveTick == arriveTick)
            {
                best = p;
                break;
            }

            if (p.DecisionTick <= tick && (best is null || p.DecisionTick > best.DecisionTick))
            {
                best = p;
            }
        }

        return best is null ? null : OfSettlement(sim, best.Source);
    }

    /// <summary>True for a faction of the AI whose race raids (the orcs).</summary>
    public static bool IsRaidingCamp(Core.Sim.Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Core.Factions.FactionIds.IsAi(sim.Content, faction) && Core.Factions.FactionIds.RaceOf(sim.Content, faction).Raids;
    }
}
