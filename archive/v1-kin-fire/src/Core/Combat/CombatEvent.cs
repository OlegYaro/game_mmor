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

    /// <summary>A gate was broken (wave 5b-1: <see cref="CombatEvent.Reason"/> <c>enemy</c> for a gate of another settlement than the player's).</summary>
    GateBroken = 4,

    /// <summary>A broken gate is whole again.</summary>
    GateRestored = 5,

    /// <summary>An assault ladder went up (wave 5b-1: <see cref="CombatEvent.Reason"/> <c>player</c> for the player's own).</summary>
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

    // 12 was "everyone to the defence" went on or off (call_to_arms, cut on 03.12.2026, step 2 wave 2.1); the number stays free.

    /// <summary>
    /// A thief was killed and its loot went back (wave 2, MOT-021; <see cref="CombatEvent.Subject"/> the dead raider,
    /// <see cref="CombatEvent.Name"/> the item, <see cref="CombatEvent.Reason"/> the count kept, as text).
    /// </summary>
    LootReturned = 13,

    /// <summary>
    /// The militia changed (wave 2b, <see cref="Sim.CallMilitiaCommand"/>): <see cref="CombatEvent.Name"/> <c>on</c> (called;
    /// <see cref="CombatEvent.X"/> how many, <see cref="CombatEvent.Y"/> the tick it ends by itself, as hours ahead are the game's
    /// to tell), <c>off</c> (dismissed; <see cref="CombatEvent.Reason"/> <c>player</c>, <c>alarm_off</c>, <c>timer</c> or
    /// <c>none_left</c>; <see cref="CombatEvent.X"/> how many came back, <see cref="CombatEvent.Y"/> how many were called) or
    /// <c>withdrew</c> (<see cref="CombatEvent.Subject"/> the wounded member who left for the shelter).
    /// </summary>
    MilitiaChanged = 14,

    // 15 was "out of arrows" (arrows from boards, cut in step 2, wave 2.2, CUT-18); the number stays free.

    /// <summary>
    /// Wave 4 (ECO-039): a healer treated a wounded fighter this hour: <see cref="CombatEvent.Subject"/> the patient,
    /// <see cref="CombatEvent.Other"/> the healer, <see cref="CombatEvent.Reason"/> the health regained.
    /// </summary>
    Treated = 16,

    /// <summary>
    /// Wave 5b-1: a defender on a wall dropped a stone on a climber (<see cref="CombatEvent.Subject"/> the defender,
    /// <see cref="CombatEvent.Other"/> the climber, <see cref="CombatEvent.X"/>/<see cref="CombatEvent.Y"/> the ladder's foot).
    /// </summary>
    StoneThrown = 17,

    /// <summary>
    /// Wave 5b-1: a gate's cauldron poured boiling oil (<see cref="CombatEvent.Subject"/> the gate, <see cref="CombatEvent.Other"/> the
    /// defender who tipped it, <see cref="CombatEvent.Reason"/> how many it hit, as text, <see cref="CombatEvent.X"/>/<see cref="CombatEvent.Y"/>
    /// the middle tile in front of the gate).
    /// </summary>
    OilPoured = 18,

    /// <summary>
    /// Wave 5b-1: a siege engine of the player stands ready (<see cref="CombatEvent.Subject"/> the engine, <see cref="CombatEvent.Other"/>
    /// the building that built it, <see cref="CombatEvent.Name"/> its unit); <see cref="CombatEvent.Reason"/> <c>cancelled</c> when the
    /// building was gone and the cost came back (no engine then).
    /// </summary>
    EngineBuilt = 19,

    /// <summary>
    /// Wave 5b-1: a siege engine was destroyed (<see cref="CombatEvent.Subject"/> the engine, <see cref="CombatEvent.Other"/> who did it,
    /// <see cref="CombatEvent.Name"/> its unit, <see cref="CombatEvent.Reason"/> <c>player</c> for the player's own, <c>enemy</c> otherwise).
    /// </summary>
    EngineDestroyed = 20,

    /// <summary>
    /// Wave 5b-1: the player fitted a cauldron to a gate (<see cref="CombatEvent.Subject"/> the gate; <see cref="CombatEvent.Name"/>
    /// <c>ordered</c> when the work begins, <c>ready</c> when it can pour).
    /// </summary>
    CauldronFitted = 21,

    /// <summary>
    /// Wave 5b-1: a faction camp sortied against an engine at its gate (<see cref="CombatEvent.Subject"/> the engine,
    /// <see cref="CombatEvent.Reason"/> how many went out, as text, <see cref="CombatEvent.X"/>/<see cref="CombatEvent.Y"/> the engine's tile).
    /// </summary>
    Sortie = 22,

    /// <summary>
    /// Iteration 2 (Б7, contract of step 3a-0): a squad charged (<see cref="CombatEvent.Subject"/> its leader or first member,
    /// <see cref="CombatEvent.Other"/> the squad charged into).
    /// </summary>
    SquadCharged = 23,

    /// <summary>Iteration 2 (Б8): a squad's morale fell to wavering (<see cref="CombatEvent.Subject"/> its leader or first member).</summary>
    SquadWavering = 24,

    /// <summary>Iteration 2 (Б8): a squad broke and flees (<see cref="CombatEvent.Subject"/> its leader or first member, <see cref="CombatEvent.Reason"/> the main cause).</summary>
    SquadRouted = 25,

    /// <summary>Iteration 2 (Б8): a fleeing squad rallied (<see cref="CombatEvent.Subject"/> its leader or first member).</summary>
    SquadRallied = 26,

    /// <summary>Iteration 2 (Б14): a siege engine shot (<see cref="CombatEvent.Subject"/> the engine, <see cref="CombatEvent.X"/>/<see cref="CombatEvent.Y"/> the tile aimed at).</summary>
    EngineFired = 27,

    /// <summary>Iteration 2 (Б14): a wall or a tower was broken through (<see cref="CombatEvent.Subject"/> the building, <see cref="CombatEvent.Other"/> who did it).</summary>
    WallBreached = 28,

    /// <summary>Iteration 2 (Б14): a siege engine was packed for the march (<see cref="CombatEvent.Subject"/> the engine).</summary>
    EnginePacked = 29,

    /// <summary>Iteration 2 (Б14): a siege engine was assembled and can shoot (<see cref="CombatEvent.Subject"/> the engine).</summary>
    EngineAssembled = 30,

    /// <summary>Iteration 2 (Б21, 03_combat_design §17.9): a battle theatre opened (<see cref="CombatEvent.Name"/> its kind, <see cref="CombatEvent.Reason"/> its id, as text).</summary>
    BattleOpened = 31,

    /// <summary>Iteration 2 (Б21): a battle theatre changed its phase (<see cref="CombatEvent.Name"/> the new phase, <see cref="CombatEvent.Reason"/> its id, as text).</summary>
    BattlePhaseChanged = 32,

    /// <summary>Iteration 2 (Б21): a battle theatre closed with its result (<see cref="CombatEvent.Name"/> the outcome, <see cref="CombatEvent.Reason"/> its id, as text).</summary>
    BattleClosed = 33,

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): a fighter of the player fell and was carried off wounded instead of dying (<see cref="CombatEvent.Name"/> its name,
    /// <see cref="CombatEvent.Other"/> who struck it, <see cref="CombatEvent.Reason"/> <c>wagon</c>, <c>infirmary</c> or <c>home</c>).
    /// </summary>
    ResidentWounded = 34,

    /// <summary>
    /// Step 4, wave 4.18 (A3-28): a regiment of the player earned its title (<see cref="CombatEvent.Subject"/> its leader, <see cref="CombatEvent.Name"/>
    /// the title's id, <see cref="CombatEvent.Reason"/> the regiment's number (<see cref="SquadRecord.RegimentId"/>) as text).
    /// </summary>
    RegimentTitled = 35,

    /// <summary>
    /// Step 4, wave 4.18 (A3-28): a regiment of the player broke and lost its banner until its next won battle (<see cref="CombatEvent.Subject"/> its
    /// leader, <see cref="CombatEvent.Name"/> its title's id or empty, <see cref="CombatEvent.Reason"/> the regiment's number as text).
    /// </summary>
    RegimentBannerLost = 36,

    /// <summary>
    /// Step 4, wave 4.18 (A3-28): a fighter of a regiment of the player fell for good (<see cref="CombatEvent.Subject"/> the fighter, <see cref="CombatEvent.Other"/>
    /// who struck it, <see cref="CombatEvent.Name"/> its name, <see cref="CombatEvent.Reason"/> the regiment's number as text).
    /// </summary>
    RegimentFallen = 37,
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
