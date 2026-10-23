using Core.Determinism;
using Core.Entities;

namespace Core.Siege;

/// <summary>State of an assault ladder. Append only (save names in <see cref="Combat.CombatNames.LadderStates"/>).</summary>
public enum LadderState : byte
{
    /// <summary>Being set up against the wall.</summary>
    Placing = 0,

    /// <summary>Standing: the foot tile is a ramp onto the wall.</summary>
    Up = 1,
}

/// <summary>
/// Health of a building that can be broken (ADR 0014 a): gates and a camp's hall, whose level has a
/// <see cref="Content.DefenseDef.Hp"/>. The maximum is the level's. Store <see cref="Sim.Simulation.DurabilityStoreName"/>.
/// </summary>
/// <param name="Hp">Current health; 0 is a breach (gate) or a fallen hall.</param>
/// <param name="LastDamageTick">Tick it last took damage; -1 never (a gate is restored a while after it).</param>
public readonly record struct Durability(int Hp, long LastDamageTick) : IComponent
{
    /// <summary>Value of <see cref="LastDamageTick"/> before the first damage.</summary>
    public const long NeverDamaged = -1;

    /// <summary>Writes the health and the last damage tick.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Hp);
        writer.WriteInt64(LastDamageTick);
    }
}

/// <summary>
/// An assault ladder (ADR 0014 a, <c>docs/research/siege-walls.md</c>): an entity with a position on the ground tile at
/// the wall's foot; while it stands, that tile is a ramp onto the wall. Store <see cref="Sim.Simulation.LadderStoreName"/>.
/// </summary>
/// <param name="WallTile">Tile index of the wall it leans on.</param>
/// <param name="FootTile">Tile index of its foot (the ramp).</param>
/// <param name="Hp">Current health.</param>
/// <param name="Party">The party that set it up.</param>
/// <param name="State">Being placed or standing.</param>
/// <param name="StateTicks">Ticks spent in the state (placing, or being pushed off).</param>
public readonly record struct Ladder(int WallTile, int FootTile, int Hp, int Party, LadderState State, int StateTicks) : IComponent
{
    /// <summary>Writes every field in declaration order (the state as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(WallTile);
        writer.WriteInt32(FootTile);
        writer.WriteInt32(Hp);
        writer.WriteInt32(Party);
        writer.WriteByte((byte)State);
        writer.WriteInt32(StateTicks);
    }
}
