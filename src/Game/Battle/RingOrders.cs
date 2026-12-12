using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Sim;
using Game.Gameplay;

namespace Game.Battle;

/// <summary>
/// The ring of orders at the cursor (UI v2 wave 6, FINAL-SPEC §5.7, scheme B B03, mockup 09), Godot-free so the tests check it: which
/// orders the ring offers in an input context, in the ring's order clockwise from the top: hold, attack, onto the wall, to the tower, fall
/// back, go round, release, follow the hero — their keys where the key table (<c>data/ui/keys.json</c>) gives them one for a selection,
/// their pictures, and why one cannot be given now (no hero, no squad, no enemy squad, no wall or tower of the player). Every order of
/// the ring is an order the simulation already has; <see cref="CommandMode"/> gives it with the same command as its key.
/// </summary>
public static class RingOrders
{
    /// <summary>Hold the ground (<c>unit_order</c> hold).</summary>
    public const string Hold = "hold";

    /// <summary>Attack the nearest enemy squad (<c>squad_order</c> attack).</summary>
    public const string Attack = "attack";

    /// <summary>Man the nearest wall: in the city <c>command_station</c> on the player's nearest wall, in a battle <c>squad_order</c> take_wall.</summary>
    public const string Wall = "take_wall";

    /// <summary>Man the nearest tower (<c>command_station</c> on the player's nearest tower).</summary>
    public const string Tower = "tower";

    /// <summary>Fall back to the rally point (<c>squad_order</c> retreat).</summary>
    public const string Retreat = "retreat";

    /// <summary>Go round the nearest enemy squad (<c>squad_order</c> flank; the battle only).</summary>
    public const string Flank = "flank";

    /// <summary>Drop the orders (<c>unit_order</c> release; the city only).</summary>
    public const string Release = "release";

    /// <summary>Follow the hero (<c>unit_order</c> follow; the city only).</summary>
    public const string Follow = "follow";

    /// <summary>
    /// Step 4, wave 4.7 (A3-24): wait for my sign — the selected regiments hold and stay held until the big button «Знак!» sends them at
    /// the enemy together (the battle only; it is a <c>unit_order</c> hold now and a <c>squad_order</c> attack at the sign).
    /// </summary>
    public const string Await = "await";

    /// <summary>Refusal: no hero to follow.</summary>
    public const string NoHero = "no_hero";

    /// <summary>Refusal: no standing tower of the player.</summary>
    public const string NoTower = "no_tower";

    /// <summary>Refusal: the selected fighters are in no squad of the player.</summary>
    public const string NoSquad = "no_squad";

    /// <summary>The defence kind of a wall.</summary>
    public const string WallKind = "wall";

    /// <summary>The defence kind of a tower.</summary>
    public const string TowerKind = "tower";

    /// <summary>Every order a ring may hold, in the ring's order clockwise from the top (mockup 09).</summary>
    public static IReadOnlyList<string> All { get; } = [Hold, Attack, Wall, Tower, Retreat, Flank, Await, Release, Follow];

    // The city's orders: all but going round (no enemy squads to go round in peace).
    private static readonly IReadOnlyList<string> _city = [Hold, Attack, Wall, Tower, Retreat, Release, Follow];

    // The battle's orders: all but release and follow (the battle has no work to go back to and no hero to follow); wave 4.7: and «ждать знака».
    private static readonly IReadOnlyList<string> _battle = [Hold, Attack, Wall, Tower, Retreat, Flank, Await];

    /// <summary>
    /// The orders the ring offers in <paramref name="context"/>, in ring order. Step 2 wave 2.7 (UX-03, CUT-34): the ring no longer follows
    /// the key table — an order without a key (to the tower, release, follow in the city; to the tower, go round in the battle) stays on
    /// the ring, it is the mouse's way to it. The world map has no orders.
    /// </summary>
    public static IReadOnlyList<string> For(KeyContext context) => context switch
    {
        KeyContext.City => _city,
        KeyContext.Battle => _battle,
        _ => [],
    };

