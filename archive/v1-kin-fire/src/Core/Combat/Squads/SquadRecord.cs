using Core.Determinism;
using Core.Entities;

namespace Core.Combat;

/// <summary>The morale state of a squad (iteration 2, Б8, 03_combat_design §3.4). Append only.</summary>
public enum MoraleState : byte
{
    /// <summary>Stands: morale at or above <see cref="Content.MoraleDef.SteadyMin"/>.</summary>
    Steady = 0,

    /// <summary>Wavers: below <see cref="Content.MoraleDef.SteadyMin"/>; its blows lose Attack, it cannot charge, it still obeys.</summary>
    Wavering = 1,

    /// <summary>Broke: below <see cref="Content.MoraleDef.RoutBelow"/>; flees to its rally point, fights nobody, takes no order.</summary>
    Routing = 2,

    /// <summary>Rallied after a rout: stands again at <see cref="Content.MoraleDef.RallyMorale"/>, breaks again below <see cref="Content.MoraleDef.RoutAgainBelow"/>.</summary>
    Rallying = 3,
}

/// <summary>What a squad fights as (03_combat_design §3.1), from its leader's unit when it forms. Append only.</summary>
public enum SquadType : byte
{
    /// <summary>Fighters of the line (swordsmen, orc warriors, wolves).</summary>
    Melee = 0,

    /// <summary>Shooters.</summary>
    Ranged = 1,

    /// <summary>Villagers called to arms.</summary>
    Militia = 2,

    /// <summary>Riders that charge (<see cref="Content.SquadsDef.ChargeUnits"/>).</summary>
    Mounted = 3,

    /// <summary>A siege engine's crew (none forms today: an engine fights in no line).</summary>
    Engine = 4,
}

/// <summary>
/// The wing of an army a squad of the player stands in (concept rework step 4, wave 4.6, A3-25; <see cref="Wings"/>): set when a battle of the
/// player begins by where the squad stands against the axis from its camp to the target. Saved by name (<see cref="CombatNames.Wings"/>). Append only.
/// </summary>
public enum WingKind : byte
{
    /// <summary>No wing: a squad of the AI, or one of the player's that was not deployed in a battle yet.</summary>
    None = 0,

    /// <summary>The left wing, looking from the camp at the target.</summary>
    Left = 1,

    /// <summary>The center.</summary>
    Center = 2,

    /// <summary>The right wing.</summary>
    Right = 3,

    /// <summary>The reserve, behind the camp.</summary>
    Reserve = 4,

    /// <summary>The engines and their crews.</summary>
    Engines = 5,
}

/// <summary>An order given to a whole squad (iteration 2, Б7, 03_combat_design §3.3). Append only.</summary>
public enum SquadOrderKind : byte
{
    /// <summary>No squad order: each member follows its own order or its default conduct.</summary>
    None = 0,

    /// <summary>Attack the squad <see cref="SquadOrder.TargetSquad"/>: the line walks at it, then each slot takes its pair.</summary>
    Attack = 1,

    /// <summary>Hold the ground around <see cref="SquadOrder.Tile"/> in line; a charge into a holding squad is no charge.</summary>
    Hold = 2,

    /// <summary>Fall back in order to <see cref="SquadOrder.Tile"/> (once −<see cref="Content.SquadsDef.RetreatMoralePenalty"/>); fight back only who catches up.</summary>
    Retreat = 3,

    /// <summary>Go round the squad <see cref="SquadOrder.TargetSquad"/> over <see cref="SquadOrder.Waypoint"/>, then attack it from there.</summary>
    Flank = 4,

    /// <summary>Man the wall or tower <see cref="SquadOrder.TargetBuilding"/> (the posts of <see cref="CommandOrders.Station"/>).</summary>
    TakeWall = 5,
}

/// <summary>A squad's order (iteration 2, Б7, 03_combat_design §3.1 <c>SquadOrder</c>).</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Tile">The tile of a hold or a retreat; -1 for none.</param>
/// <param name="TargetSquad">The squad attacked or gone round; 0 for none.</param>
/// <param name="TargetBuilding">The wall or tower to man; <see cref="EntityId.None"/> for none.</param>
/// <param name="Waypoint">The tile a flank goes over first; -1 for none or once passed.</param>
/// <param name="IssuedTick">Tick it was given (or taken from the queue).</param>
public readonly record struct SquadOrder(SquadOrderKind Kind, int Tile, int TargetSquad, EntityId TargetBuilding, int Waypoint, long IssuedTick) : IStateHashable
{
    /// <summary>No order.</summary>
    public static SquadOrder None { get; } = new(SquadOrderKind.None, -1, 0, EntityId.None, -1, SquadRecord.Never);

    /// <summary>Writes every field in declaration order (the kind as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Tile);
        writer.WriteInt32(TargetSquad);
        TargetBuilding.WriteState(writer);
        writer.WriteInt32(Waypoint);
        writer.WriteInt64(IssuedTick);
    }
}

