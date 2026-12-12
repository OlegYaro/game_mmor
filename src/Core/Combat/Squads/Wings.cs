using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The wings of the player's army (concept rework step 4, wave 4.6, A3-25): when a battle of the player opens and when its fight begins,
/// every regiment of the army is put on a wing by where its leader stands against the axis between the player's side (the field camp of a
/// campaign, the city of a defence) and the enemy's (the target, the raid's entry). Looking from our side at the enemy: a regiment within
/// <see cref="WingsDef.CenterCosPermille"/> of the axis stands in the center, one further than <see cref="WingsDef.ReserveTiles"/> behind
/// our side is the reserve, the rest are the left or the right wing; the engines' regiments are the engines. When the army stands in a
/// heap (no left or no right) and has at least <see cref="WingsDef.MinSquads"/> regiments of the line, they are cut into thirds by where
/// they stand across the axis. All integer: a dot and a cross product, the cosine squared in 128 bits. An order to a wing
/// (<see cref="SquadOrderCommand.Wing"/>) goes to every regiment of it, each keeping its place.
/// </summary>
public static class Wings
{
    /// <summary>Rejection: no regiment of the player stands in that wing.</summary>
    internal const string NoWing = "no_wing";

    /// <summary>
    /// The wing of a regiment whose leader stands at (<paramref name="px"/>, <paramref name="py"/>), looking from our side
    /// (<paramref name="cx"/>, <paramref name="cy"/>) at the enemy (<paramref name="tx"/>, <paramref name="ty"/>), with the tiles y down.
    /// Never <see cref="WingKind.None"/> or <see cref="WingKind.Engines"/>.
    /// </summary>
    public static WingKind Classify(WingsDef rules, int tx, int ty, int cx, int cy, int px, int py)
    {
        ArgumentNullException.ThrowIfNull(rules);
        long bx = cx - tx;
        long by = cy - ty;
        long bb = (bx * bx) + (by * by);
        if (bb == 0)
        {
            return WingKind.Center;
        }

        long sx = px - tx;
        long sy = py - ty;
        long along = (sx * bx) + (sy * by); // how far toward our side, times |b|
        long behind = along - bb; // how far behind our side, times |b|
        if (behind > 0 && (Int128)behind * behind > (Int128)rules.ReserveTiles * rules.ReserveTiles * bb)
        {
            return WingKind.Reserve;
        }

        long ss = (sx * sx) + (sy * sy);
        if (along > 0 && (Int128)along * along * 1_000_000 >= (Int128)rules.CenterCosPermille * rules.CenterCosPermille * ss * bb)
        {
            return WingKind.Center;
        }

        long cross = CrossOf(bx, by, sx, sy);
        return cross < 0 ? WingKind.Left : cross > 0 ? WingKind.Right : WingKind.Center;
    }

    /// <summary>
    /// Puts every regiment of the player in <paramref name="party"/> (<see cref="SquadRecord.NoParty"/>: the ones at home) on its wing,
    /// looking from <paramref name="ourTile"/> at <paramref name="enemyTile"/>. Nothing without the rules or either tile.
    /// </summary>
    internal static void Assign(Simulation sim, GameWorld world, int party, int ourTile, int enemyTile)
    {
        if (sim.Content.Combat.SquadRules.Wings is not { } rules || ourTile < 0 || enemyTile < 0)
        {
            return;
        }

        int size = world.Size;
        (int tx, int ty) = (enemyTile % size, enemyTile / size);
        (int cx, int cy) = (ourTile % size, ourTile / size);
        List<SquadRecord> squads = world.Combat.SquadsList;
        var line = new List<(int Index, long Cross, int Id)>();
        bool left = false;
        bool right = false;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (squad.Faction != FactionIds.Player || squad.Party != party || !TryTileOf(sim, squad, out int px, out int py))
            {
                continue;
            }

            WingKind wing = IsEngines(world, squad) ? WingKind.Engines : Classify(rules, tx, ty, cx, cy, px, py);
            squads[i] = squad with { Wing = wing };
            if (wing is WingKind.Left or WingKind.Center or WingKind.Right)
            {
                line.Add((i, CrossOf(cx - tx, cy - ty, px - tx, py - ty), squad.Id));
                left |= wing == WingKind.Left;
                right |= wing == WingKind.Right;
            }
        }

