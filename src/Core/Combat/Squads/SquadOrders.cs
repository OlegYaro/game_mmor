using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The orders of the player's squads (iteration 2, Б7, 03_combat_design §3.3; <see cref="SquadOrderCommand"/>): a squad takes one order
/// and queues the next ones behind it (Shift, at most <see cref="SquadsDef.QueueMax"/>). The order is carried out through the fighters'
/// own orders (<see cref="CombatOrder"/>), which the combat rules already walk, hold and fight by:
/// <list type="bullet">
/// <item>Attack: the line marches in its formation at the enemy squad; within <see cref="CombatBalanceDef.ContactTiles"/> of it each
/// slot takes its pair (03 §3.2 п. 3) — the enemy nearest to it that fewer of ours have taken, never all at one.</item>
/// <item>Hold: the line forms up around the tile and fights within <see cref="SquadsDef.SlotLeashTiles"/> of its slots; a charge into it is no charge.</item>
/// <item>Retreat: the line falls back to the tile in its formation and fights back only who catches up (a move);
/// −<see cref="SquadsDef.RetreatMoralePenalty"/> once, which breaks nobody.</item>
/// <item>Flank: the line walks to a waypoint <see cref="SquadsDef.FlankOffsetTiles"/> beside the enemy squad (on our side of it), then attacks it from there.</item>
/// <item>Take the wall: the fighters man the wall or tower (<see cref="CommandOrders.Station"/>).</item>
/// </list>
/// An order is looked at once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/> (shifted by the squad's id). A squad that breaks loses
/// its orders; an order the player gives a member alone (<see cref="CommandOrders"/>) drops its squad's. Nothing here rolls.
/// </summary>
internal static class SquadOrders
{
    /// <summary>Rejection: the target is no squad of a hostile faction.</summary>
    internal const string NotAnEnemySquad = "not_an_enemy_squad";

    /// <summary>Rejection: the squad has <see cref="SquadsDef.QueueMax"/> orders queued already.</summary>
    internal const string QueueFull = "queue_full";

    /// <summary>Rejection: the order is none, or has no place to go to.</summary>
    internal const string BadOrder = "bad_order";

    /// <summary>
    /// Executes <see cref="SquadOrderCommand"/>: checks the order and gives it to the player's squad <paramref name="id"/> (or queues it
    /// behind the current one when <paramref name="queue"/> and the squad has one). A hold without a tile holds where the leader stands; a
    /// retreat without one falls back to the squad's rally tile (<see cref="Squads.RallyTile"/>).
    /// </summary>
    internal static void Give(Simulation sim, int id, SquadOrderKind kind, int tile, int target, EntityId building, bool queue)
    {
        const string Kind = SquadOrderCommand.KindName;
        if (!Squads.TryOwn(sim, Kind, id, out GameWorld world, out int index))
        {
            return;
        }

        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        int size = world.Size;
        switch (kind)
        {
            case SquadOrderKind.Attack or SquadOrderKind.Flank:
                if (!Squads.TryGetById(world, target, out SquadRecord enemy) || !FactionRules.IsHostile(sim, squad.Faction, enemy.Faction))
                {
                    Squads.Reject(sim, world, Kind, NotAnEnemySquad);
                    return;
                }

                tile = -1;
                building = EntityId.None;
                break;
            case SquadOrderKind.Hold or SquadOrderKind.Retreat:
                if (tile < 0)
                {
                    tile = kind == SquadOrderKind.Retreat ? Squads.RallyTile(sim, world, squad)
                        : sim.Positions.TryGet(squad.Leader, out Position at) ? (at.TileY * size) + at.TileX : -1;
                }

                if (tile < 0 || tile >= size * size)
                {
                    Squads.Reject(sim, world, Kind, tile < 0 ? BadOrder : CommandOrders.OffMap);
                    return;
                }

                target = 0;
                building = EntityId.None;
                break;
            case SquadOrderKind.TakeWall:
                if (building == EntityId.None)
                {
                    Squads.Reject(sim, world, Kind, CommandOrders.NotAStation);
                    return;
                }

                (tile, target) = (-1, 0);
                break;
            default:
                Squads.Reject(sim, world, Kind, BadOrder);
                return;
        }

        var order = new SquadOrder(kind, tile, target, building, -1, sim.Tick);
        if (queue && squad.Order.Kind != SquadOrderKind.None)
        {
            if (squad.Queue.Count >= sim.Content.Combat.SquadRules.QueueMax)
            {
                Squads.Reject(sim, world, Kind, QueueFull);
                return;
            }

            squads[index] = squad with { Queue = [.. squad.Queue, order] };
            sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {id} queues {order}", LogField.Of("id", id), LogField.Of("order", kind.ToString()));
            return;
        }

        squads[index] = squad with { Order = order, Queue = [] };
        Begin(sim, world, index);
        sim.Log.Write(sim.Tick, LogLevel.Info, CommandOrders.LogCategory, "Squad {id}: {order}", LogField.Of("id", id), LogField.Of("order", kind.ToString()));
    }

