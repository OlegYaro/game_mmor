using Core.Entities;

namespace Core.Combat;

/// <summary>What a <see cref="CombatEvent"/> reports (ADR 0014 г). Presentation only; append only.</summary>
public enum CombatEventKind : byte
{
    /// <summary>A resident was killed (<see cref="CombatEvent.Name"/>; <see cref="CombatEvent.Other"/> the killer).</summary>
    ResidentKilled = 0,

    /// <summary>An enemy fighter was killed.</summary>
    EnemyKilled = 1,

    /// <summary>The hero went down.</summary>
    HeroDowned = 2,

    /// <summary>The hero rose again at the settlement center.</summary>
    HeroRevived = 3,

    /// <summary>A gate was broken.</summary>
    GateBroken = 4,

    /// <summary>A broken gate is whole again.</summary>
    GateRestored = 5,

    /// <summary>An assault ladder went up.</summary>
    LadderPlaced = 6,

    /// <summary>A defender pushed a ladder off.</summary>
    LadderPushed = 7,

    /// <summary>A raider took a stack (<see cref="CombatEvent.Name"/>: the item).</summary>
    LootTaken = 8,

    /// <summary>An order skipped one fighter (<see cref="CombatEvent.Subject"/>, <see cref="CombatEvent.Reason"/>).</summary>
    OrderSkipped = 9,

    /// <summary>The alarm went on or off.</summary>
    AlarmChanged = 10,

    /// <summary>
    /// A command did nothing (<see cref="CombatEvent.Name"/>: the command kind, <see cref="CombatEvent.Reason"/>: why,
    /// e.g. <see cref="CombatEvent.NotImplementedYet"/> while the slice that carries it out is not in the build).
    /// </summary>
    CommandRejected = 11,

    /// <summary>
    /// "Everyone to the defence" went on or off (24.10.2026, <see cref="Sim.CallToArmsCommand"/>; <see cref="CombatEvent.Name"/>
    /// <c>on</c> or <c>off</c>, <see cref="CombatEvent.Reason"/> <c>manual</c>, or <c>alarm_off</c> when the alarm's end
    /// turned it off).
    /// </summary>
    CallToArmsChanged = 12,
}

/// <summary>
/// A combat event for the game's messages (ADR 0014 г; <see cref="Sim.GameWorld.CombatEvents"/>). Presentation only: not
/// saved, not hashed, the latest 64 kept. Fields a kind does not use are <see cref="EntityId.None"/>, empty or -1.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Subject">The entity it is about.</param>
/// <param name="Other">The other entity (the killer, the gate's attacker).</param>
/// <param name="Name">A name (resident, item, command kind).</param>
/// <param name="Reason">Why (skipped orders, rejected commands), snake_case.</param>
/// <param name="X">Tile column, or -1.</param>
/// <param name="Y">Tile row, or -1.</param>
public sealed record CombatEvent(
    long Sequence,
    long Tick,
    CombatEventKind Kind,
    EntityId Subject,
    EntityId Other,
    string Name,
    string Reason,
    int X,
    int Y)
{
    /// <summary><see cref="Reason"/> of a command whose slice of M4 is not in this build yet.</summary>
    public const string NotImplementedYet = "not_implemented_yet";
}
