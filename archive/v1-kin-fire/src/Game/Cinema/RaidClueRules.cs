using Core.Determinism;
using Core.Factions;
using Core.Geometry;
using Game.World;

namespace Game.Cinema;

/// <summary>
/// Where the clues of the last raid lie (Q29, VIS-27): the trail starts on the edge of the territory on the side the raid came
/// from (<see cref="GateX"/>, <see cref="GateY"/>, tile units) and runs away along (<see cref="DirX"/>, <see cref="DirY"/>), a unit
/// vector in tile units; <see cref="Steps"/> footprints, a dropped <see cref="Shield"/> or none, <see cref="Crows"/> crows flying off the
/// same way, all fading with <see cref="Strength"/> (1 fresh, 0 gone).
/// </summary>
public readonly record struct RaidClueSite(
    float GateX,
    float GateY,
    float DirX,
    float DirY,
    int Steps,
    bool Shield,
    int Crows,
    float Strength,
    long EndTick,
    int Source);

/// <summary>One footprint of the trail, in tile units; <see cref="Left"/> for the left foot.</summary>
public readonly record struct ClueStep(float X, float Y, bool Left);

/// <summary>
/// Q29 (VIS-27, «сцена улик после набега»): the clues the last raid on the player leaves behind, only the view. Read from the
/// raid record Core already keeps (<see cref="LastRaidRecord"/>): which side it came from and went back to, how it ended, how many
/// fell. A raid that was broken drops its clan's shield in the rout; one that left on its own drops one only when somebody fell.
/// The trail fades over <see cref="LingerHours"/> game hours. Godot-free for the tests; the placement is fixed by the seed, so a
/// reload shows the same trail.
/// </summary>
public static class RaidClueRules
{
    /// <summary>[на глаз] Game hours the clues stay on the ground; the last quarter of it they fade.</summary>
    public const int LingerHours = 18;

    /// <summary>[на глаз] Footprints of a raid the player broke: the few who ran.</summary>
    public const int RoutSteps = 9;

    /// <summary>[на глаз] Footprints of a raid that left on its own: the whole band walking off.</summary>
    public const int WalkOffSteps = 14;

    /// <summary>[на глаз] One stride along the trail, in tiles.</summary>
    public const float StrideTiles = 0.55f;

    /// <summary>[на глаз] How far a foot falls to the side of the trail's line, in tiles.</summary>
    public const float FootSideTiles = 0.14f;

    /// <summary>[на глаз] How far a step may wander off its place, in tiles.</summary>
    public const float WanderTiles = 0.08f;

    /// <summary>[на глаз] Crows over the trail of a raid that lost nobody; one more for each fallen, up to <see cref="MostCrows"/>.</summary>
    public const int FewestCrows = 3;

    /// <summary>[на глаз] The most crows over a trail.</summary>
    public const int MostCrows = 7;

    /// <summary>[на глаз] The shield lies by this step of the trail (counted from the gate).</summary>
    public const int ShieldStep = 3;

    /// <summary>[на глаз] How far the shield lies to the side of the trail, in tiles.</summary>
    public const float ShieldSideTiles = 0.6f;

    private const ulong StepSalt = 0x5EED_C1E5_0000_0001UL;

    /// <summary>
    /// The clues of <paramref name="raid"/> at <paramref name="now"/> for a home at (<paramref name="homeX"/>, <paramref name="homeY"/>)
    /// with <paramref name="homeRadius"/>, or null: no raid ended yet, no entry tile, the record is from the future (a load) or the
    /// clues are gone.
    /// </summary>
    public static RaidClueSite? Of(LastRaidRecord? raid, int worldSize, int homeX, int homeY, int homeRadius, long now, long ticksPerHour) =>
        Of(raid, worldSize, homeX, homeY, homeRadius, now, ticksPerHour, town: null);