    /// <summary>The player gave some of <paramref name="units"/> an order of their own: the squads they are in drop their orders and queues.</summary>
    internal static void Forget(GameWorld world, UnitSelection units)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        foreach (EntityId unit in units)
        {
            int index = world.Combat.SquadIndexOf(unit);
            if (index >= 0 && squads[index].Order.Kind != SquadOrderKind.None)
            {
                squads[index] = squads[index] with { Order = SquadOrder.None, Queue = [] };
            }
        }
    }

    /// <summary>The squads' orders of this tick (the combat system, after the squads formed): each squad whose turn it is goes on with its order.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        int interval = sim.Content.Combat.ThinkIntervalTicks;
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            if (squad.Order.Kind == SquadOrderKind.None || squad.IsRouting || (sim.Tick + squad.Id) % interval != 0)
            {
                continue;
            }

            switch (squad.Order.Kind)
            {
                case SquadOrderKind.Attack:
                    if (!Squads.TryGetById(world, squad.Order.TargetSquad, out SquadRecord enemy) || enemy.IsRouting)
                    {
                        Complete(sim, world, i);
                    }
                    else
                    {
                        Advance(sim, world, i, enemy);
                    }

                    break;
                case SquadOrderKind.Flank:
                    if (!Squads.TryGetById(world, squad.Order.TargetSquad, out SquadRecord flanked) || flanked.IsRouting)
                    {
                        Complete(sim, world, i);
                    }
                    else if (squad.Order.Waypoint < 0 || Arrived(sim, world, squad, squad.Order.Waypoint))
                    {
                        // Round the side: from here on it is an attack, with the bonus of the side or the back it comes from.
                        squads[i] = squad with { Order = squad.Order with { Kind = SquadOrderKind.Attack, Waypoint = -1, Tile = -1 } };
                        Advance(sim, world, i, flanked);
                    }

                    break;
                case SquadOrderKind.Retreat:
                    if (!AnyMoving(world, squad))
                    {
                        Complete(sim, world, i);
                    }

                    break;
                case SquadOrderKind.Hold or SquadOrderKind.TakeWall:
                    // A hold and a wall last until another order; one queued behind them goes on once the line stands.
                    if (squad.Queue.Count > 0 && !AnyMoving(world, squad))
                    {
                        Complete(sim, world, i);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// The pairs of an attack (03 §3.2 п. 3): for each of <paramref name="members"/> in slot order, the enemy of <paramref name="enemies"/>
    /// nearest to it among those taken by fewer than ⌈members / enemies⌉ of ours; ties to the earlier enemy slot. A member whose position
    /// is unknown gets <see cref="EntityId.None"/>.
    /// </summary>
    internal static EntityId[] Pairs(Simulation sim, IReadOnlyList<EntityId> members, IReadOnlyList<EntityId> enemies)
    {
        var pairs = new EntityId[members.Count];
        if (enemies.Count == 0)
        {
            return pairs;
        }

        int cap = (members.Count + enemies.Count - 1) / enemies.Count;
        var load = new int[enemies.Count];
        for (int i = 0; i < members.Count; i++)
        {
            if (!sim.Positions.TryGet(members[i], out Position m))
            {
                continue;
            }

            int best = -1;
            long bestDistance = long.MaxValue;
            for (int j = 0; j < enemies.Count; j++)
            {
                if (load[j] >= cap || !sim.Positions.TryGet(enemies[j], out Position e))
                {
                    continue;
                }

                long dx = e.TileX - m.TileX;
                long dy = e.TileY - m.TileY;
                long distance = (dx * dx) + (dy * dy);
                if (distance < bestDistance)
                {
                    (best, bestDistance) = (j, distance);
                }
            }

            if (best >= 0)
            {
                load[best]++;
                pairs[i] = enemies[best];
            }
        }

        return pairs;
    }

    // Starts the current order of squad `index`.
    private static void Begin(Simulation sim, GameWorld world, int index)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        SquadOrder order = squad.Order;
        int size = world.Size;
        var members = new UnitSelection(squad.Members);
        switch (order.Kind)
        {
            case SquadOrderKind.Attack:
                if (Squads.TryGetById(world, order.TargetSquad, out SquadRecord enemy))
                {
                    Advance(sim, world, index, enemy);
                }

                break;
            case SquadOrderKind.Flank:
                if (!Squads.TryGetById(world, order.TargetSquad, out SquadRecord flanked))
                {
                    break;
                }

                int waypoint = Waypoint(sim, world, squad, flanked);
                squads[index] = squad = squad with { Order = order with { Waypoint = waypoint } };
                if (waypoint < 0)
                {
                    Advance(sim, world, index, flanked);
                }
                else
                {
                    March(sim, world, index, waypoint);
                }

                break;
            case SquadOrderKind.Hold:
                March(sim, world, index, order.Tile);
                break;
            case SquadOrderKind.Retreat:
                // An orderly fall back (03 §3.3): it costs once, but never breaks the squad.
                MoraleDef rules = sim.Content.Combat.MoraleRules;
                int floor = Math.Min(squad.Morale, squad.State == MoraleState.Rallying ? rules.RoutAgainBelow : rules.RoutBelow);
                squads[index] = squad with { Morale = Math.Max(floor, squad.Morale - sim.Content.Combat.SquadRules.RetreatMoralePenalty) };
                Morale.Judge(sim, world, index, Morale.CauseLosses);
                March(sim, world, index, order.Tile);
                break;
            case SquadOrderKind.TakeWall:
                CommandOrders.Station(sim, members, order.TargetBuilding);
                squads[index] = squads[index] with { Order = order }; // the station's own check dropped the order of the members' squad
                break;
        }
    }

    // The current order is done: the next queued one starts, or the squad is left without one.
    private static void Complete(Simulation sim, GameWorld world, int index)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        if (squad.Queue.Count == 0)
        {
            squads[index] = squad with { Order = SquadOrder.None };
            return;
        }

        squads[index] = squad with { Order = squad.Queue[0] with { IssuedTick = sim.Tick }, Queue = [.. squad.Queue.Skip(1)] };
        Begin(sim, world, index);
    }

    // An attack goes on: out of contact the line marches at the enemy's leader (again once it moved away from the goal), in contact each
    // member without a living pair of that squad takes one.
    private static void Advance(Simulation sim, GameWorld world, int index, SquadRecord enemy)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        int size = world.Size;
        if (!sim.Positions.TryGet(enemy.Leader, out Position target))
        {
            return;
        }

        int goal = (target.TileY * size) + target.TileX;
        if (Gap(sim, squad, enemy) > sim.Content.Combat.ContactTiles)
        {
            int last = squad.Order.Tile;
            if (last < 0 || AgentMovement.Distance(last % size, last / size, target.TileX, target.TileY) > sim.Content.Combat.SquadRules.SlotLeashTiles)
            {
                squads[index] = squad with { Order = squad.Order with { Tile = goal } };
                March(sim, world, index, goal);
            }

            return;
        }

        var free = new List<EntityId>(squad.Members.Count);
        var targets = new List<EntityId>(enemy.Members.Count);
        foreach (EntityId e in enemy.Members)
        {
            if (TargetIndex.CanFight(world.Combatants, e))
            {
                targets.Add(e);
            }
        }

        foreach (EntityId member in squad.Members)
        {
            if (!world.CombatOrders.TryGet(member, out CombatOrder order) || order.Kind != CombatOrderKind.Attack || !enemy.Has(order.Target)
                || !TargetIndex.CanFight(world.Combatants, order.Target))
            {
                free.Add(member);
            }
        }

        if (free.Count == 0 || targets.Count == 0)
        {
            return;
        }

        EntityId[] pairs = Pairs(sim, free, targets);
        for (int i = 0; i < free.Count; i++)
        {
            if (pairs[i] != EntityId.None)
            {
                CombatRules.SetOrder(sim, free[i], new CombatOrder(CombatOrderKind.Attack, -1, pairs[i], CombatStance.Aggressive, sim.Tick, ByPlayer: true));
            }
        }

        if (sim.Positions.TryGet(squad.Leader, out Position lp))
        {
            byte facing = Squads.FacingTowards((lp.TileY * size) + lp.TileX, goal, size);
            if (!squads[index].IsTurning && facing != squads[index].Facing && !InContact(sim, world, squads[index]))
            {
                squads[index] = squads[index] with { Facing = facing, TurnFacing = facing };
            }
        }
    }

    // The line walks in its formation to `tile` (each member to its slot there, then holds) and faces the way.
    private static void March(Simulation sim, GameWorld world, int index, int tile)
    {
        List<SquadRecord> squads = world.Combat.SquadsList;
        SquadRecord squad = squads[index];
        int size = world.Size;
        CommandOrders.FormUp(sim, new UnitSelection(squad.Members), tile % size, tile / size);
        if (sim.Positions.TryGet(squad.Leader, out Position lp) && !squad.IsTurning)
        {
            byte facing = Squads.FacingTowards((lp.TileY * size) + lp.TileX, tile, size);
            if (facing != squad.Facing && (lp.TileY * size) + lp.TileX != tile)
            {
                squads[index] = squad with { Facing = facing, TurnFacing = facing };
            }
        }
    }

    // The waypoint of a flank: `FlankOffsetTiles` beside the enemy's leader across the line from us to it, on the side nearer to our
    // leader; -1 when either leader has no place or the two stand together.
    private static int Waypoint(Simulation sim, GameWorld world, SquadRecord squad, SquadRecord enemy)
    {
        if (!sim.Positions.TryGet(squad.Leader, out Position own) || !sim.Positions.TryGet(enemy.Leader, out Position them))
        {
            return -1;
        }

        (int fx, int fy) = Formations.Facing(own.TileX, own.TileY, them.TileX, them.TileY);
        if (own.TileX == them.TileX && own.TileY == them.TileY)
        {
            return -1;
        }

        int offset = sim.Content.Combat.SquadRules.FlankOffsetTiles;
        int size = world.Size;
        int best = -1;
        long bestDistance = long.MaxValue;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            int x = Math.Clamp(them.TileX + (side * -fy * offset), 0, size - 1);
            int y = Math.Clamp(them.TileY + (side * fx * offset), 0, size - 1);
            long dx = x - own.TileX;
            long dy = y - own.TileY;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance) = ((y * size) + x, distance);
            }
        }

        return best;
    }

    // The least distance (tiles) between a member of `squad` and one of `enemy`.
    private static int Gap(Simulation sim, SquadRecord squad, SquadRecord enemy)
    {
        int gap = int.MaxValue;
        foreach (EntityId a in squad.Members)
        {
            if (!sim.Positions.TryGet(a, out Position p))
            {
                continue;
            }

            foreach (EntityId b in enemy.Members)
            {
                if (sim.Positions.TryGet(b, out Position q))
                {
                    gap = Math.Min(gap, AgentMovement.Distance(p.TileX, p.TileY, q.TileX, q.TileY));
                }
            }
        }

        return gap;
    }

    // True when a member fights somebody.
    private static bool InContact(Simulation sim, GameWorld world, SquadRecord squad)
    {
        foreach (EntityId member in squad.Members)
        {
            if (world.Combatants.TryGet(member, out Combatant c) && c.Target != EntityId.None && sim.Positions.Has(c.Target))
            {
                return true;
            }
        }

        return false;
    }

    // True when the leader stands within a tile of `tile`, or the line stopped.
    private static bool Arrived(Simulation sim, GameWorld world, SquadRecord squad, int tile) =>
        !AnyMoving(world, squad)
        || (sim.Positions.TryGet(squad.Leader, out Position p) && AgentMovement.Distance(p.TileX, p.TileY, tile % world.Size, tile / world.Size) <= 1);

    private static bool AnyMoving(GameWorld world, SquadRecord squad)
    {
        foreach (EntityId member in squad.Members)
        {
            if (world.Movers.TryGet(member, out Heroes.Mover mover) && mover.IsMoving)
            {
                return true;
            }
        }

        return false;
    }
}
