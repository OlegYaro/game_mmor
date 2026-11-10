using Core.Content;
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
/// <param name="TargetTile">
/// The tile a shot at the ground falls on (format v23, frame K-2: the catapult's stone of v1, 06_siege_research §6.2 п. 2);
/// -1 for an arrow at <paramref name="Target"/> (every projectile today).
/// </param>
/// <param name="Splash">Tiles around <paramref name="TargetTile"/> it hits (format v23, frame K-2); 0 today.</param>
public readonly record struct Projectile(int Id, EntityId Shooter, EntityId Target, int FromTile, long ImpactTick, int Attack, int DamageMin, int DamageMax,
    int TargetTile = -1, int Splash = 0)
    : IStateHashable
{
    /// <summary>True when the fields of format v23 have their defaults (an arrow at a fighter).</summary>
    internal bool HasV23Defaults => TargetTile == -1 && Splash == 0;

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

/// <summary>
/// A building on fire (format v23, frame K-2; 06_siege_research §6.2 п. 6, «огонь-lite» of v1): it burns from
/// <paramref name="StartTick"/> to <paramref name="UntilTick"/>. Fire is switched off by the data
/// (<c>data/balance/siege.json fire.enabled: false</c>), so nothing burns today and the list stays empty.
/// </summary>
/// <param name="Building">The burning building.</param>
/// <param name="StartTick">Tick it caught fire.</param>
/// <param name="UntilTick">Tick the fire goes out.</param>
public readonly record struct BurningRecord(EntityId Building, long StartTick, long UntilTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt64(StartTick);
        writer.WriteInt64(UntilTick);
    }
}

/// <summary>
/// The militia called to the posts (wave 2b, <see cref="Sim.CallMilitiaCommand"/>, <see cref="Raids.AlarmRules"/>; format v23 with
/// a field that defaults to none, no new version): the villagers <paramref name="Members"/> stand at the defenders' posts from
/// <paramref name="StartTick"/> until the alarm ends or <paramref name="UntilTick"/>. A member that dies or withdraws wounded
/// leaves the list; the call ends once it is empty. <paramref name="Called"/> is how many were called (the dismissal tells how many
/// came back).
/// </summary>
/// <param name="StartTick">Tick of the call.</param>
/// <param name="UntilTick">Tick the call ends by itself (sooner with the alarm's end).</param>
/// <param name="Called">How many villagers were called.</param>
/// <param name="Members">The members still at the posts, by ascending entity index (at least one).</param>
public sealed record MilitiaState(long StartTick, long UntilTick, int Called, IReadOnlyList<EntityId> Members) : IStateHashable
{
    /// <summary>True when <paramref name="entity"/> is a member (binary search over the ascending indices).</summary>
    public bool Contains(EntityId entity)
    {
        int lo = 0;
        int hi = Members.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            EntityId m = Members[mid];
            if (m.Index == entity.Index)
            {
                return m == entity;
            }

            if (m.Index < entity.Index)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return false;
    }

    /// <summary>Writes the ticks, the count called and the members with their count first.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt64(StartTick);
        writer.WriteInt64(UntilTick);
        writer.WriteInt32(Called);
        writer.WriteInt32(Members.Count);
        foreach (EntityId member in Members)
        {
            member.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(MilitiaState? other) =>
        other is not null && StartTick == other.StartTick && UntilTick == other.UntilTick && Called == other.Called && Members.SequenceEqual(other.Members);

    /// <inheritdoc />
    public override int GetHashCode() => (int)StartTick ^ ((int)UntilTick * 31) ^ (Members.Count * 977);

    /// <summary>The first problem of <paramref name="militia"/> at <paramref name="tick"/>, or null.</summary>
    internal static string? Check(MilitiaState militia, long tick)
    {
        if (militia.StartTick < 0 || militia.StartTick > tick || militia.UntilTick <= militia.StartTick || militia.Members.Count == 0
            || militia.Called < militia.Members.Count)
        {
            return $"militia from {militia.StartTick} to {militia.UntilTick} with {militia.Members.Count} of {militia.Called} is inconsistent";
        }

        for (int i = 0; i < militia.Members.Count; i++)
        {
            if (militia.Members[i] == EntityId.None || (i > 0 && militia.Members[i].Index <= militia.Members[i - 1].Index))
            {
                return $"militia member {militia.Members[i]} is invalid or out of order";
            }
        }

        return null;
    }
}

/// <summary>
/// A cauldron of boiling oil over a gate (wave 5b-1, <see cref="Siege.SiegeWorks"/>; a v24 field with a natural default, no new
/// version): fitted to <paramref name="Gate"/>, it pours from <paramref name="ReadyTick"/> on, last at <paramref name="LastPourTick"/>.
/// </summary>
/// <param name="Gate">The gate building.</param>
/// <param name="ReadyTick">Tick the cauldron is ready (the player's is fitted for a while; a camp's is ready at once).</param>
/// <param name="LastPourTick">Tick of its last pour; -1 never.</param>
public readonly record struct CauldronRecord(EntityId Gate, long ReadyTick, long LastPourTick) : IStateHashable
{
    /// <summary>Value of <see cref="LastPourTick"/> before the first pour.</summary>
    public const long NeverPoured = -1;

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Gate.WriteState(writer);
        writer.WriteInt64(ReadyTick);
        writer.WriteInt64(LastPourTick);
    }
}

