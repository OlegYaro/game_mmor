using System.Collections;
using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Raids;

namespace Core.Sim;

/// <summary>
/// The fighters an order names (command mode, <c>docs/research/command-mode.md</c>), in the order the game sent them
/// (it sorts its selection by id). Equality is by content, so commands compare by value (replays, saves).
/// </summary>
public readonly struct UnitSelection : IEquatable<UnitSelection>, IReadOnlyList<EntityId>
{
    /// <summary>A selection of <paramref name="units"/> (copied).</summary>
    public UnitSelection(IEnumerable<EntityId> units)
    {
        ArgumentNullException.ThrowIfNull(units);
        Units = [.. units];
    }

    /// <summary>The fighters, in order (empty for the default value).</summary>
    public IReadOnlyList<EntityId> Units
    {
        get => field ?? [];
    }

    /// <inheritdoc />
    public int Count => Units.Count;

    /// <inheritdoc />
    public EntityId this[int index] => Units[index];

    /// <summary>Equality by content.</summary>
    public static bool operator ==(UnitSelection left, UnitSelection right) => left.Equals(right);

    /// <summary>Inequality by content.</summary>
    public static bool operator !=(UnitSelection left, UnitSelection right) => !left.Equals(right);

    /// <summary>Writes the number of fighters, then each.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Count);
        foreach (EntityId unit in Units)
        {
            unit.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(UnitSelection other) => Units.SequenceEqual(other.Units);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is UnitSelection other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        int hash = Count;
        foreach (EntityId unit in Units)
        {
            hash = (hash * 31) + unit.GetHashCode();
        }

        return hash;
    }

    /// <inheritdoc />
    public IEnumerator<EntityId> GetEnumerator() => Units.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// An order of command mode to the fighters <paramref name="Units"/> (slice C5, <see cref="CommandOrders"/>; step 4 wave 4.1: one command in
/// place of <c>command_move</c>, <c>command_attack</c>, <c>command_hold</c>, <c>command_release</c> and <c>command_follow</c>, so the game's
/// commands make room for the big army): walk to <paramref name="Tile"/> and hold there each on its own cell, attack <paramref name="Target"/>,
/// stand and fight, drop the order, or follow the hero. A field the order does not use is -1 or <see cref="EntityId.None"/>.
/// </summary>
/// <param name="Units">The fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Order">What to do.</param>
/// <param name="Tile">The tile index (row × map size + column) of <see cref="UnitOrder.Move"/>; -1 for the others.</param>
/// <param name="Target">The enemy of <see cref="UnitOrder.Attack"/>; <see cref="EntityId.None"/> for the others.</param>
public sealed record UnitOrderCommand(UnitSelection Units, UnitOrder Order, int Tile, EntityId Target) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "unit_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <summary>Walk to tile index <paramref name="tile"/> and hold there.</summary>
    public static UnitOrderCommand Move(UnitSelection units, int tile) => new(units, UnitOrder.Move, tile, EntityId.None);

    /// <summary>Go for <paramref name="target"/>.</summary>
    public static UnitOrderCommand Attack(UnitSelection units, EntityId target) => new(units, UnitOrder.Attack, -1, target);

    /// <summary>Stand and fight whoever comes.</summary>
    public static UnitOrderCommand Hold(UnitSelection units) => new(units, UnitOrder.Hold, -1, EntityId.None);

    /// <summary>Drop the order.</summary>
    public static UnitOrderCommand Release(UnitSelection units) => new(units, UnitOrder.Release, -1, EntityId.None);

    /// <summary>Follow the hero.</summary>
    public static UnitOrderCommand Follow(UnitSelection units) => new(units, UnitOrder.Follow, -1, EntityId.None);

    /// <summary>Step 4, wave 4.5 (Р1): leave the army.</summary>
    public static UnitOrderCommand Disband(UnitSelection units) => new(units, UnitOrder.Disband, -1, EntityId.None);

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        switch (Order)
        {
            case UnitOrder.Move:
                CommandOrders.Move(sim, Units, Tile);
                break;
            case UnitOrder.Attack:
                CommandOrders.Attack(sim, Units, Target);
                break;
            case UnitOrder.Hold:
                CommandOrders.Hold(sim, Units);
                break;
            case UnitOrder.Release:
                CommandOrders.Release(sim, Units);
                break;
            case UnitOrder.Follow:
                CommandOrders.Follow(sim, Units);
                break;
            case UnitOrder.Disband:
                CommandOrders.Disband(sim, Units);
                break;
            default:
                CommandOrders.RefuseUnknown(sim);
                break;
        }
    }

    /// <summary>Writes the fighters, the order as one byte, the tile and the target.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        writer.WriteByte((byte)Order);
        writer.WriteInt32(Tile);
        Target.WriteState(writer);
    }
}

