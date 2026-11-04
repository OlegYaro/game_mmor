using Core.Content;

namespace Core.Combat;

/// <summary>The shape a group of the player's fighters takes (wave 2b, <see cref="FormationsDef"/>).</summary>
public enum FormationKind : byte
{
    /// <summary>The compact ring around the goal, nearest cells first (the shape before wave 2b).</summary>
    Blob = 0,

    /// <summary>Ranks across the way, at most <see cref="FormationsDef.LineWidth"/> wide.</summary>
    Line = 1,

    /// <summary>Files along the way, <see cref="FormationsDef.ColumnWidth"/> abreast.</summary>
    Column = 2,

    /// <summary>A point ahead, each rank one wider on both sides.</summary>
    Wedge = 3,
}

/// <summary>
/// The geometry of the formations (wave 2b, 06_siege_research §4.1 «строй», OD-D18 «сливаются в одного»; 07_critic_siege С20: the
/// shape follows the order, no mode). Pure integer functions: the slots of a formation as offsets from its anchor, the front
/// rank on the anchor and the ranks behind it against the facing. Within a rank the slots fill from the middle out
/// (0, −1, +1, −2, +2, …), so a short last rank stays centred. The orders turn slots into free cells
/// (<see cref="CommandOrders"/>).
/// </summary>
public static class Formations
{
    /// <summary>The kind named <paramref name="name"/> (<c>blob</c>, <c>line</c>, <c>column</c>, <c>wedge</c>); blob for anything else.</summary>
    public static FormationKind Parse(string? name) => name switch
    {
        "line" => FormationKind.Line,
        "column" => FormationKind.Column,
        "wedge" => FormationKind.Wedge,
        _ => FormationKind.Blob,
    };

    /// <summary>
    /// The facing from (<paramref name="fromX"/>, <paramref name="fromY"/>) towards (<paramref name="toX"/>, <paramref name="toY"/>):
    /// one of the eight directions, each part −1, 0 or 1; a part is kept only when it is at least half of the larger one, so a
    /// mostly straight way faces straight. South (0, 1) when the two points are the same.
    /// </summary>
    public static (int X, int Y) Facing(int fromX, int fromY, int toX, int toY)
    {
        long dx = (long)toX - fromX;
        long dy = (long)toY - fromY;
        if (dx == 0 && dy == 0)
        {
            return (0, 1);
        }

        long ax = Math.Abs(dx);
        long ay = Math.Abs(dy);
        int fx = 2 * ax >= ay ? Math.Sign(dx) : 0;
        int fy = 2 * ay >= ax ? Math.Sign(dy) : 0;
        return (fx, fy);
    }

    /// <summary>
    /// The slots of <paramref name="count"/> fighters in <paramref name="kind"/> facing (<paramref name="facingX"/>,
    /// <paramref name="facingY"/>), as offsets from the anchor in fill order (rank by rank, each from the middle out); the first
    /// rank is <paramref name="firstRank"/> ranks behind the anchor (0: on it; 1: the march behind the hero). Empty for
    /// <see cref="FormationKind.Blob"/> (the orders keep the ring of before) and for no fighters.
    /// </summary>
    /// <remarks>
    /// <paramref name="startRank"/> starts the shape at that rank (the shooters behind the melee fighters continue the formation:
    /// a wedge keeps growing, the ranks keep going back).
    /// </remarks>
    public static IReadOnlyList<(int Dx, int Dy)> Slots(FormationKind kind, int count, int facingX, int facingY, FormationsDef rules, int firstRank = 0,
        int startRank = 0)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (kind == FormationKind.Blob || count <= 0)
        {
            return [];
        }

        if (facingX == 0 && facingY == 0)
        {
            facingY = 1;
        }

        // Across the way: the facing turned a quarter (−y, x).
        int sideX = -facingY;
        int sideY = facingX;
        var slots = new List<(int Dx, int Dy)>(count);
        for (int rank = Math.Max(0, startRank); slots.Count < count; rank++)
        {
            int width = kind switch
            {
                FormationKind.Line => rules.LineWidth,
                FormationKind.Column => rules.ColumnWidth,
                _ => (2 * rank) + 1,
            };
            int back = rank + firstRank;
            for (int k = 0; k < width && slots.Count < count; k++)
            {
                int lateral = Lateral(k);
                slots.Add(((lateral * sideX) - (back * facingX), (lateral * sideY) - (back * facingY)));
            }
        }

        return slots;
    }

    /// <summary>
    /// The slots of <paramref name="melee"/> melee fighters and then <paramref name="ranged"/> shooters (in that order): with
    /// <see cref="FormationsDef.RangedBehind"/> the shooters start a rank of their own behind the last melee rank, so no shooter
    /// stands in the front line; otherwise one formation of both.
    /// </summary>
    public static IReadOnlyList<(int Dx, int Dy)> Layout(FormationKind kind, int melee, int ranged, int facingX, int facingY, FormationsDef rules, int firstRank = 0)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!rules.RangedBehind || melee <= 0 || ranged <= 0)
        {
            return Slots(kind, Math.Max(0, melee) + Math.Max(0, ranged), facingX, facingY, rules, firstRank);
        }

        var slots = new List<(int Dx, int Dy)>(melee + ranged);
        slots.AddRange(Slots(kind, melee, facingX, facingY, rules, firstRank));
        slots.AddRange(Slots(kind, ranged, facingX, facingY, rules, firstRank, RanksOf(kind, melee, rules)));
        return slots;
    }

    /// <summary>How many ranks <paramref name="count"/> fighters fill in <paramref name="kind"/> (0 for the blob or nobody).</summary>
    public static int RanksOf(FormationKind kind, int count, FormationsDef rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (kind == FormationKind.Blob || count <= 0)
        {
            return 0;
        }

        if (kind == FormationKind.Wedge)
        {
            // Ranks of 1, 3, 5, … hold R² fighters in R ranks.
            int ranks = 0;
            while (ranks * ranks < count)
            {
                ranks++;
            }

            return ranks;
        }

        int width = kind == FormationKind.Line ? rules.LineWidth : rules.ColumnWidth;
        return (count + width - 1) / width;
    }

    // The k-th place of a rank from the middle out: 0, −1, +1, −2, +2, …
    private static int Lateral(int k) => (k & 1) == 1 ? -((k + 1) / 2) : k / 2;
}
