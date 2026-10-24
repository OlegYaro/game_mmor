using Core.Determinism;
using Core.Entities;

namespace Core.Combat;

/// <summary>Why the alarm is on. Append only.</summary>
public enum AlarmReason : byte
{
    /// <summary>The alarm is off.</summary>
    None = 0,

    /// <summary>A raid warning raised it.</summary>
    Raid = 1,

    /// <summary>The player rang the bell (<see cref="Sim.SetAlarmCommand"/>).</summary>
    Manual = 2,
}

/// <summary>The settlement's alarm (ADR 0014 a).</summary>
/// <param name="On">True while the alarm is on.</param>
/// <param name="Reason">Why it is on; <see cref="AlarmReason.None"/> when off.</param>
/// <param name="SinceTick">Tick it was raised; -1 when off.</param>
/// <param name="QuietSinceTick">Tick since which no living enemy has been in the settlement; -1 while there is one or the alarm is off.</param>
/// <param name="CallToArms">
/// "Everyone to the defence" (24.10.2026, format v11, <see cref="Sim.CallToArmsCommand"/>): while the alarm is on, the
/// villagers do not take shelter but stand at the posts with the soldiers. False whenever the alarm is off.
/// </param>
public readonly record struct AlarmState(bool On, AlarmReason Reason, long SinceTick, long QuietSinceTick, bool CallToArms = false) : IStateHashable
{
    /// <summary>The alarm when it is off (new game, saves from before format v10).</summary>
    public static AlarmState Off { get; } = new(false, AlarmReason.None, -1, -1);

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(On);
        writer.WriteByte((byte)Reason);
        writer.WriteInt64(SinceTick);
        writer.WriteInt64(QuietSinceTick);
        writer.WriteBool(CallToArms);
    }
}

/// <summary>
/// An arrow or bolt in flight (ADR 0014 b): it hits <paramref name="Target"/> at <paramref name="ImpactTick"/> unless the
/// target is gone or cover stops it; there are no misses otherwise. The damage roll happens on impact.
/// </summary>
/// <param name="Id">Projectile number.</param>
/// <param name="Shooter">Who shot it.</param>
/// <param name="Target">Whom it flies at.</param>
/// <param name="FromTile">Tile index it was shot from (cover and height are judged from it).</param>
/// <param name="ImpactTick">Tick it hits.</param>
/// <param name="Attack">The shooter's Attack when it shot.</param>
/// <param name="DamageMin">Least damage.</param>
/// <param name="DamageMax">Most damage.</param>
public readonly record struct Projectile(int Id, EntityId Shooter, EntityId Target, int FromTile, long ImpactTick, int Attack, int DamageMin, int DamageMax)
    : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        Shooter.WriteState(writer);
        Target.WriteState(writer);
        writer.WriteInt32(FromTile);
        writer.WriteInt64(ImpactTick);
        writer.WriteInt32(Attack);
        writer.WriteInt32(DamageMin);
        writer.WriteInt32(DamageMax);
    }
}

/// <summary>Saved form of the <see cref="CombatState"/> (format v10; the squads since v14).</summary>
/// <param name="Alarm">The alarm.</param>
/// <param name="Projectiles">Projectiles in flight, in number order.</param>
/// <param name="NextProjectileId">Number of the next projectile.</param>
/// <param name="Squads">The player's squads by ascending number (25.10.2026, format v14; empty before).</param>
public sealed record CombatSnapshot(AlarmState Alarm, IReadOnlyList<Projectile> Projectiles, int NextProjectileId, IReadOnlyList<Squad>? Squads = null)
{
    /// <summary>The squads, never null.</summary>
    internal IReadOnlyList<Squad> SquadList => Squads ?? [];

    /// <inheritdoc />
    public bool Equals(CombatSnapshot? other) =>
        other is not null && Alarm == other.Alarm && NextProjectileId == other.NextProjectileId && Projectiles.SequenceEqual(other.Projectiles)
        && SquadList.SequenceEqual(other.SquadList);

    /// <inheritdoc />
    public override int GetHashCode() => (NextProjectileId * 31) + Projectiles.Count;
}