/// <summary>Rings the bell or calls the alarm off (slice C3, <see cref="AlarmRules.SetManual"/>).</summary>
/// <param name="On">True to raise the alarm, false to end it.</param>
public sealed record SetAlarmCommand(bool On) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_alarm";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        AlarmRules.SetManual(sim, On);
    }

    /// <summary>Writes the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(On);
    }
}

/// <summary>Sends the hero into the shelter or brings it out (A11, slice C3, <see cref="AlarmRules.HeroShelter"/>).</summary>
/// <param name="On">True to take shelter, false to come out.</param>
public sealed record HeroShelterCommand(bool On) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "hero_shelter";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        AlarmRules.HeroShelter(sim, On);
    }

    /// <summary>Writes the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(On);
    }
}

/// <summary>Developer console: puts a fighter of <paramref name="Unit"/> for <paramref name="Faction"/> on a tile (NFR-07; slice C2, <see cref="CombatRules.DevSpawn"/>).</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Faction">Faction name (<c>player</c> or a race id).</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public sealed record DevSpawnUnitCommand(string Unit, string Faction, int X, int Y) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_spawn_unit";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CombatRules.DevSpawn(sim, Unit, Faction, X, Y);
    }

    /// <summary>Writes the unit, the faction, X and Y.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Unit);
        writer.WriteString(Faction);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
    }
}

/// <summary>Developer console: changes the relation of the player to <paramref name="Faction"/> by <paramref name="Delta"/> (reason <c>debug</c>; slice C1, <see cref="RelationRules.DevAdd"/>).</summary>
/// <param name="Faction">Faction name (a race id).</param>
/// <param name="Delta">Change of the relation.</param>
public sealed record DevRelationCommand(string Faction, int Delta) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_relation";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        RelationRules.DevAdd(sim, Faction, Delta);
    }

    /// <summary>Writes the faction and the change.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Faction);
        writer.WriteInt32(Delta);
    }
}

/// <summary>Developer console: <paramref name="Faction"/> decides a raid at once (slice C3, <see cref="RaidRules.DevForce"/>).</summary>
/// <param name="Faction">Faction name (a race id).</param>
/// <param name="Points">Raid points; 0 for the formula's.</param>
public sealed record DevForceRaidCommand(string Faction, int Points) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_force_raid";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        RaidRules.DevForce(sim, Faction, Points);
    }

    /// <summary>Writes the faction and the points.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Faction);
        writer.WriteInt32(Points);
    }
}

/// <summary>The outcome of an M4 command whose slice is not in this build yet (ADR 0014 г).</summary>
internal static class M4CommandOutcome
{
    /// <summary>
    /// Turns command <paramref name="kind"/> down: a warning in the log (it names the slice that carries it out) and, in a
    /// game, a <see cref="CombatEventKind.CommandRejected"/> event with <see cref="CombatEvent.NotImplementedYet"/>. The
    /// state does not change.
    /// </summary>
    public static void NotYet(Simulation sim, string kind, string slice, string details)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.Log.Write(sim.Tick, LogLevel.Warning, "commands", "{kind} ({details}) ignored: it is carried out from slice {slice} of M4 on",
            LogField.Of("kind", kind), LogField.Of("details", details), LogField.Of("slice", slice));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, CombatEvent.NotImplementedYet, -1, -1);
    }
}