        // An army in a heap (on the march, around its camp): thirds across the axis, ties by id.
        if ((!left || !right) && line.Count >= rules.MinSquads)
        {
            line.Sort((a, b) => a.Cross != b.Cross ? a.Cross.CompareTo(b.Cross) : a.Id.CompareTo(b.Id));
            int third = line.Count / 3;
            for (int k = 0; k < line.Count; k++)
            {
                WingKind wing = k < third ? WingKind.Left : k >= line.Count - third ? WingKind.Right : WingKind.Center;
                squads[line[k].Index] = squads[line[k].Index] with { Wing = wing };
            }
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CombatRules.LogCategory, "The army of party {party} deploys {count} regiments on its wings",
            LogField.Of("party", party), LogField.Of("count", line.Count));
    }

    /// <summary>
    /// Executes <see cref="SquadOrderCommand"/> with a wing: the order goes to every regiment of the player in <paramref name="wing"/> of
    /// the army of regiment <paramref name="anchor"/> (its party), in id order, each checked as an order of its own. A hold or a retreat to
    /// a tile moves the wing there as it stands: each regiment goes to the tile shifted by its leader's place from the wing's middle (kept
    /// on the map). Refused for an anchor that is no regiment of the player and for a wing nobody stands in.
    /// </summary>
    internal static void Give(Simulation sim, int anchor, WingKind wing, SquadOrderKind kind, int tile, int target, EntityId building, bool queue)
    {
        const string Kind = SquadOrderCommand.KindName;
        if (sim.World is not { } world)
        {
            SquadOrders.Give(sim, anchor, kind, tile, target, building, queue); // logs the missing world
            return;
        }

        if (!Squads.TryGetById(world, anchor, out SquadRecord own) || own.Faction != FactionIds.Player || !Enum.IsDefined(wing) || wing == WingKind.None)
        {
            Squads.Reject(sim, world, Kind, Squads.NoSquad);
            return;
        }

        var members = new List<(int Id, int X, int Y)>();
        foreach (SquadRecord squad in world.Combat.SquadsList)
        {
            if (squad.Faction == FactionIds.Player && squad.Party == own.Party && squad.Wing == wing && !squad.IsRouting && TryTileOf(sim, squad, out int x, out int y))
            {
                members.Add((squad.Id, x, y));
            }
        }

        if (members.Count == 0)
        {
            Squads.Reject(sim, world, Kind, NoWing);
            return;
        }

        int size = world.Size;
        long sumX = 0;
        long sumY = 0;
        foreach ((_, int x, int y) in members)
        {
            sumX += x;
            sumY += y;
        }

        int midX = (int)(sumX / members.Count);
        int midY = (int)(sumY / members.Count);
        bool shift = kind is SquadOrderKind.Hold or SquadOrderKind.Retreat && tile >= 0 && tile < size * size;
        foreach ((int id, int x, int y) in members)
        {
            int goal = tile;
            if (shift)
            {
                int gx = Math.Clamp((tile % size) + (x - midX), 0, size - 1);
                int gy = Math.Clamp((tile / size) + (y - midY), 0, size - 1);
                goal = (gy * size) + gx;
            }

            SquadOrders.Give(sim, id, kind, goal, target, building, queue);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Wing {wing} ({count} regiments): {order}",
            LogField.Of("wing", CombatNames.Wings[(int)wing]), LogField.Of("count", members.Count), LogField.Of("order", kind.ToString()));
    }

    /// <summary>The regiments of the player in <paramref name="wing"/> of <paramref name="party"/>'s army, in id order.</summary>
    public static IReadOnlyList<SquadRecord> Of(GameWorld world, int party, WingKind wing)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. world.Combat.SquadsList.Where(s => s.Faction == FactionIds.Player && s.Party == party && s.Wing == wing)];
    }

    // Where a regiment stands looking from our side at the enemy: below 0 left of the axis (tiles y down), above 0 right of it.
    // (bx, by) runs from the enemy to our side, (sx, sy) from the enemy to the regiment.
    private static long CrossOf(long bx, long by, long sx, long sy) => (by * sx) - (bx * sy);

    // The tile of the regiment's leader, else of its first member that stands somewhere.
    private static bool TryTileOf(Simulation sim, SquadRecord squad, out int x, out int y)
    {
        foreach (EntityId member in squad.Members)
        {
            if (sim.Positions.TryGet(member, out Position p))
            {
                (x, y) = (p.TileX, p.TileY);
                return true;
            }
        }

        (x, y) = (0, 0);
        return false;
    }

    // A regiment of the engines: an engine's, or one whose leader crews an engine.
    private static bool IsEngines(GameWorld world, SquadRecord squad) =>
        squad.Role == SquadType.Engine || (world.PartyMembers.TryGet(squad.Leader, out PartyMember member) && member.Role == PartyRole.Crew);
}
