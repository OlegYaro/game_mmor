using Core.Combat;
using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Orders the <paramref name="Units"/> onto the tower or wall <paramref name="Building"/> (25.10.2026, owner's decision «приказ
/// на башню», <see cref="CommandOrders.Station"/>): each takes a tile of the tower's footprint first, then of the wall tops
/// joined to it, nearest first; one that cannot walk up there is put up from the foot of its tile, as a tower's archer is.
/// They stay there as posts (until <see cref="CommandReleaseCommand"/>), fight what comes and the tower's range bonus counts.
/// </summary>
/// <param name="Units">The fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Building">The player's tower or wall.</param>
public sealed record CommandStationCommand(UnitSelection Units, EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_station";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Station(sim, Units, Building);
    }

    /// <summary>Writes the fighters, then the building.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        Building.WriteState(writer);
    }
}

/// <summary>
/// Remembers the <paramref name="Units"/> as squad <paramref name="Number"/> (1 to <see cref="Squads.Count"/>; 25.10.2026,
/// format v14: squads are kept in the save and the replay, <see cref="Squads"/>). A fighter is in one squad at most, so the
/// units leave the squads they were in (a squad left empty is gone). An empty selection forgets the squad, like
/// <see cref="ClearSquadCommand"/>. Fighters the player cannot command are skipped; a number out of range is refused.
/// </summary>
/// <param name="Number">The squad's number, 1 to 9.</param>
/// <param name="Units">Its fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
public sealed record SetSquadCommand(int Number, UnitSelection Units) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_squad";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Squads.Set(sim, Number, Units);
    }

    /// <summary>Writes the number, then the fighters.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Number);
        Units.WriteState(writer);
    }
}

/// <summary>
/// Forgets squad <paramref name="Number"/> (25.10.2026, format v14, <see cref="Squads"/>): its fighters keep their orders
/// and stay where they are. A number out of range is refused; an empty squad is left as it is.
/// </summary>
/// <param name="Number">The squad's number, 1 to 9.</param>
public sealed record ClearSquadCommand(int Number) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "clear_squad";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Squads.Clear(sim, Number);
    }

    /// <summary>Writes the number.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Number);
    }
}

/// <summary>
/// «Собрать отряд» (iteration 2, Б7, 03_combat_design §16 п. 3, OD-D07, OD-D28; format v25): the members of the player's squad
/// <paramref name="Squad"/> leave their posts on the walls and towers and their work and form up around the leader; its order is
/// dropped. Refused for an id that is no squad of the player or one that flees.
/// </summary>
/// <param name="Squad">The squad's id (<see cref="SquadRecord.Id"/>).</param>
public sealed record GatherSquadCommand(int Squad) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "gather_squad";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Squads.Gather(sim, Squad);
    }

    /// <summary>Writes the squad's id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Squad);
    }
}

/// <summary>
/// An order to the player's squad <paramref name="Squad"/> (iteration 2, Б7, 03_combat_design §3.3; format v25; <see cref="SquadOrders"/>):
/// attack or go round the enemy squad <paramref name="Target"/>, hold the ground at <paramref name="Tile"/> (-1: where the leader
/// stands), fall back to <paramref name="Tile"/> (-1: its rally point), take the wall or tower <paramref name="Building"/>.
/// <paramref name="Queue"/> (Shift) puts it behind the squad's current order. Refused for no squad of the player, a fleeing one, a
/// target that is no enemy squad, a tile off the map and a full queue.
/// </summary>
/// <param name="Squad">The squad's id.</param>
/// <param name="Order">What to do; not <see cref="SquadOrderKind.None"/>.</param>
/// <param name="Tile">The tile of a hold or a retreat, or -1.</param>
/// <param name="Target">The enemy squad's id of an attack or a flank, or 0.</param>
/// <param name="Building">The wall or tower to take, or <see cref="EntityId.None"/>.</param>
/// <param name="Queue">True to queue it behind the current order.</param>
public sealed record SquadOrderCommand(int Squad, SquadOrderKind Order, int Tile, int Target, EntityId Building, bool Queue) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "squad_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        SquadOrders.Give(sim, Squad, Order, Tile, Target, Building, Queue);
    }

    /// <summary>Writes every field in declaration order (the order as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Squad);
        writer.WriteByte((byte)Order);
        writer.WriteInt32(Tile);
        writer.WriteInt32(Target);
        Building.WriteState(writer);
        writer.WriteBool(Queue);
    }
}
