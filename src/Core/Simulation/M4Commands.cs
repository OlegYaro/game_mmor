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
/// Orders the <paramref name="Units"/> to walk to tile (<paramref name="X"/>, <paramref name="Y"/>) and hold there, each
/// on its own cell (command mode; slice C5, <see cref="CommandOrders.Move"/>).
/// </summary>
/// <param name="Units">The fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public sealed record CommandMoveCommand(UnitSelection Units, int X, int Y) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_move";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Move(sim, Units, X, Y);
    }

    /// <summary>Writes the fighters, then X and Y as Int32.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
    }
}

/// <summary>Orders the <paramref name="Units"/> to attack <paramref name="Target"/> (slice C5, <see cref="CommandOrders.Attack"/>).</summary>
/// <param name="Units">The fighters.</param>
/// <param name="Target">The enemy.</param>
public sealed record CommandAttackCommand(UnitSelection Units, EntityId Target) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_attack";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Attack(sim, Units, Target);
    }

    /// <summary>Writes the fighters, then the target.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        Target.WriteState(writer);
    }
}

/// <summary>Orders the <paramref name="Units"/> to stand and fight whoever comes (slice C5, <see cref="CommandOrders.Hold"/>).</summary>
/// <param name="Units">The fighters.</param>
public sealed record CommandHoldCommand(UnitSelection Units) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_hold";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Hold(sim, Units);
    }

    /// <summary>Writes the fighters.</summary>
    public void WriteState(StateWriter writer) => Units.WriteState(writer);
}

/// <summary>Takes the order off the <paramref name="Units"/>: back to their posts (slice C5, <see cref="CommandOrders.Release"/>).</summary>
/// <param name="Units">The fighters.</param>
public sealed record CommandReleaseCommand(UnitSelection Units) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_release";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Release(sim, Units);
    }

    /// <summary>Writes the fighters.</summary>
    public void WriteState(StateWriter writer) => Units.WriteState(writer);
}

/// <summary>Orders the <paramref name="Units"/> to follow the hero (slice C5 with C6, <see cref="CommandOrders.Follow"/>).</summary>
/// <param name="Units">The fighters.</param>
public sealed record CommandFollowCommand(UnitSelection Units) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_follow";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Follow(sim, Units);
    }

    /// <summary>Writes the fighters.</summary>
    public void WriteState(StateWriter writer) => Units.WriteState(writer);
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

/// <summary>Sets what the player's assault on a faction settlement aims at (slice C6, <see cref="PlayerRaidRules.SetMode"/>).</summary>
/// <param name="Settlement">Settlement number.</param>
/// <param name="Mode"><c>plunder</c> or <c>destroy</c> (<see cref="FactionNames.AssaultModes"/>).</param>
public sealed record SetRaidModeCommand(int Settlement, string Mode) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_raid_mode";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        PlayerRaidRules.SetMode(sim, Settlement, Mode);
    }

    /// <summary>Writes the settlement and the mode.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteString(Mode);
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
