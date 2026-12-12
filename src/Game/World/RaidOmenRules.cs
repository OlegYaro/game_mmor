using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;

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

    /// <summary>[на глаз] Hours before the night's first hour from which dusk falls (the fires at the edge of the fog are lit from then through the night).</summary>
    public const int DuskHoursBefore = 2;

    /// <summary>[на глаз] Fires lit at the edge of the fog on the side of a raid coming, side by side.</summary>
    public const int EdgeFires = 3;

    /// <summary>[на глаз] Tiles between two of those fires along the edge.</summary>
    public const int EdgeFireGap = 2;

    /// <summary>True when the clock <paramref name="hour"/> (0 to 23) is dusk or night: from <see cref="DuskHoursBefore"/> hours before the calendar's night.</summary>
    public static bool IsDusk(Core.Sim.Calendar calendar, int hour)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return hour >= calendar.NightStartHour - DuskHoursBefore;
    }

    /// <summary>
    /// Step 3b, wave 3б.18 (VIS-37): where the raid on the player comes from — the real source, not a guess: for a raid coming, the camp (or stand) its
    /// party set out from, else its entry tile; for a raid brewing, the nearest settlement of the raiding faction that still stands and is not
    /// subjugated (a camp burnt or left, a stand taken or left no longer smokes). Null when there is none.
    /// </summary>
    public static (int X, int Y)? SourceOf(GameWorld world, RaidForecast forecast, int homeX, int homeY)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(forecast);
        if (forecast.Outlook == RaidOutlook.Coming)
        {
            PartyRecord? party = world.Factions.Parties
                .Where(p => p.Target == Core.Buildings.Building.PlayerSettlement && p.State != PartyState.Returning)
                .OrderBy(p => p.ArriveTick)
                .FirstOrDefault();
            if (party is not null && StrategicSettlements.TryGet(world, party.Source, out SettlementRecord camp))
            {
                return (camp.X, camp.Y);
            }

            if (party is { EntryTile: >= 0 })
            {
                return (party.EntryTile % world.Size, party.EntryTile / world.Size);
            }
        }

        return StrategicSettlements.TryGetNearest(world, forecast.Faction, homeX, homeY, out SettlementRecord near, s => s.State != SettlementState.Destroyed && !s.IsSubjugated)
            ? (near.X, near.Y) : null;
    }

    /// <summary>
    /// Step 3b, wave 3б.18 (VIS-37): the edge of the known land on the way from (<paramref name="fromX"/>, <paramref name="fromY"/>) to
    /// (<paramref name="toX"/>, <paramref name="toY"/>): the last tile <paramref name="known"/> accepts before the first one it does not. Null when the
    /// whole way is known (nothing is hidden) or the first step already is not.
    /// </summary>
    public static (int X, int Y)? FogEdgeOf(Func<int, int, bool> known, int fromX, int fromY, int toX, int toY)
    {
        ArgumentNullException.ThrowIfNull(known);
        int dx = toX - fromX;
        int dy = toY - fromY;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        (int X, int Y)? last = null;
        for (int i = 1; i <= steps; i++)
        {
            int x = fromX + (int)((long)dx * i / steps);
            int y = fromY + (int)((long)dy * i / steps);
            if (!known(x, y))
            {
                return last;
            }

            last = (x, y);
        }

        return null;
    }

    /// <summary>
    /// The tiles of the <see cref="EdgeFires"/> fires at the edge tile (<paramref name="edgeX"/>, <paramref name="edgeY"/>), spread across the way the raid
    /// comes by (direction (<paramref name="dx"/>, <paramref name="dy"/>) in tiles), <see cref="EdgeFireGap"/> tiles apart, the middle one on the edge.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> EdgeFireTiles(int edgeX, int edgeY, int dx, int dy)
    {
        int length = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
        int px = -dy * EdgeFireGap / length;
        int py = dx * EdgeFireGap / length;
        if (px == 0 && py == 0)
        {
            (px, py) = (EdgeFireGap, 0);
        }

        List<(int X, int Y)> tiles = [];
        for (int i = 0; i < EdgeFires; i++)
        {
            int k = i - (EdgeFires / 2);
            tiles.Add((edgeX + (px * k), edgeY + (py * k)));
        }

        return tiles;
    }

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
