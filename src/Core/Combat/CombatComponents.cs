using Core.Content;
using Core.Determinism;
using Core.Entities;

namespace Core.Combat;

/// <summary>Flags of a <see cref="Combatant"/> (bits; save names in <see cref="CombatNames.CombatantFlags"/> by bit). Append only.</summary>
[Flags]
public enum CombatantConditions : byte
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>On an assault ladder: does not strike, Defense lowered.</summary>
    Climbing = 1,

    /// <summary>Down (the hero, FR-HERO-09): rises later at the settlement center.</summary>
    Downed = 2,

    /// <summary>In a shelter during the alarm: off the map.</summary>
    Sheltered = 4,

    /// <summary>Running from an enemy.</summary>
    Fleeing = 8,
}

/// <summary>Kind of a <see cref="CombatOrder"/>. Append only.</summary>
public enum CombatOrderKind : byte
{
    /// <summary>Walk to <see cref="CombatOrder.Tile"/>, then hold there.</summary>
    Move = 0,

    /// <summary>Attack <see cref="CombatOrder.Target"/>.</summary>
    Attack = 1,

    /// <summary>Stand and fight whoever comes.</summary>
    Hold = 2,

    /// <summary>Follow the hero.</summary>
    Follow = 3,

    /// <summary>An AI party's objective (gate, ladder, center, storage).</summary>
    Objective = 4,

    /// <summary>An AI party's retreat to its entry tile.</summary>
    Retreat = 5,

    /// <summary>
    /// Wave 5b-1: the player's assault ladder against the enemy wall tile <see cref="CombatOrder.Tile"/>: walk to its foot, set the
    /// ladder up there (a fighter whose unit places ladders), climb it once it stands (<see cref="Siege.LadderOrders"/>).
    /// </summary>
    Ladder = 6,

    /// <summary>
    /// Wave 5b-2 (07_critic_siege С13, no fire): raze the hut <see cref="CombatOrder.Target"/> of an enemy camp — walk to the free
    /// tile next to it in <see cref="CombatOrder.Tile"/> and work there <see cref="Content.CampaignBalanceDef.RazeTicks"/>, fighting only
    /// what comes within reach; the time next to it runs from <see cref="CombatOrder.IssuedTick"/> (<see cref="Raids.RazeRules"/>).
    /// </summary>
    Raze = 7,
}

/// <summary>Stance of a fighter (<c>docs/research/command-mode.md</c>). Append only.</summary>
public enum CombatStance : byte
{
    /// <summary>Fight within the leash of the post, return to it.</summary>
    Defend = 0,

    /// <summary>Stay on the spot and fight whoever comes in reach.</summary>
    Hold = 1,

    /// <summary>Chase targets.</summary>
    Aggressive = 2,
}

/// <summary>Role of a party member. Append only.</summary>
public enum PartyRole : byte
{
    /// <summary>A fighter.</summary>
    Fighter = 0,

    /// <summary>Carries and sets up an assault ladder.</summary>
    LadderCarrier = 1,

    /// <summary>Iteration 2 (Б4): climbs the ladders of its front and goes down inside (it may jump down from the wall).</summary>
    Climber = 2,

    /// <summary>Iteration 2 (Б4): fights at the gate beside the ram, or breaks the gate itself without one.</summary>
    RamEscort = 3,

    /// <summary>Iteration 2 (Б4): a siege engine and its crew (the ram drives itself).</summary>
    Crew = 4,

    /// <summary>Iteration 2 (Б4): a shooter that covers its front from outside, against the defenders on the wall.</summary>
    Cover = 5,

    /// <summary>Iteration 2 (Б4): waits at the entry until a front opens.</summary>
    Reserve = 6,

    /// <summary>Iteration 2 (Б4): goes in through a breach (a broken gate).</summary>
    Breacher = 7,
}

/// <summary>Save names of the combat enums (snake_case, indexed by value or bit, append only).</summary>
public static class CombatNames
{
    /// <summary>Names of the <see cref="Combat.CombatantConditions"/> bits, lowest bit first.</summary>
    public static IReadOnlyList<string> CombatantFlags { get; } = ["climbing", "downed", "sheltered", "fleeing"];

    /// <summary>Names of <see cref="CombatOrderKind"/>.</summary>
    public static IReadOnlyList<string> OrderKinds { get; } = ["move", "attack", "hold", "follow", "objective", "retreat", "ladder", "raze"];

    /// <summary>Names of <see cref="CombatStance"/>.</summary>
    public static IReadOnlyList<string> Stances { get; } = ["defend", "hold", "aggressive"];

    /// <summary>Names of <see cref="PartyRole"/>.</summary>
    public static IReadOnlyList<string> PartyRoles { get; } = ["fighter", "ladder_carrier", "climber", "ram_escort", "crew", "cover", "reserve", "breacher"];

    /// <summary>Names of <see cref="AlarmReason"/>.</summary>
    public static IReadOnlyList<string> AlarmReasons { get; } = ["none", "raid", "manual"];

    /// <summary>Names of <see cref="SquadOrderKind"/> (iteration 2, Б7, format v25).</summary>
    public static IReadOnlyList<string> SquadOrders { get; } = ["none", "attack", "hold", "retreat", "flank", "take_wall"];