/// <summary>
/// The fight's own state (ADR 0014 a, hash subsystem <see cref="Sim.Simulation.CombatHashName"/>): the alarm, the
/// projectiles in flight and the player's squads (<see cref="Combat.Squads"/>, format v14). Saved whole (format v10). <see cref="CombatRules"/> (slice C2) and <see cref="Raids.AlarmRules"/>
/// (C3) change it; this class only holds the data.
/// </summary>
public sealed class CombatState : IStateHashable
{
    /// <summary>Number of the first projectile.</summary>
    public const int FirstProjectileId = 1;

    internal readonly List<Projectile> ProjectilesList = [];

    internal readonly List<Squad> SquadsList = [];

    /// <summary>The state of a new game and of every save from before format v10: alarm off, nothing in flight.</summary>
    public static CombatSnapshot Empty { get; } = new(AlarmState.Off, [], FirstProjectileId);

    /// <summary>The alarm.</summary>
    public AlarmState Alarm { get; internal set; } = AlarmState.Off;

    /// <summary>Projectiles in flight, in number order.</summary>
    public IReadOnlyList<Projectile> Projectiles => ProjectilesList;

    /// <summary>Number the next projectile gets.</summary>
    public int NextProjectileId { get; internal set; } = FirstProjectileId;

    /// <summary>The player's squads, by ascending number (<see cref="Combat.Squads"/>).</summary>
    public IReadOnlyList<Squad> Squads => SquadsList;

    /// <summary>Snapshot for saving.</summary>
    public CombatSnapshot CaptureState() => new(Alarm, ProjectilesList.ToArray(), NextProjectileId, SquadsList.ToArray());

    /// <summary>Replaces the whole state with <paramref name="state"/> (checked by the caller).</summary>
    internal void Load(CombatSnapshot state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Alarm = state.Alarm;
        NextProjectileId = state.NextProjectileId;
        ProjectilesList.Clear();
        ProjectilesList.AddRange(state.Projectiles);
        SquadsList.Clear();
        SquadsList.AddRange(state.SquadList);
    }

    /// <summary>
    /// Writes the alarm, the next projectile number, the number of projectiles, then each; then, only when there is a squad
    /// (format v14), the number of squads and each: without squads the hash is the one of the formats before.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Alarm.WriteState(writer);
        writer.WriteInt32(NextProjectileId);
        writer.WriteInt32(ProjectilesList.Count);
        foreach (Projectile projectile in ProjectilesList)
        {
            projectile.WriteState(writer);
        }

        if (SquadsList.Count > 0)
        {
            writer.WriteInt32(SquadsList.Count);
            foreach (Squad squad in SquadsList)
            {
                squad.WriteState(writer);
            }
        }
    }

    /// <summary>
    /// Checks <paramref name="state"/> at <paramref name="tick"/>: a known alarm reason (none exactly when off), projectiles in
    /// number order below the next number, at most <paramref name="maxProjectiles"/>, all hitting after the tick; squads
    /// as <see cref="Combat.Squads.Check"/> wants them (at most <paramref name="maxSquadUnits"/> fighters each). The first
    /// problem, or null.
    /// </summary>
    internal static string? Check(CombatSnapshot state, long tick, int maxProjectiles, int maxSquadUnits = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(state);
        AlarmState alarm = state.Alarm;
        if (!Enum.IsDefined(alarm.Reason) || alarm.On == (alarm.Reason == AlarmReason.None) || alarm.SinceTick > tick || alarm.QuietSinceTick > tick
            || (!alarm.On && (alarm.SinceTick != -1 || alarm.QuietSinceTick != -1 || alarm.CallToArms)))
        {
            return $"alarm {alarm} is inconsistent";
        }

        if (state.NextProjectileId < FirstProjectileId || state.Projectiles.Count > maxProjectiles)
        {
            return $"next projectile {state.NextProjectileId} or {state.Projectiles.Count} projectiles out of range";
        }

        int previous = FirstProjectileId - 1;
        foreach (Projectile p in state.Projectiles)
        {
            if (p.Id <= previous || p.Id >= state.NextProjectileId || p.ImpactTick <= tick || p.DamageMin < 0 || p.DamageMax < p.DamageMin || p.FromTile < 0)
            {
                return $"projectile {p} is invalid or out of order";
            }

            previous = p.Id;
        }

        return Combat.Squads.Check(state.SquadList, maxSquadUnits);
    }
}
