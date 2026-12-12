using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// One load a raid carried off the player's map (concept rework step 3b, wave 3б.13, A2-18, <see cref="LootRules"/>): one pack slot of one raider that
/// walked off with it. While its raid walks home it is the raid's (<paramref name="Party"/> set, <paramref name="HeldTick"/>
/// <see cref="FactionTable.Never"/>); once the survivors are home it lies at <paramref name="Holder"/> from <paramref name="HeldTick"/> on.
/// </summary>
/// <param name="Holder">The camp or stand it goes to or lies at.</param>
/// <param name="Party">The raid that carries it home; 0 once it lies at its holder.</param>
/// <param name="Item">The good (gold too: the raiders carry the treasury's coins in their packs).</param>
/// <param name="Count">How many of it, above 0.</param>
/// <param name="HeldTick">The tick it came to its holder; <see cref="FactionTable.Never"/> while its raid walks home.</param>
public readonly record struct LootLot(int Holder, int Party, DefId Item, int Count, long HeldTick) : IStateHashable
{
    /// <summary>True while its raid still walks home with it.</summary>
    public bool Carried => Party != 0;

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Holder);
        writer.WriteInt32(Party);
        writer.WriteInt32(Item.Value);
        writer.WriteInt32(Count);
        writer.WriteInt64(HeldTick);
    }
}

/// <summary>A load in the save block (<see cref="LootLot"/>): the good by its id.</summary>
/// <param name="Holder">The camp or stand.</param>
/// <param name="Party">The raid that carries it home, or 0.</param>
/// <param name="Item">The good's id.</param>
/// <param name="Count">How many.</param>
/// <param name="HeldTick">The tick it came to its holder, or -1.</param>
public sealed record LootLotDto(int Holder, int Party, string Item, int Count, long HeldTick);

/// <summary>
/// The loads the raids carried off the player's map and their camps hold (concept rework step 3b, wave 3б.13, A2-18, <see cref="LootRules"/>), in the
/// order they were taken. Part of the <c>factions</c> hash, only while a load is held (<see cref="WriteState"/>), and saved as its own tail block of
/// format v105 (<see cref="Write"/>, <see cref="Read"/>) whose natural default is «nothing held».
/// </summary>
public sealed class LootHeld : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash (the plan named −296, which wave 3б.11 took for the raids' seized residents).</summary>
    public const int HashMarker = -300;

    /// <summary>Most loads kept (far above what the raids of a game carry off at once; a guard of the save).</summary>
    public const int MostLots = 4096;

    private readonly List<LootLot> _lots = [];

    /// <summary>The loads, in the order they were taken.</summary>
    public IReadOnlyList<LootLot> All => _lots;

    /// <summary>True while nothing is held: the state of every game before wave 3б.13.</summary>
    public bool IsDefault => _lots.Count == 0;

    /// <summary>Writes <see cref="HashMarker"/>, the count and every load; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_lots.Count);
        foreach (LootLot lot in _lots)
        {
            lot.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<LootLotDto>? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault ? null : [.. _lots.Select(l => new LootLotDto(l.Holder, l.Party, content.Get(l.Item).Id, l.Count, l.HeldTick))];
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the loot of <paramref name="sim"/>, after its world (the faction table) is restored; null for
    /// none. Refused, with the block left empty, when a load names a settlement not in the table, a raid not below the next raid's number, a good that is
    /// no item, a count not above 0, a tick in the future (or one set while its raid still carries it, or none once it lies), or there are too many.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<LootLotDto>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the loot held in a simulation without a world";
        }

        LootHeld state = world.Factions.LootHeld;
        state._lots.Clear();
        if (dto is null)
        {
            return null;
        }

        if (dto.Count > MostLots)
        {
            return $"loot held: {dto.Count} loads, at most {MostLots}";
        }

        var loaded = new List<LootLot>(dto.Count);
        foreach (LootLotDto l in dto)
        {
            if (l is null || !StrategicSettlements.TryGet(world, l.Holder, out _) || l.Party < 0 || l.Party >= world.Factions.NextPartyId
                || !sim.Content.TryGetId(l.Item ?? string.Empty, out DefId item) || sim.Content.Get(item) is not ItemDef || l.Count <= 0
                || (l.Party != 0 ? l.HeldTick != FactionTable.Never : l.HeldTick < 0 || l.HeldTick > sim.Tick))
            {
                return $"loot held at {l?.Holder}: an unknown settlement, raid or good, a count not above 0 or a tick out of range";
            }

            loaded.Add(new LootLot(l.Holder, l.Party, item, l.Count, l.HeldTick));
        }

        state._lots.AddRange(loaded);
        return null;
    }

    /// <summary>Adds <paramref name="lot"/> at the end.</summary>
    internal void Add(LootLot lot) => _lots.Add(lot);

    /// <summary>Puts <paramref name="lot"/> in place <paramref name="index"/>.</summary>
    internal void Set(int index, LootLot lot) => _lots[index] = lot;

    /// <summary>Drops the load in place <paramref name="index"/>.</summary>
    internal void RemoveAt(int index) => _lots.RemoveAt(index);
}
