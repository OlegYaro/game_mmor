using Core.Combat;

namespace Game.Battle;

/// <summary>
/// Step 4, wave 4.7 (A3-24): the four gestures that run a battle — the left button or a box selects, the right button acts on what is under
/// the cursor, the right button dragged draws the line the army stands in facing the drag, Space pauses — as Godot-free rules the tests check.
/// The keys of the battle context (<c>data/ui/keys.json</c>) stay, but the newcomer is told only these four and does not need a key to win.
/// </summary>
public static class GestureRules
{
    /// <summary>The first gesture: the left button or a box selects.</summary>
    public const string Select = "select";

    /// <summary>The second gesture: the right button acts on what is under the cursor.</summary>
    public const string Act = "act";

    /// <summary>The third gesture: the right button dragged stands the army in a line facing the drag.</summary>
    public const string Face = "face";

    /// <summary>The fourth gesture: Space pauses.</summary>
    public const string Pause = "pause";

    /// <summary>The four gestures, in the order the first battle teaches them (<c>ui.gesture.{name}</c>).</summary>
    public static IReadOnlyList<string> Four { get; } = [Select, Act, Face, Pause];

    /// <summary>The most fighters one drag places each by its own tile; a bigger selection goes to the tile pressed, as a plain right click.</summary>
    public const int MaxLine = 64;

    /// <summary>The most fighters in one rank of the line.</summary>
    public const int RankWidth = 12;

    /// <summary>
    /// The hint line (<c>ui.command.hint.*</c>) a right click would earn over a target of <see cref="CommandTarget"/>: what the right button
    /// means over what. <paramref name="enemyEngine"/> turns an attack on a siege engine into the sortie; <paramref name="onBuilding"/> a move
    /// next to a building into «встать у здания»; <paramref name="tower"/> and <paramref name="full"/> pick the station's line (a tower or a wall,
    /// with or without a free place); <paramref name="ladderRefused"/> says the ladder cannot be set there. Null over nothing.
    /// </summary>
    public static string? RightClickHint(CommandTarget target, bool enemyEngine = false, bool onBuilding = false, bool tower = false, bool full = false, bool ladderRefused = false) =>
        target switch
        {
            CommandTarget.Attack => enemyEngine ? "ui.command.hint.sortie" : "ui.command.hint.attack",
            CommandTarget.Breach => "ui.command.hint.breach",
            CommandTarget.Ladder => ladderRefused ? "ui.command.hint.ladder_refused" : "ui.command.hint.ladder",
            CommandTarget.Follow => "ui.command.hint.follow",
            CommandTarget.Station => full ? (tower ? "ui.command.hint.tower_full" : "ui.command.hint.wall_full") : (tower ? "ui.command.hint.tower" : "ui.command.hint.wall"),
            CommandTarget.Release => "ui.command.hint.barracks",
            CommandTarget.Move => onBuilding ? "ui.command.hint.move_building" : "ui.command.hint.move",
            _ => null,
        };

    /// <summary>True when a right button pressed at (0, 0) and released at (<paramref name="dx"/>, <paramref name="dy"/>) pixels away is a drag, not a click.</summary>
    public static bool IsDrag(int dx, int dy, int thresholdPixels) => ((long)dx * dx) + ((long)dy * dy) >= (long)thresholdPixels * thresholdPixels;

    /// <summary>
    /// The octant of the vector (<paramref name="dx"/>, <paramref name="dy"/>) on the tile grid as a step (-1, 0 or 1 on each axis), by integers
    /// (tan 22.5° taken as 414/1000): a vector nearer an axis than 22.5° goes along it, any other along the diagonal. (0, 0) for no vector.
    /// </summary>
    public static (int X, int Y) Step(int dx, int dy)
    {
        long ax = Math.Abs((long)dx);
        long ay = Math.Abs((long)dy);
        int sx = Math.Sign(dx);
        int sy = Math.Sign(dy);
        if (ay * 1000 <= ax * 414)
        {
            return (sx, 0);
        }

        return ax * 1000 <= ay * 414 ? (0, sy) : (sx, sy);
    }

    /// <summary>
    /// Which slot each fighter takes so that the line does not cross itself: fighters and slots are both put in order — the one furthest
    /// along the facing first, then left to right across it — and the n-th fighter takes the n-th slot. <paramref name="from"/> are the
    /// fighters' tiles, <paramref name="slots"/> the line's tiles (as many or more); the result is the slot index of each fighter.
    /// </summary>
    public static int[] Assign(IReadOnlyList<(int X, int Y)> from, IReadOnlyList<(int X, int Y)> slots, (int X, int Y) face)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(slots);
        (int fx, int fy) = face == (0, 0) ? (1, 0) : face;
        (int px, int py) = (-fy, fx);
        static int[] Order(IReadOnlyList<(int X, int Y)> tiles, int fx, int fy, int px, int py) =>
            [.. Enumerable.Range(0, tiles.Count)
                .OrderByDescending(i => (tiles[i].X * fx) + (tiles[i].Y * fy))
                .ThenBy(i => (tiles[i].X * px) + (tiles[i].Y * py))
                .ThenBy(i => i)];
        int[] fighters = Order(from, fx, fy, px, py);
        int[] places = Order(slots, fx, fy, px, py);
        var result = new int[from.Count];
        for (int n = 0; n < fighters.Length && n < places.Length; n++)
        {
            result[fighters[n]] = places[n];
        }

        return result;
    }

    /// <summary>
    /// The tiles <paramref name="count"/> fighters take standing in ranks around tile (<paramref name="x"/>, <paramref name="y"/>) facing
    /// <paramref name="face"/> (a <see cref="Step"/>): the front rank crosses the facing at the tile, up to <see cref="RankWidth"/> in a rank,
    /// the next ranks behind it (against the facing). Slot i is the tile of the i-th fighter; the tiles are distinct. Without a facing
    /// (0, 0) the army stands as it faces east.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> LineSlots(int x, int y, (int X, int Y) face, int count)
    {
        if (count <= 0)
        {
            return [];
        }

        (int fx, int fy) = face == (0, 0) ? (1, 0) : face;
        (int px, int py) = (-fy, fx); // across the facing
        int width = Math.Min(count, RankWidth);
        var slots = new List<(int X, int Y)>(count);
        for (int i = 0; i < count; i++)
        {
            int rank = i / width;
            int inRank = i % width;
            int across = inRank - (width / 2);
            slots.Add((x + (across * px) - (rank * fx), y + (across * py) - (rank * fy)));
        }

        return slots;
    }
}