    /// <summary>Names of <see cref="SquadType"/> (iteration 2, Б7, format v25).</summary>
    public static IReadOnlyList<string> SquadRoles { get; } = ["melee", "ranged", "militia", "mounted", "engine"];

    /// <summary>Names of <see cref="FormationKind"/> (iteration 2, Б7, format v25).</summary>
    public static IReadOnlyList<string> Formations { get; } = ["blob", "line", "column", "wedge"];

    /// <summary>Names of <see cref="MoraleState"/> (iteration 2, Б8, format v25).</summary>
    public static IReadOnlyList<string> MoraleStates { get; } = ["steady", "wavering", "routing", "rallying"];

    /// <summary>Names of <see cref="Siege.LadderState"/>.</summary>
    public static IReadOnlyList<string> LadderStates { get; } = ["placing", "up"];

    /// <summary>Mask of every known flag bit.</summary>
    public const byte KnownFlags = 0b1111;
}

/// <summary>
/// Anyone who can be hurt (ADR 0014 a): the hero, every resident, every faction fighter. The maximum health is not
/// stored: it is the unit's <see cref="UnitDef.Hp"/>, for the hero <see cref="Heroes.Hero.Health"/> (its maximum from
/// M4 on). Store <see cref="Sim.Simulation.CombatantStoreName"/>.
/// </summary>
/// <param name="Unit">The unit it fights as (<see cref="UnitDef"/>); a resident's follows its profession.</param>
/// <param name="Faction">Its faction (<see cref="Factions.FactionIds"/>; 0 for the player's).</param>
/// <param name="Hp">Current health, 0 to the maximum.</param>
/// <param name="Cooldown">Ticks until it may strike or shoot again.</param>
/// <param name="Target">The enemy it fights, or <see cref="EntityId.None"/>.</param>
/// <param name="NextThinkTick">First tick at which it picks a target again.</param>
/// <param name="LastDamageTick">Tick it last took damage; -1 never (healing starts a while after it).</param>
/// <param name="Flags">Climbing, downed, sheltered, fleeing.</param>
public readonly record struct Combatant(
    DefId Unit,
    byte Faction,
    int Hp,
    int Cooldown,
    EntityId Target,
    long NextThinkTick,
    long LastDamageTick,
    CombatantConditions Flags) : IComponent
{
    /// <summary>Value of <see cref="LastDamageTick"/> before any damage.</summary>
    public const long NeverDamaged = -1;

    /// <summary>A fresh fighter: full health <paramref name="hp"/>, no target, never damaged, no flags.</summary>
    public static Combatant Fresh(DefId unit, byte faction, int hp) =>
        new(unit, faction, hp, 0, EntityId.None, 0, NeverDamaged, CombatantConditions.None);

    /// <summary>Writes every field in declaration order (flags as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Unit.Value);
        writer.WriteByte(Faction);
        writer.WriteInt32(Hp);
        writer.WriteInt32(Cooldown);
        Target.WriteState(writer);
        writer.WriteInt64(NextThinkTick);
        writer.WriteInt64(LastDamageTick);
        writer.WriteByte((byte)Flags);
    }
}

/// <summary>
/// An order of the player or an AI objective (ADR 0014 a); a fighter without one follows its default behaviour
/// (<c>docs/research/command-mode.md</c>). Store <see cref="Sim.Simulation.CombatOrderStoreName"/>.
/// </summary>
/// <param name="Kind">What to do.</param>
/// <param name="Tile">
/// Tile index of the order (move, objective, retreat; the post of hold; for follow the hero's tile the follower's cell was
/// last picked around, 27.10.2026); -1 without one.
/// </param>
/// <param name="Target">Entity of the order (attack, objective), or <see cref="EntityId.None"/>.</param>
/// <param name="Stance">Stance while carrying it out.</param>
/// <param name="IssuedTick">Tick it was given.</param>
/// <param name="ByPlayer">
/// True for an order the player gave in command mode (<c>command_*</c>; 25.10.2026, format v14): a post that lasts until the
/// player releases it (<see cref="Sim.CommandReleaseCommand"/>), also over the alarm's end, which takes only the alarm's own
/// orders away; at a post the fighter does not drill, its skill grows at the post's rate. False for the orders of the alarm,
/// the raids and the player's raid.
/// </param>
public readonly record struct CombatOrder(CombatOrderKind Kind, int Tile, EntityId Target, CombatStance Stance, long IssuedTick, bool ByPlayer = false)
    : IComponent
{
    /// <summary>Writes every field in declaration order (enums and the flag as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Tile);
        Target.WriteState(writer);
        writer.WriteByte((byte)Stance);
        writer.WriteInt64(IssuedTick);
        writer.WriteBool(ByPlayer);
    }
}

/// <summary>
/// A fighter of a party on the map (raid, retaliation, the player's raid; ADR 0014 a). Store
/// <see cref="Sim.Simulation.PartyMemberStoreName"/>.
/// </summary>
/// <param name="Party">The party's number (<see cref="Factions.PartyRecord.Id"/>).</param>
/// <param name="Role">Fighter or ladder carrier.</param>
public readonly record struct PartyMember(int Party, PartyRole Role) : IComponent
{
    /// <summary>Writes the party number and the role (one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Party);
        writer.WriteByte((byte)Role);
    }
}
