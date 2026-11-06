using Core.Determinism;
using Core.Siege.Assault;

namespace Core.Factions;

/// <summary>A front the commander of an assault strikes at and how (iteration 2, Б4).</summary>
/// <param name="Tile">The front's key tile (<see cref="AssaultFront.Tile"/>).</param>
/// <param name="Tactic">How it is taken there.</param>
public readonly record struct AssaultFrontPick(int Tile, AssaultTactic Tactic) : IStateHashable
{
    /// <summary>Writes the tile and the tactic as one byte.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Tile);
        writer.WriteByte((byte)Tactic);
    }
}

/// <summary>
/// What the commander of an assault decided and when (iteration 2, Б4, 03_combat_design §7.1; a v24 field of the party with a natural
/// default): the fronts in the order of their score (the first is the main one), since when they are held (the hysteresis of
/// <c>assault.json minHoldTicks</c>), the last look and what it saw (the losses and the ladders that make a look at once), and how often the
/// main front or its tactic changed. The roles of the fighters are their <see cref="Combat.PartyMember.Role"/>; nothing else is kept.
/// </summary>
/// <param name="Fronts">The fronts struck at, best first (1 to <c>assault.json maxFronts</c>).</param>
/// <param name="SinceTick">Tick the main front and tactic were taken.</param>
/// <param name="ReviewTick">Tick of the last look.</param>
/// <param name="ReviewCount">The party's fighters on the map at the last look.</param>
/// <param name="Ladders">The party's ladders at the last look.</param>
/// <param name="Switches">Times the main front or its tactic changed after the first look.</param>
public sealed record AssaultRecord(IReadOnlyList<AssaultFrontPick> Fronts, long SinceTick, long ReviewTick, int ReviewCount, int Ladders, int Switches)
    : IStateHashable
{
    /// <summary>The main front.</summary>
    public AssaultFrontPick Main => Fronts.Count > 0 ? Fronts[0] : new AssaultFrontPick(-1, AssaultTactic.None);

    /// <summary>Writes the fronts with their count first, then the ticks and counts in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Fronts.Count);
        foreach (AssaultFrontPick front in Fronts)
        {
            front.WriteState(writer);
        }

        writer.WriteInt64(SinceTick);
        writer.WriteInt64(ReviewTick);
        writer.WriteInt32(ReviewCount);
        writer.WriteInt32(Ladders);
        writer.WriteInt32(Switches);
    }

    /// <inheritdoc />
    public bool Equals(AssaultRecord? other) =>
        other is not null && Fronts.SequenceEqual(other.Fronts) && SinceTick == other.SinceTick && ReviewTick == other.ReviewTick
        && ReviewCount == other.ReviewCount && Ladders == other.Ladders && Switches == other.Switches;

    /// <inheritdoc />
    public override int GetHashCode() => (int)((((SinceTick * 31) + ReviewTick) * 31) + Fronts.Count);
}

/// <summary>The commander's part of the <c>factions</c> hash (iteration 2, Б4, format v24 without a bump).</summary>
internal static class FactionTableAssault
{
    /// <summary>Opens the parties' <see cref="PartyRecord.Assault"/> in the <c>factions</c> hash (never a list count), only while one has it.</summary>
    public const int HashMarker = -382;
}
