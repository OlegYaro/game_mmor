using Core.Geometry;
using Core.Raids;

namespace Game.World;

/// <summary>How loud the omens of a raid are (Q24, VIS-37): none, a raid brewing (the rumour is out), a raid coming.</summary>
public enum OmenStage
{
    /// <summary>No omen: calm, a raid far off, or the raid already on the map.</summary>
    None,

    /// <summary>The rumour of a raid is out (the same window as the herald's rumour): a few thin smokes on the horizon, crows over the fields.</summary>
    Brewing,

    /// <summary>A raid is decided and on its way: more smoke and darker, only crows fly.</summary>
    Coming,
}

/// <summary>
/// Q24 (VIS-37, «тон этапа»): the omens of a raid before it comes, only the view. The stage follows the same news the game already
/// gives (<see cref="RaidForecast"/>, the rumour window of <c>data/ui/cinema.json</c>, as <c>MomentWatcher</c> reads it), and the
/// smoke rises at the edge of the screen on the side of the camp the raid comes from. Godot-free for the tests.
/// </summary>
public static class RaidOmenRules
{
    /// <summary>[на глаз] Smoke columns on the horizon while a raid brews.</summary>
    public const int BrewingColumns = 2;

    /// <summary>[на глаз] Smoke columns while a raid is coming.</summary>
    public const int ComingColumns = 5;

    /// <summary>[на глаз] Crows come this many times more often than a flock of songbirds would.</summary>
    public const int CrowsFaster = 3;

    /// <summary>
    /// The stage of the omens: <see cref="OmenStage.Coming"/> for a raid on its way; <see cref="OmenStage.Brewing"/> when the
    /// earliest arrival is at most <paramref name="rumourTicks"/> away (the herald's rumour, 0 turns it off); none otherwise.
    /// </summary>
    public static OmenStage StageOf(RaidOutlook outlook, long arrivalTick, long now, long rumourTicks) => outlook switch
    {
        RaidOutlook.Coming => OmenStage.Coming,
        RaidOutlook.Brewing or RaidOutlook.Grace when rumourTicks > 0 && arrivalTick >= 0 && arrivalTick - now <= rumourTicks => OmenStage.Brewing,
        _ => OmenStage.None,
    };

    /// <summary>Smoke columns at <paramref name="stage"/>.</summary>
    public static int ColumnsOf(OmenStage stage) => stage switch
    {
        OmenStage.Brewing => BrewingColumns,
        OmenStage.Coming => ComingColumns,
        _ => 0,
    };

    /// <summary>
    /// The direction on the screen (a unit vector, y down) of the tile offset (<paramref name="dx"/>, <paramref name="dy"/>) on the
    /// isometric map: the side of the screen the source lies on. Straight up for no offset.
    /// </summary>
    public static (float X, float Y) ScreenDirection(int dx, int dy)
    {
        float sx = (dx - dy) * (float)IsoProjection.HalfWidth;
        float sy = (dx + dy) * (float)IsoProjection.HalfHeight;
        float length = MathF.Sqrt((sx * sx) + (sy * sy));
        return length < 1e-3f ? (0f, -1f) : (sx / length, sy / length);
    }

    /// <summary>
    /// Where a ray from the middle of a view of half size (<paramref name="halfWidth"/>, <paramref name="halfHeight"/>) in direction
    /// (<paramref name="dx"/>, <paramref name="dy"/>) meets the view's edge pulled in by <paramref name="inset"/>, as an offset from the middle.
    /// </summary>
    public static (float X, float Y) EdgePoint(float halfWidth, float halfHeight, float dx, float dy, float inset)
    {
        float w = MathF.Max(0f, halfWidth - inset);
        float h = MathF.Max(0f, halfHeight - inset);
        float tx = MathF.Abs(dx) < 1e-4f ? float.MaxValue : w / MathF.Abs(dx);
        float ty = MathF.Abs(dy) < 1e-4f ? float.MaxValue : h / MathF.Abs(dy);
        float t = MathF.Min(tx, ty);
        return t == float.MaxValue ? (0f, 0f) : (dx * t, dy * t);
    }
}
