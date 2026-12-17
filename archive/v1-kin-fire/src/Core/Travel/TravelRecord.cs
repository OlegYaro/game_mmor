using Core.Determinism;
using Core.Entities;

namespace Core.Travel;

/// <summary>
/// The player's travelling party (M5 slice C5, FR-WORLD-16, format v21; <see cref="TravelRules"/>): the hero and its companions
/// on their way across the world map. It lives in the factions' table next to the other parties
/// (<see cref="Factions.FactionTable.Travel"/>), at most one at a time. While it exists its members are off the map: they keep
/// the position they left from, take no work and no orders and cannot be hurt; at <see cref="ArriveTick"/> they stand at the
/// target. Immutable.
/// </summary>
/// <param name="StartTick">Tick the party set out.</param>
/// <param name="ArriveTick">Tick it arrives (after <paramref name="StartTick"/>).</param>
/// <param name="StartTile">Tile index the hero left from.</param>
/// <param name="TargetTile">Tile index the party goes to: the explored point the player picked, moved to the nearest tile the hero can reach.</param>
/// <param name="Members">The hero first, then the companions in the order of the command.</param>
/// <param name="Route">
/// Tile indices of the route over the coarse cell graph: <paramref name="StartTile"/>, one tile per cell in between,
/// <paramref name="TargetTile"/>. An interrupted or cancelled travel stops at the point of the route the party has reached by
/// then (its share of the route's length is the share of the travel time gone).
/// </param>
public sealed record TravelRecord(
    long StartTick,
    long ArriveTick,
    int StartTile,
    int TargetTile,
    IReadOnlyList<EntityId> Members,
    IReadOnlyList<int> Route) : IStateHashable
{
    /// <summary>The hero (the first member).</summary>
    public EntityId Hero => Members[0];

    /// <summary>Writes the ticks, the tiles, the members (count first) and the route (count first).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt64(StartTick);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt32(StartTile);
        writer.WriteInt32(TargetTile);
        writer.WriteInt32(Members.Count);
        foreach (EntityId member in Members)
        {
            member.WriteState(writer);
        }

        writer.WriteInt32(Route.Count);
        foreach (int tile in Route)
        {
            writer.WriteInt32(tile);
        }
    }

    /// <inheritdoc />
    public bool Equals(TravelRecord? other) =>
        other is not null && StartTick == other.StartTick && ArriveTick == other.ArriveTick && StartTile == other.StartTile
        && TargetTile == other.TargetTile && Members.SequenceEqual(other.Members) && Route.SequenceEqual(other.Route);

    /// <inheritdoc />
    public override int GetHashCode() => (((StartTile * 31) + TargetTile) * 31) + Members.Count;
}