    /// <summary>
    /// Like the overload without a town trail; with <paramref name="town"/> (step 3b wave 3б.3, A2-12: the stretch of the way back Core kept
    /// inside the territory) the trail of clues starts where that stretch ends and runs on the way it was heading, not from the territory's
    /// edge on the side of the entry tile.
    /// </summary>
    public static RaidClueSite? Of(LastRaidRecord? raid, int worldSize, int homeX, int homeY, int homeRadius, long now, long ticksPerHour, TownTrail? town)
    {
        if (raid is null || raid.EntryTile < 0 || worldSize <= 0)
        {
            return null;
        }

        long age = now - raid.EndTick;
        long linger = LingerHours * Math.Max(1L, ticksPerHour);
        if (age < 0 || age >= linger)
        {
            return null;
        }

        float fade = (float)Math.Clamp((linger - age) * 4.0 / linger, 0.0, 1.0);
        bool shield = raid.Outcome == RaidOutcome.Repelled || raid.Fallen > 0;
        int crows = Math.Min(MostCrows, FewestCrows + Math.Max(0, raid.Fallen));
        int steps = raid.Outcome == RaidOutcome.Repelled ? RoutSteps : WalkOffSteps;
        if (town is { } stretch && stretch.Source == raid.Source)
        {
            return new RaidClueSite(stretch.EndX, stretch.EndY, stretch.DirX, stretch.DirY, steps, shield, crows, fade, raid.EndTick, raid.Source);
        }

        int ex = raid.EntryTile % worldSize;
        int ey = raid.EntryTile / worldSize;
        float dx = ex - homeX;
        float dy = ey - homeY;
        float length = MathF.Sqrt((dx * dx) + (dy * dy));
        (float ux, float uy) = length < 1e-3f ? (0f, -1f) : (dx / length, dy / length);
        // The gate: the territory's edge on that side, or the entry tile itself when it lies inside.
        float reach = Math.Min(Math.Max(0, homeRadius), length);
        return new RaidClueSite(homeX + (ux * reach), homeY + (uy * reach), ux, uy, steps, shield, crows, fade, raid.EndTick, raid.Source);
    }

    /// <summary>The footprints of <paramref name="site"/>, from the gate outwards, the same for the same <paramref name="seed"/>.</summary>
    public static List<ClueStep> StepsOf(in RaidClueSite site, ulong seed)
    {
        var steps = new List<ClueStep>(site.Steps);
        float sideX = -site.DirY;
        float sideY = site.DirX;
        ulong key = SplitMix64.Mix(seed ^ StepSalt ^ (ulong)site.EndTick);
        for (int i = 0; i < site.Steps; i++)
        {
            ulong r = SplitMix64.Mix(key + (ulong)i);
            float along = (i + 0.5f) * StrideTiles;
            bool left = i % 2 == 0;
            float side = (left ? -FootSideTiles : FootSideTiles) + Wander(r);
            float slip = Wander(r >> 16);
            steps.Add(new ClueStep(
                site.GateX + (site.DirX * (along + slip)) + (sideX * side),
                site.GateY + (site.DirY * (along + slip)) + (sideY * side),
                left));
        }

        return steps;
    }

    /// <summary>Where the dropped shield lies (tile units): by the trail near the gate, on a side the seed picks.</summary>
    public static (float X, float Y) ShieldOf(in RaidClueSite site, ulong seed)
    {
        bool right = (SplitMix64.Mix(seed ^ StepSalt ^ (ulong)site.Source) & 1) == 1;
        float along = Math.Min(ShieldStep, Math.Max(0, site.Steps - 1)) * StrideTiles;
        float side = right ? ShieldSideTiles : -ShieldSideTiles;
        return (site.GateX + (site.DirX * along) - (site.DirY * side), site.GateY + (site.DirY * along) + (site.DirX * side));
    }

    /// <summary>The direction of the trail on the screen (a unit vector, y down): the way the crows fly off.</summary>
    public static (float X, float Y) ScreenDirection(in RaidClueSite site)
    {
        float sx = (site.DirX - site.DirY) * (float)IsoProjection.HalfWidth;
        float sy = (site.DirX + site.DirY) * (float)IsoProjection.HalfHeight;
        float length = MathF.Sqrt((sx * sx) + (sy * sy));
        return length < 1e-3f ? (0f, -1f) : (sx / length, sy / length);
    }

    // A wander of ±WanderTiles from 16 bits of r.
    private static float Wander(ulong r) => (((r & 0xFFFF) / 65535f) - 0.5f) * 2f * WanderTiles;
}