    /// <summary>The key of <paramref name="action"/> in <paramref name="context"/> for a selection («H»), or null when it has none there.</summary>
    public static string? KeyOf(KeysFile keys, KeyContext context, string action)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys.Keys.FirstOrDefault(k => k.Context == context && k.When == KeyWhen.Selection && k.Action == action)?.Key;
    }

    /// <summary>The key of <c>icons.json</c> <c>orders</c> that draws <paramref name="action"/>.</summary>
    public static string IconOf(string action) => action switch
    {
        Wall => "wall",
        Flank => "march",
        Await => Hold,
        _ => action,
    };

    /// <summary>The translation key of the order's name on the ring (<c>ui.ring.order.hold</c> …).</summary>
    public static string LabelKey(string action) => "ui.ring.order." + action;

    /// <summary>The translation key of what the order does (the ring's hover card, <c>ui.ring.tip.hold</c> …).</summary>
    public static string TipKey(string action) => "ui.ring.tip." + action;

    /// <summary>The translation key of a refusal (<c>ui.ring.refused.no_hero</c>, or the squad panel's <c>ui.squad.refused.no_enemy</c> …).</summary>
    public static string RefusalKey(string refusal) => refusal is NoHero or NoTower ? "ui.ring.refused." + refusal : "ui.squad.refused." + refusal;

    /// <summary>
    /// Why <paramref name="action"/> cannot be given to <paramref name="selected"/> now, or null when it can: follow needs the hero; attack
    /// and go round need a squad of the player and an enemy squad that does not flee; fall back needs a squad; onto the wall needs a wall of
    /// the player (in a battle one inside <paramref name="theatre"/>), to the tower a tower of the player.
    /// </summary>
    public static string? WhyNot(Simulation sim, IReadOnlyList<EntityId> selected, string action, bool battle, BattleTheatre? theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(selected);
        if (sim.World is not { } world)
        {
            return NoSquad;
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, selected);
        switch (action)
        {
            case Follow:
                return world.HeroEntity == EntityId.None ? NoHero : null;
            case Attack or Flank:
                if (squads.Count == 0)
                {
                    return NoSquad;
                }

                return squads.All(s => BattleOrders.NearestEnemySquad(sim, world, s) == 0) ? BattleOrders.NoEnemy : null;
            case Retreat or Await:
                return squads.Count == 0 ? NoSquad : null;
            case Wall when battle:
                if (squads.Count == 0)
                {
                    return NoSquad;
                }

                return squads.All(s => BattleOrders.NearestWall(sim, world, s, theatre) == EntityId.None) ? BattleOrders.NoWall : null;
            case Wall:
                return NearestDefense(sim, Middle(sim, selected), WallKind) == EntityId.None ? BattleOrders.NoWall : null;
            case Tower:
                return NearestDefense(sim, Middle(sim, selected), TowerKind) == EntityId.None ? NoTower : null;
            default:
                return null;
        }
    }

    /// <summary>The tile in the middle of <paramref name="selected"/> (the mean of their tiles), or (-1, -1) for none.</summary>
    public static (int X, int Y) Middle(Simulation sim, IReadOnlyList<EntityId> selected)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(selected);
        long x = 0;
        long y = 0;
        int n = 0;
        foreach (EntityId e in selected)
        {
            if (sim.Positions.TryGet(e, out Position p))
            {
                x += p.TileX;
                y += p.TileY;
                n++;
            }
        }

        return n == 0 ? (-1, -1) : ((int)(x / n), (int)(y / n));
    }

    /// <summary>
    /// The player's finished wall or tower (<paramref name="kind"/>: <see cref="WallKind"/> or <see cref="TowerKind"/>) nearest to the tile
    /// <paramref name="from"/> (ties to the first in the buildings' order); <see cref="EntityId.None"/> for none or without a tile.
    /// </summary>
    public static EntityId NearestDefense(Simulation sim, (int X, int Y) from, string kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || from.X < 0)
        {
            return EntityId.None;
        }

        EntityId best = EntityId.None;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = world.Buildings.Get(buildings[i]);
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active
                || !string.Equals(Construction.LevelOf(sim.Content, b).Defense?.Kind, kind, StringComparison.Ordinal))
            {
                continue;
            }

            long dx = b.X - from.X;
            long dy = b.Y - from.Y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (buildings[i], distance);
            }
        }

        return best;
    }
}
