using Core.Combat;
using Core.Content;
using Core.Entities;

namespace Core.Battle;

/// <summary>How a battle ended (iteration 2, Б21, 03_combat_design §17.4). Saved with the theatre; append only.</summary>
public enum BattleOutcome : byte
{
    /// <summary>The defenders held: the attackers are dead or gone without taking the place.</summary>
    Held = 0,

    /// <summary>The attackers took the place (plundered, burned or subjugated a camp; broke into the city).</summary>
    Taken = 1,

    /// <summary>The attackers withdrew by their commander's choice (or the player's «Отступить»).</summary>
    AttackersWithdrew = 2,

    /// <summary>The attackers broke and fled.</summary>
    AttackersRouted = 3,

    /// <summary>The defenders broke and fled.</summary>
    DefendersRouted = 4,

    /// <summary>The time ran out (<c>raids.json maxSiegeTicks</c>, the campaign's supplies).</summary>
    TimeOut = 5,
}

/// <summary>A side of a battle.</summary>
public enum BattleSide : byte
{
    /// <summary>The attackers.</summary>
    Attacker = 0,

    /// <summary>The defenders.</summary>
    Defender = 1,
}

/// <summary>What became of a siege engine in a battle.</summary>
public enum EngineFateKind : byte
{
    /// <summary>Destroyed.</summary>
    Lost = 0,

    /// <summary>Taken by the other side (a trophy, 03_combat_design §11.5).</summary>
    Captured = 1,

    /// <summary>Whole and still its side's.</summary>
    Intact = 2,
}

/// <summary>One who fell in a battle (death is final, [GDD]).</summary>
/// <param name="Entity">The fallen entity (no longer alive).</param>
/// <param name="Unit">Its unit (<see cref="UnitDef"/>).</param>
/// <param name="Side">Its side.</param>
/// <param name="Name">The resident's name, or empty for a nameless fighter.</param>
/// <param name="Cause">What killed it.</param>
public sealed record Casualty(EntityId Entity, DefId Unit, BattleSide Side, string Name, HitKind Cause);

/// <summary>A captive taken in a battle (wave 6 rules, both ways).</summary>
/// <param name="Captive">The captive.</param>
/// <param name="FromFaction">The faction it belonged to.</param>
/// <param name="ToFaction">The faction that holds it now.</param>
public sealed record CaptiveMove(EntityId Captive, int FromFaction, int ToFaction);

/// <summary>A stack that changed hands (loot carried off, a dropped stack given back); gold is the currency item.</summary>
/// <param name="From">Where it was taken from (a storage, a fallen thief), or <see cref="EntityId.None"/> for the treasury.</param>
/// <param name="To">Who or where it went (a raider, a storage), or <see cref="EntityId.None"/> for the treasury.</param>
/// <param name="Item">The item (<see cref="ItemDef"/>).</param>
/// <param name="Count">How many.</param>
public sealed record StackMove(EntityId From, EntityId To, DefId Item, int Count);

/// <summary>The damage a building took in a battle.</summary>
/// <param name="Building">The building (a gate, a wall, a tower, a camp's hut).</param>
/// <param name="HpBefore">Its health when the battle opened.</param>
/// <param name="HpAfter">Its health when the battle closed.</param>
/// <param name="Destroyed">True when it was destroyed.</param>
/// <param name="Breach">True when a wall or tower was broken through (it closes by itself after <c>siege.json gateRestoreTicks</c> without damage).</param>
public sealed record BuildingDamage(EntityId Building, int HpBefore, int HpAfter, bool Destroyed, bool Breach);

/// <summary>What became of one siege engine.</summary>
/// <param name="Engine">The engine.</param>
/// <param name="Unit">Its unit (<see cref="UnitDef"/>).</param>
/// <param name="Side">The side it belonged to at the start.</param>
/// <param name="Fate">Lost, captured or intact.</param>
public sealed record EngineFate(EntityId Engine, DefId Unit, BattleSide Side, EngineFateKind Fate);

/// <summary>Items used up in a battle through the city's port (arrows, stones, the cauldron's wood, ladders' wood).</summary>
/// <param name="Item">The item (<see cref="ItemDef"/>).</param>
/// <param name="Count">How many.</param>
public sealed record ItemSpend(DefId Item, int Count);

/// <summary>A change of the player's relation with a faction that the result makes.</summary>
/// <param name="Faction">The faction.</param>
/// <param name="Delta">The change.</param>
/// <param name="Reason">The relation reason (<see cref="RelationModifierDef"/> id).</param>
public sealed record RelationDelta(int Faction, int Delta, string Reason);

/// <summary>
/// The result of a battle (iteration 2, Б21, contract of step 3a-0, 03_combat_design §17.4, ADR 0038): built from the theatre's
/// ledger when it closes. Everything in it already happened in the world at the moment it happened (the port changes the world at
/// once); the result is the record of it for the result card, the chronicle and <c>BattleOutcomeRules.Apply</c>, which alone writes
/// <see cref="Fame"/>, <see cref="Relations"/>, <see cref="Might"/> and <see cref="Adapt"/>. Lists are in tick, then entity order.
/// </summary>
/// <param name="Id">The theatre's id (<see cref="BattleSetup.Id"/>).</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="EndTick">Tick it closed.</param>
/// <param name="Fallen">Who fell, by name where they had one.</param>
/// <param name="Wounded">Survivors below <c>battle.json woundedHpPermille</c> of their health (they heal as before).</param>
/// <param name="Captives">Captives taken, both ways.</param>
/// <param name="Loot">Loads and gold that changed hands.</param>
/// <param name="Damage">Buildings damaged, destroyed or breached.</param>
/// <param name="Engines">What became of the siege engines.</param>
/// <param name="Spent">Items used up through the port.</param>
/// <param name="Fame">The fame the chief gains (or loses).</param>
/// <param name="Relations">The changes of relations.</param>
/// <param name="Might">The might the enemy camp gains (never for a lost raid of its own).</param>
/// <param name="Adapt">The change of the faction's raid adaptation, in thousandths.</param>
/// <param name="RoutCauses">The main morale causes of the routed squads (at most <c>battle.json routCausesShown</c> each), as text keys.</param>
public sealed record BattleResult(
    int Id,
    BattleOutcome Outcome,
    long EndTick,
    IReadOnlyList<Casualty> Fallen,
    IReadOnlyList<EntityId> Wounded,
    IReadOnlyList<CaptiveMove> Captives,
    IReadOnlyList<StackMove> Loot,
    IReadOnlyList<BuildingDamage> Damage,
    IReadOnlyList<EngineFate> Engines,
    IReadOnlyList<ItemSpend> Spent,
    int Fame,
    IReadOnlyList<RelationDelta> Relations,
    int Might,
    int Adapt,
    IReadOnlyList<string> RoutCauses)
{
    /// <summary>
    /// Step 4, wave 4.17 (A3-29, <c>Army.WoundedRules</c>): the fighters of the player carried off the field wounded — they left it like the fallen,
    /// but are not among <see cref="Fallen"/> and rise again in a few days.
    /// </summary>
    public IReadOnlyList<Casualty> Carried { get; init; } = [];

    /// <summary>True when the attackers won the place (<see cref="BattleOutcome.Taken"/> or the defenders fled).</summary>
    public bool AttackersWon => Outcome is BattleOutcome.Taken or BattleOutcome.DefendersRouted;
}