/// <summary>
/// A siege engine on order at a building of the player (wave 5b-1, <see cref="Siege.SiegeWorks"/>, a v24 field with a natural
/// default): <paramref name="Unit"/> stands next to <paramref name="Building"/> at <paramref name="ReadyTick"/>.
/// </summary>
/// <param name="Building">The building that builds it (the barracks).</param>
/// <param name="Unit">The engine's unit.</param>
/// <param name="ReadyTick">Tick it is ready.</param>
public readonly record struct EngineOrder(EntityId Building, DefId Unit, long ReadyTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(Unit.Value);
        writer.WriteInt64(ReadyTick);
    }
}

/// <summary>Saved form of the <see cref="CombatState"/> (format v10; the squads since v14, as entities since v25; the burning buildings since v23).</summary>
/// <param name="Alarm">The alarm.</param>
/// <param name="Projectiles">Projectiles in flight, in number order.</param>
/// <param name="NextProjectileId">Number of the next projectile.</param>
/// <param name="Squads">The squads of every faction by ascending id (iteration 2, Б7, format v25; the player's by number before).</param>
/// <param name="Burning">The burning buildings in entity order (format v23, frame K-2; empty today and before).</param>
/// <param name="Militia">The militia at the posts (wave 2b, a v23 field defaulting to none); null when none is called.</param>
/// <param name="Cauldrons">The gates' cauldrons by ascending gate index (wave 5b-1, a v24 field defaulting to none).</param>
/// <param name="Engines">The engines on order by ascending building index (wave 5b-1, a v24 field defaulting to none).</param>
/// <param name="NextSquadId">Id the next squad gets (format v25).</param>
public sealed record CombatSnapshot(AlarmState Alarm, IReadOnlyList<Projectile> Projectiles, int NextProjectileId, IReadOnlyList<SquadRecord>? Squads = null,
    IReadOnlyList<BurningRecord>? Burning = null, MilitiaState? Militia = null, IReadOnlyList<CauldronRecord>? Cauldrons = null,
    IReadOnlyList<EngineOrder>? Engines = null, int NextSquadId = CombatState.FirstSquadId)
{
    /// <summary>The cauldrons, never null.</summary>
    internal IReadOnlyList<CauldronRecord> CauldronList => Cauldrons ?? [];

    /// <summary>The engines on order, never null.</summary>
    internal IReadOnlyList<EngineOrder> EngineList => Engines ?? [];

    /// <summary>The squads, never null.</summary>
    internal IReadOnlyList<SquadRecord> SquadList => Squads ?? [];

    /// <summary>The burning buildings, never null.</summary>
    internal IReadOnlyList<BurningRecord> BurningList => Burning ?? [];

    /// <inheritdoc />
    public bool Equals(CombatSnapshot? other) =>
        other is not null && Alarm == other.Alarm && NextProjectileId == other.NextProjectileId && Projectiles.SequenceEqual(other.Projectiles)
        && SquadList.SequenceEqual(other.SquadList) && NextSquadId == other.NextSquadId && BurningList.SequenceEqual(other.BurningList) && Equals(Militia, other.Militia)
        && CauldronList.SequenceEqual(other.CauldronList) && EngineList.SequenceEqual(other.EngineList);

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

    /// <summary>Id of the first squad (format v25).</summary>
    public const int FirstSquadId = 1;

    internal readonly List<Projectile> ProjectilesList = [];

    internal readonly List<SquadRecord> SquadsList = [];

    /// <summary>
    /// Why each squad (by id) last broke, for the view and the theatre's ledger (iteration 2, Б8): derived, not saved and not hashed, so
    /// a load forgets it.
    /// </summary>
    internal readonly Dictionary<int, string> RoutCauses = [];

    private readonly Dictionary<EntityId, int> _squadOf = [];

    private bool _squadIndexDirty = true;

    internal readonly List<BurningRecord> BurningList = [];

    internal readonly List<CauldronRecord> CauldronsList = [];

    internal readonly List<EngineOrder> EnginesList = [];

    /// <summary>Opens the squads' part of the <c>combat</c> hash (iteration 2, Б7, format v25; no other marker).</summary>
    private const int SquadsHashMarker = -25;

    /// <summary>Opens the v23 part of the <c>combat</c> hash (never a squad count).</summary>
    private const int V23HashMarker = -23;

    /// <summary>Opens the militia's part of the <c>combat</c> hash (wave 2b; neither a squad count nor the v23 marker).</summary>
    private const int MilitiaHashMarker = -232;

    /// <summary>Opens the siege works' part of the <c>combat</c> hash (wave 5b-1; no squad count and no other marker).</summary>
    private const int SiegeWorksHashMarker = -251;

    /// <summary>Opens the battle theatres' part of the <c>combat</c> hash (iteration 2, Б21; no squad count and no other marker).</summary>
    private const int BattleHashMarker = -380;

    /// <summary>The state of a new game and of every save from before format v10: alarm off, nothing in flight.</summary>
    public static CombatSnapshot Empty { get; } = new(AlarmState.Off, [], FirstProjectileId);

    /// <summary>The alarm.</summary>
    public AlarmState Alarm { get; internal set; } = AlarmState.Off;

    /// <summary>Projectiles in flight, in number order.</summary>
    public IReadOnlyList<Projectile> Projectiles => ProjectilesList;

    /// <summary>Number the next projectile gets.</summary>
    public int NextProjectileId { get; internal set; } = FirstProjectileId;

    /// <summary>The squads of every faction, by ascending id (<see cref="Combat.Squads"/>, iteration 2, Б7).</summary>
    public IReadOnlyList<SquadRecord> Squads => SquadsList;

    /// <summary>Id the next squad gets.</summary>
    public int NextSquadId { get; internal set; } = FirstSquadId;

    /// <summary>The index in <see cref="Squads"/> of the squad <paramref name="entity"/> is in, or -1 (an index over the list, rebuilt after a change).</summary>
    public int SquadIndexOf(EntityId entity)
    {
        if (_squadIndexDirty)
        {
            _squadOf.Clear();
            for (int i = 0; i < SquadsList.Count; i++)
            {
                foreach (EntityId member in SquadsList[i].Members)
                {
                    _squadOf[member] = i;
                }
            }

            _squadIndexDirty = false;
        }

        return _squadOf.TryGetValue(entity, out int index) ? index : -1;
    }

    /// <summary>Tells the state that <see cref="SquadsList"/> changed (membership or order): the index is rebuilt at the next lookup.</summary>
    internal void TouchSquads() => _squadIndexDirty = true;

    /// <summary>The burning buildings in entity order (format v23, frame K-2; fire is switched off by the data, so none burns today).</summary>
    public IReadOnlyList<BurningRecord> Burning => BurningList;

    /// <summary>The militia at the posts (wave 2b, <see cref="Raids.AlarmRules"/>); null when none is called.</summary>
    public MilitiaState? Militia { get; internal set; }

    /// <summary>The gates' cauldrons of boiling oil by ascending gate index (wave 5b-1, <see cref="Siege.SiegeWorks"/>).</summary>
    public IReadOnlyList<CauldronRecord> Cauldrons => CauldronsList;

    /// <summary>The siege engines on order by ascending building index (wave 5b-1, <see cref="Siege.SiegeWorks"/>).</summary>
    public IReadOnlyList<EngineOrder> EngineOrders => EnginesList;

    /// <summary>
    /// The battle theatres (iteration 2, Б21, <see cref="Battle.BattleRules"/>). Not in <see cref="CombatSnapshot"/>: saved as their own
    /// block (<see cref="Battle.BattleTheatreState.Write"/>, <see cref="Battle.BattleTheatreState.Read"/>).
    /// </summary>
    public Battle.BattleTheatreState Battles { get; } = new();

    /// <summary>Snapshot for saving.</summary>
    public CombatSnapshot CaptureState() => new(Alarm, ProjectilesList.ToArray(), NextProjectileId, SquadsList.ToArray(), BurningList.ToArray(), Militia,
        CauldronsList.Count == 0 ? null : CauldronsList.ToArray(), EnginesList.Count == 0 ? null : EnginesList.ToArray(), NextSquadId);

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
        NextSquadId = state.NextSquadId;
        RoutCauses.Clear();
        TouchSquads();
        BurningList.Clear();
        BurningList.AddRange(state.BurningList);
        Militia = state.Militia;
        CauldronsList.Clear();
        CauldronsList.AddRange(state.CauldronList);
        EnginesList.Clear();
        EnginesList.AddRange(state.EngineList);
    }

    /// <summary>
    /// Writes the alarm, the next projectile number, the number of projectiles, then each; then, only once a squad was formed
    /// (format v25: a squad or a next id above the first), the marker -25, the next id, the number of squads and each: a game that
    /// never had a fighter in a line hashes as before; then, only when a
    /// building burns or a projectile flies at a tile (format v23, frame K-2), the marker -23, each projectile's target tile and
    /// splash and the burning buildings with their count first; then, only while a militia is called (wave 2b), the marker -232
    /// and the militia. A game that never calls one hashes as before. Then, only while a gate has a cauldron or an engine is on
    /// order (wave 5b-1), the marker -251, the cauldrons and the orders, each with its count first. Then, once a battle theatre was opened
    /// (iteration 2, Б21), the marker -380 and the theatres.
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

        if (SquadsList.Count > 0 || NextSquadId != FirstSquadId)
        {
            writer.WriteInt32(SquadsHashMarker);
            writer.WriteInt32(NextSquadId);
            writer.WriteInt32(SquadsList.Count);
            foreach (SquadRecord squad in SquadsList)
            {
                squad.WriteState(writer);
            }
        }

        if (BurningList.Count > 0 || !ProjectilesList.TrueForAll(p => p.HasV23Defaults))
        {
            writer.WriteInt32(V23HashMarker);
            foreach (Projectile projectile in ProjectilesList)
            {
                writer.WriteInt32(projectile.TargetTile);
                writer.WriteInt32(projectile.Splash);
            }

            writer.WriteInt32(BurningList.Count);
            foreach (BurningRecord burning in BurningList)
            {
                burning.WriteState(writer);
            }
        }

        if (Militia is not null)
        {
            writer.WriteInt32(MilitiaHashMarker);
            Militia.WriteState(writer);
        }

        if (CauldronsList.Count > 0 || EnginesList.Count > 0)
        {
            writer.WriteInt32(SiegeWorksHashMarker);
            writer.WriteInt32(CauldronsList.Count);
            foreach (CauldronRecord cauldron in CauldronsList)
            {
                cauldron.WriteState(writer);
            }

            writer.WriteInt32(EnginesList.Count);
            foreach (EngineOrder order in EnginesList)
            {
                order.WriteState(writer);
            }
        }

        // Iteration 2 (Б21): the battle theatres with their ledgers, only once one was opened; a game without one hashes as before.
        if (!Battles.IsDefault)
        {
            writer.WriteInt32(BattleHashMarker);
            Battles.WriteState(writer);
        }
    }

    /// <summary>
    /// Checks <paramref name="state"/> at <paramref name="tick"/>: a known alarm reason (none exactly when off), projectiles in
    /// number order below the next number, at most <paramref name="maxProjectiles"/>, all hitting after the tick; squads
    /// as <see cref="Combat.Squads.Check"/> wants them (at most <paramref name="maxSquadUnits"/> fighters each, ids below the next).
    /// The first problem, or null.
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
            if (p.Id <= previous || p.Id >= state.NextProjectileId || p.ImpactTick <= tick || p.DamageMin < 0 || p.DamageMax < p.DamageMin || p.FromTile < 0
                || p.TargetTile < -1 || p.Splash < 0 || (p.TargetTile == -1 && p.Splash != 0))
            {
                return $"projectile {p} is invalid or out of order";
            }

            previous = p.Id;
        }

        EntityId last = EntityId.None;
        foreach (BurningRecord b in state.BurningList)
        {
            if (b.Building == EntityId.None || (last != EntityId.None && b.Building.Index <= last.Index) || b.StartTick < 0 || b.UntilTick <= b.StartTick)
            {
                return $"burning building {b} is invalid or out of order";
            }

            last = b.Building;
        }

        if (state.Militia is not null && MilitiaState.Check(state.Militia, tick) is { } militia)
        {
            return militia;
        }

        EntityId gate = EntityId.None;
        foreach (CauldronRecord c in state.CauldronList)
        {
            if (c.Gate == EntityId.None || (gate != EntityId.None && c.Gate.Index <= gate.Index) || c.ReadyTick < 0
                || c.LastPourTick < CauldronRecord.NeverPoured || c.LastPourTick > tick || (c.LastPourTick != CauldronRecord.NeverPoured && c.LastPourTick < c.ReadyTick))
            {
                return $"cauldron {c} is invalid or out of order";
            }

            gate = c.Gate;
        }

        EntityId building = EntityId.None;
        foreach (EngineOrder o in state.EngineList)
        {
            if (o.Building == EntityId.None || (building != EntityId.None && o.Building.Index <= building.Index) || !o.Unit.IsValid || o.ReadyTick < 0)
            {
                return $"engine order {o} is invalid or out of order";
            }

            building = o.Building;
        }

        return Combat.Squads.Check(state.SquadList, state.NextSquadId, tick, maxSquadUnits, int.MaxValue);
    }
}