/// <summary>
/// A squad as an entity of the fight (iteration 2, Б7, 03_combat_design §3.1, ADR 0034; format v25): the fighters of one faction
/// and one party that stand, move, break and rally together. Every fighter that fights in a line (a soldier of the player, a villager
/// called to arms, a raider, a camp's guard; not the hero, not an engine) is in exactly one squad; the squads form themselves by barracks
/// and unit, the player regroups its own with <see cref="Sim.SetSquadCommand"/> and orders them with <see cref="Sim.SquadOrderCommand"/>.
/// Kept in <see cref="CombatState"/> by ascending <paramref name="Id"/>, hash subsystem <c>combat</c>.
/// </summary>
/// <param name="Id">Its number in the game, from 1, never reused.</param>
/// <param name="Faction">Its faction (<see cref="Factions.FactionIds"/>; 0 for the player's).</param>
/// <param name="Party">The party (raid, campaign) it belongs to, or -1 for a settlement's own fighters.</param>
/// <param name="Number">The player's hotkey, 1 to <see cref="Squads.Count"/>; 0 for a squad without one (every squad of the AI).</param>
/// <param name="Role">What it fights as.</param>
/// <param name="Formation">The shape its line takes on the move and when it holds.</param>
/// <param name="Facing">The direction it faces (<see cref="Pathfinding.PassabilityGrid.DirectionX"/>, 0 to 7).</param>
/// <param name="Members">Its fighters in slot order, the first is the leader; never empty in the state.</param>
/// <param name="Order">Its order; <see cref="SquadOrder.None"/> without one.</param>
/// <param name="Morale">Its morale, 0 to <see cref="Content.MoraleDef.Max"/>.</param>
/// <param name="State">Its morale state.</param>
/// <param name="StartCount">Fighters it had at the start: a fallen one costs <see cref="Content.MoraleDef.LossPenalty"/> divided by this.</param>
/// <param name="StateTick">Tick the state was last entered (the squad's forming at the latest).</param>
/// <param name="TurnFacing">The direction it is turning to; equal to <paramref name="Facing"/> when it is not turning.</param>
/// <param name="TurnTick">Tick the turn began; <see cref="Never"/> when it is not turning.</param>
/// <param name="ChargedTick">Tick it was last charged into; <see cref="Never"/> for never.</param>
/// <param name="StruckTick">Tick a member last struck in melee; <see cref="Never"/> for never (a rider's charge needs a run without blows).</param>
/// <param name="ChargeTick">Tick its last charge struck; <see cref="Never"/> for never (the riders striking in that tick charge with it).</param>
/// <param name="Queue">The orders queued behind <paramref name="Order"/> (Shift), first next; at most <see cref="Content.SquadsDef.QueueMax"/>.</param>
public sealed record SquadRecord(
    int Id,
    byte Faction,
    int Party,
    int Number,
    SquadType Role,
    FormationKind Formation,
    byte Facing,
    IReadOnlyList<EntityId> Members,
    SquadOrder Order,
    int Morale,
    MoraleState State,
    int StartCount,
    long StateTick,
    byte TurnFacing,
    long TurnTick,
    long ChargedTick,
    long StruckTick,
    long ChargeTick,
    IReadOnlyList<SquadOrder> Queue) : IStateHashable
{
    /// <summary>Value of a tick that has not happened.</summary>
    public const long Never = -1;

    /// <summary>Marker of the regiment's fields in the state hash (step 4, wave 4.6), written only when one of them is not 0.</summary>
    public const int RegimentHashMarker = -501;

    /// <summary>Step 4, wave 4.6 (A3-25): its wing in the army; <see cref="WingKind.None"/> until a battle of the player deploys it.</summary>
    public WingKind Wing { get; init; }

    /// <summary>Step 4, wave 4.6 (A3-28): its stars, 0 to <see cref="Content.VeteransDef.MaxStars"/> (<see cref="Veterans"/>); only the player's earn them.</summary>
    public int Stars { get; init; }

    /// <summary>Step 4, wave 4.6: the battles it fought (a battle of the player in which a member joined the fight).</summary>
    public int Battles { get; init; }

    /// <summary>Step 4, wave 4.6: the enemies its members killed.</summary>
    public int Kills { get; init; }

    /// <summary>True when every regiment's field is 0 (the hash then leaves them out).</summary>
    public bool IsPlainSquad => Wing == WingKind.None && Stars == 0 && Battles == 0 && Kills == 0;

    /// <summary>Marker of the regiment's title fields in the state hash (step 4, wave 4.18), written only when one of them is set.</summary>
    public const int TitleHashMarker = -507;

    /// <summary>Step 4, wave 4.18 (A3-28): the id of its title (<see cref="Content.RegimentTitlesDef"/>), or null; it keeps the first it earns.</summary>
    public string? Title { get; init; }

    /// <summary>Step 4, wave 4.18: the kills of the units of the hunting title (<see cref="Content.RegimentTitlesDef.Hunt"/>) its members made.</summary>
    public int Hunted { get; init; }

    /// <summary>Step 4, wave 4.18: true from its rout until its next won battle; it starts its fights lower meanwhile (<see cref="Regiments"/>).</summary>
    public bool BannerLost { get; init; }

    /// <summary>
    /// Step 4, wave 4.18: the regiment a detachment was split from (<see cref="RegimentId"/> of that squad), or 0 for a squad that is its own
    /// regiment; the chronicle names the fallen of both by it.
    /// </summary>
    public int Origin { get; init; }

    /// <summary>The number of the regiment the squad is: its <see cref="Origin"/>, or its own id.</summary>
    public int RegimentId => Origin != 0 ? Origin : Id;

    /// <summary>True when a title field of step 4, wave 4.18 is set (the hash then writes them behind <see cref="TitleHashMarker"/>).</summary>
    public bool HasTitleFields => Title is not null || Hunted != 0 || BannerLost || Origin != 0;

    /// <summary>No party: the fighters of a settlement itself.</summary>
    public const int NoParty = -1;

    /// <summary>The leader: the first member.</summary>
    public EntityId Leader => Members[0];

    /// <summary>True while the squad is turning to <see cref="TurnFacing"/>.</summary>
    public bool IsTurning => TurnFacing != Facing;

    /// <summary>True while the squad flees.</summary>
    public bool IsRouting => State == MoraleState.Routing;

    /// <summary>
    /// A squad formed now: no order, nothing queued, not turning, never charged, standing at <paramref name="morale"/> (wavering below
    /// <paramref name="steadyMin"/>) since <paramref name="tick"/>.
    /// </summary>
    public static SquadRecord Formed(int id, byte faction, int party, int number, SquadType role, FormationKind formation, byte facing,
        IReadOnlyList<EntityId> members, int morale, int steadyMin, long tick) =>
        new(id, faction, party, number, role, formation, facing, members, SquadOrder.None, morale,
            morale >= steadyMin ? MoraleState.Steady : MoraleState.Wavering, members.Count, tick, facing, Never, Never, Never, Never, []);

    /// <summary>True when <paramref name="entity"/> is a member.</summary>
    public bool Has(EntityId entity)
    {
        foreach (EntityId member in Members)
        {
            if (member == entity)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public bool Equals(SquadRecord? other) =>
        other is not null && Id == other.Id && Faction == other.Faction && Party == other.Party && Number == other.Number && Role == other.Role
        && Formation == other.Formation && Facing == other.Facing && Members.SequenceEqual(other.Members) && Order == other.Order && Morale == other.Morale
        && State == other.State && StartCount == other.StartCount && StateTick == other.StateTick && TurnFacing == other.TurnFacing
        && TurnTick == other.TurnTick && ChargedTick == other.ChargedTick && StruckTick == other.StruckTick && ChargeTick == other.ChargeTick && Queue.SequenceEqual(other.Queue)
        && Wing == other.Wing && Stars == other.Stars && Battles == other.Battles && Kills == other.Kills
        && string.Equals(Title, other.Title, StringComparison.Ordinal) && Hunted == other.Hunted && BannerLost == other.BannerLost && Origin == other.Origin;

    /// <inheritdoc />
    public override int GetHashCode() => (Id * 31) + Members.Count;

    /// <summary>
    /// Writes every field in declaration order (lists with their count first, enums as one byte); the regiment's fields of step 4 (wing, stars,
    /// battles, kills) follow <see cref="RegimentHashMarker"/> only when one of them is not 0, so a squad without them hashes as before.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        WriteSquad(writer);
        if (!IsPlainSquad)
        {
            writer.WriteInt32(RegimentHashMarker);
            writer.WriteByte((byte)Wing);
            writer.WriteInt32(Stars);
            writer.WriteInt32(Battles);
            writer.WriteInt32(Kills);
        }

        // Step 4, wave 4.18 (A3-28): the title, the hunt, the lost banner and the regiment a detachment came from, only when one is set.
        if (HasTitleFields)
        {
            writer.WriteInt32(TitleHashMarker);
            writer.WriteString(Title ?? string.Empty);
            writer.WriteInt32(Hunted);
            writer.WriteByte(BannerLost ? (byte)1 : (byte)0);
            writer.WriteInt32(Origin);
        }
    }

    private void WriteSquad(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Faction);
        writer.WriteInt32(Party);
        writer.WriteInt32(Number);
        writer.WriteByte((byte)Role);
        writer.WriteByte((byte)Formation);
        writer.WriteByte(Facing);
        writer.WriteInt32(Members.Count);
        foreach (EntityId member in Members)
        {
            member.WriteState(writer);
        }

        Order.WriteState(writer);
        writer.WriteInt32(Morale);
        writer.WriteByte((byte)State);
        writer.WriteInt32(StartCount);
        writer.WriteInt64(StateTick);
        writer.WriteByte(TurnFacing);
        writer.WriteInt64(TurnTick);
        writer.WriteInt64(ChargedTick);
        writer.WriteInt64(StruckTick);
        writer.WriteInt64(ChargeTick);
        writer.WriteInt32(Queue.Count);
        foreach (SquadOrder queued in Queue)
        {
            queued.WriteState(writer);
        }
    }
}
