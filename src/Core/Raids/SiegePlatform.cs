using Core.Content;
using Core.Determinism;
using Core.Entities;

namespace Core.Raids;

/// <summary>
/// A work of the siege platform (concept rework step 4, wave 4.12, A3-09; <see cref="SiegePlatformRules"/>): an engine of <c>siege.json platform</c> on its
/// site by the field camp — under way while <paramref name="Engine"/> is none, finished once it stands.
/// </summary>
/// <param name="Unit">The engine's unit.</param>
/// <param name="Tile">The site's tile.</param>
/// <param name="Progress">Ticks of work done (the engine stands at its <see cref="PlatformEngineDef.BuildTicks"/>).</param>
/// <param name="Engine">The finished engine; <see cref="EntityId.None"/> while it is built.</param>
/// <param name="Goal">A siege tower's foot tile at the wall it goes for in the storm; -1 before it has one.</param>
/// <param name="Bridges">The ladders a siege tower laid at the wall (they fall with it); empty for the rest.</param>
public sealed record PlatformWork(DefId Unit, int Tile, int Progress, EntityId Engine = default, int Goal = -1, IReadOnlyList<EntityId>? Bridges = null) : IStateHashable
{
    /// <summary>The tower's ladders at the wall, never null.</summary>
    public IReadOnlyList<EntityId> BridgeList => Bridges ?? [];

    /// <summary>True once the engine stands.</summary>
    public bool IsBuilt => Engine != EntityId.None;

    /// <inheritdoc />
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Unit.Value);
        writer.WriteInt32(Tile);
        writer.WriteInt32(Progress);
        Engine.WriteState(writer);
        writer.WriteInt32(Goal);
        writer.WriteInt32(BridgeList.Count);
        foreach (EntityId bridge in BridgeList)
        {
            bridge.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(PlatformWork? other) =>
        other is not null && Unit == other.Unit && Tile == other.Tile && Progress == other.Progress && Engine == other.Engine && Goal == other.Goal
        && BridgeList.SequenceEqual(other.BridgeList);

    /// <inheritdoc />
    public override int GetHashCode() => (((Unit.Value * 31) + Tile) * 31) + Progress;
}

/// <summary>
/// The siege platform of the player's campaign (concept rework step 4, wave 4.12, A3-09; <see cref="SiegePlatformRules"/>): a record on the strategic
/// layer (<see cref="Factions.PartyRecord.Platform"/>), made by the first work ordered and kept while the campaign is out. Immutable: a change replaces the
/// record in the party. Hashed after <see cref="HashMarker"/> and saved only while a party has one (a campaign without a platform hashes and saves as
/// before).
/// </summary>
/// <param name="Works">The works under way and finished, in the order they were ordered.</param>
/// <param name="Ruined">Works an enemy ruined.</param>
public sealed record SiegePlatform(IReadOnlyList<PlatformWork> Works, int Ruined = 0) : IStateHashable
{
    /// <summary>Opens the parties' platforms in the <c>factions</c> hash (never a list count), only while a party has one.</summary>
    public const int HashMarker = -505;

    /// <inheritdoc />
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Works.Count);
        foreach (PlatformWork work in Works)
        {
            work.WriteState(writer);
        }

        writer.WriteInt32(Ruined);
    }

    /// <inheritdoc />
    public bool Equals(SiegePlatform? other) => other is not null && Works.SequenceEqual(other.Works) && Ruined == other.Ruined;

    /// <inheritdoc />
    public override int GetHashCode() => (Works.Count * 31) + Ruined;
}
