using Core.Content;
using Core.Determinism;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// What a settlement of a race that grows by points has gathered (wave 4a, Г6, Б16; 05_progression §4.2, 03_combat_design §8.1):
/// its growth points, its craft points, the technologies of its race's <see cref="RaceDef.TechOrder"/> it has learned, the growth
/// points the might of events gave it today, and the plunder it has already paid half its points for (<see cref="CampGrowth"/>).
/// </summary>
/// <param name="Settlement">The settlement's number.</param>
/// <param name="Growth">Growth points (<see cref="SettlementLevelDef.GrowthPoints"/> are the thresholds of the levels).</param>
/// <param name="Craft">Craft points not yet spent on a technology.</param>
/// <param name="Known">The technologies learned: bit <c>i</c> is entry <c>i</c> of the race's <see cref="RaceDef.TechOrderList"/>.</param>
/// <param name="MightDay">The day <paramref name="MightToday"/> counts for; <see cref="FactionTable.Never"/> before the first might.</param>
/// <param name="MightToday">Growth points the might of events has added on <paramref name="MightDay"/> (at most <see cref="RaceDef.MightGrowthCapPerDay"/>).</param>
/// <param name="PlunderMark">The <see cref="SettlementRecord.StateUntilTick"/> of the last plunder that halved the points; <see cref="FactionTable.Never"/> before one.</param>
public sealed record CampGrowthRecord(int Settlement, int Growth, int Craft, ulong Known, long MightDay, int MightToday, long PlunderMark) : IStateHashable
{
    /// <summary>True when entry <paramref name="index"/> of the race's technology order is learned.</summary>
    public bool KnowsIndex(int index) => index is >= 0 and < CampGrowthState.MaxTechnologies && (Known & (1UL << index)) != 0;

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Growth);
        writer.WriteInt32(Craft);
        writer.WriteUInt64(Known);
        writer.WriteInt64(MightDay);
        writer.WriteInt32(MightToday);
        writer.WriteInt64(PlunderMark);
    }
}

/// <summary>One record of the save block of <see cref="CampGrowthState"/>: the technologies by their ids, in the race's order.</summary>
public sealed record CampGrowthRecordDto(int Settlement, int Growth, int Craft, IReadOnlyList<string> Known, long MightDay, int MightToday, long PlunderMark);

/// <summary>
/// The growth and technologies of the faction settlements (wave 4a, Г6, Б16): one <see cref="CampGrowthRecord"/> per settlement of a race
/// that grows by points, by settlement number, made in the first hourly part of the factions that reaches it (<see cref="CampGrowth"/>).
/// Part of the <c>factions</c> hash after the table's other blocks, only once a record exists (<see cref="WriteState"/>), and saved as its
/// own block (<see cref="Write"/>, <see cref="Read"/>): a tail block of format v25 whose natural default is «nothing gathered yet». A file
/// without it (the fixtures of 3b) gives every settlement, at its first hour, the growth points of the level it already has.
/// </summary>
public sealed class CampGrowthState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -410;

    /// <summary>Most technologies a race's order may hold for a settlement to learn them (the bits of <see cref="CampGrowthRecord.Known"/>).</summary>
    public const int MaxTechnologies = 64;

    private readonly List<CampGrowthRecord> _records = [];

    /// <summary>The records, by settlement.</summary>
    public IReadOnlyList<CampGrowthRecord> Records => _records;

    /// <summary>True while no settlement has a record: the state of every game before wave 4a.</summary>
    public bool IsDefault => _records.Count == 0;

    /// <summary>The record of <paramref name="settlement"/>, or false.</summary>
    public bool TryGet(int settlement, out CampGrowthRecord record)
    {
        int at = IndexOf(settlement);
        record = at >= 0 ? _records[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every record; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_records.Count);
        foreach (CampGrowthRecord record in _records)
        {
            record.WriteState(writer);
        }
    }

    /// <summary>The save block of <paramref name="sim"/>'s settlements, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<CampGrowthRecordDto>? Write(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (IsDefault || sim.World is not { } world)
        {
            return null;
        }

        var dto = new List<CampGrowthRecordDto>(_records.Count);
        foreach (CampGrowthRecord r in _records)
        {
            IReadOnlyList<TechOrderDef> order = StrategicSettlements.TryGet(world, r.Settlement, out SettlementRecord s) ? FactionIds.RaceOf(sim.Content, s.Faction).TechOrderList : [];
            var known = new List<string>();
            for (int i = 0; i < order.Count; i++)
            {
                if (r.KnowsIndex(i))
                {
                    known.Add(order[i].Id);
                }
            }

            dto.Add(new CampGrowthRecordDto(r.Settlement, r.Growth, r.Craft, known, r.MightDay, r.MightToday, r.PlunderMark));
        }

        return dto;
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the camps' growth of <paramref name="sim"/>, after its world (the faction table) is
    /// restored; null for none (every settlement then starts from its level's growth points). Refused, with the block left empty, when a
    /// record names a settlement not in the table or of a race that does not grow by points, has negative points, a technology its race's
    /// order does not hold (or holds twice), a might day in the future, or comes out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<CampGrowthRecordDto>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "camp growth in a simulation without a world";
        }

        CampGrowthState state = world.Factions.CampGrowth;
        state._records.Clear();
        if (dto is null)
        {
            return null;
        }

        long today = sim.Now.Day;
        var loaded = new List<CampGrowthRecord>(dto.Count);
        foreach (CampGrowthRecordDto r in dto)
        {
            if (r is null || !StrategicSettlements.TryGet(world, r.Settlement, out SettlementRecord s) || !CampGrowth.GrowsByPoints(FactionIds.RaceOf(sim.Content, s.Faction)))
            {
                return $"camp growth of settlement {r?.Settlement}: unknown settlement or a race that does not grow by points";
            }

            if (r.Growth < 0 || r.Craft < 0 || r.MightToday < 0 || r.MightDay > today || (loaded.Count > 0 && r.Settlement <= loaded[^1].Settlement))
            {
                return $"camp growth of settlement {r.Settlement}: points, day or order out of range";
            }

            IReadOnlyList<TechOrderDef> order = FactionIds.RaceOf(sim.Content, s.Faction).TechOrderList;
            ulong known = 0;
            foreach (string id in r.Known ?? [])
            {
                int index = -1;
                for (int i = 0; i < order.Count && i < MaxTechnologies; i++)
                {
                    index = order[i].Id == id ? i : index;
                }

                if (index < 0 || (known & (1UL << index)) != 0)
                {
                    return $"camp growth of settlement {r.Settlement}: unknown or repeated technology '{id}'";
                }

                known |= 1UL << index;
            }

            loaded.Add(new CampGrowthRecord(r.Settlement, r.Growth, r.Craft, known, r.MightDay, r.MightToday, r.PlunderMark));
        }

        state._records.AddRange(loaded);
        return null;
    }

    /// <summary>Puts <paramref name="record"/> in its place, replacing the settlement's record.</summary>
    internal void Set(CampGrowthRecord record)
    {
        int at = IndexOf(record.Settlement);
        if (at >= 0)
        {
            _records[at] = record;
            return;
        }

        int insert = _records.FindIndex(r => r.Settlement > record.Settlement);
        _records.Insert(insert < 0 ? _records.Count : insert, record);
    }

    private int IndexOf(int settlement) => _records.FindIndex(r => r.Settlement == settlement);
}
