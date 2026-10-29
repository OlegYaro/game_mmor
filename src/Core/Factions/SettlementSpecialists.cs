using Core.Content;
using Core.Determinism;
using Core.Sim;

namespace Core.Factions;

/// <summary>How many specialists of one profession a settlement has (M5 slice C4).</summary>
/// <param name="Profession">The profession (<see cref="ProfessionDef"/> of kind <c>specialist</c>).</param>
/// <param name="Count">How many, 0 or more.</param>
public readonly record struct SpecialistCount(DefId Profession, int Count) : IStateHashable
{
    /// <summary>Writes the profession and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Profession.Value);
        writer.WriteInt32(Count);
    }
}

/// <summary>
/// The specialists of a faction settlement that lost some (M5 slice C4, FR-NPC-14, FR-FAC-04; <see cref="FactionTable.Specialists"/>,
/// format v20): how many of each profession it has now, when the player poached from it and when it gets the next one back.
/// A settlement without a record has its full stock (<see cref="SettlementSpecialists"/>). Immutable: a change replaces the
/// record in the table.
/// </summary>
/// <param name="Settlement">The settlement (a faction settlement number).</param>
/// <param name="Counts">Specialists per profession, in the order of the trade data's specialists.</param>
/// <param name="PoachTicks">Ticks the player poached from it, oldest first (forgotten after the recent window).</param>
/// <param name="RefillTick">Tick it gets the next specialist back; <see cref="FactionTable.Never"/> while it is not short of any.</param>
public sealed record SpecialistRecord(int Settlement, IReadOnlyList<SpecialistCount> Counts, IReadOnlyList<long> PoachTicks, long RefillTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order (the lists with their count first).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Counts.Count);
        foreach (SpecialistCount count in Counts)
        {
            count.WriteState(writer);
        }

        writer.WriteInt32(PoachTicks.Count);
        foreach (long tick in PoachTicks)
        {
            writer.WriteInt64(tick);
        }

        writer.WriteInt64(RefillTick);
    }

    /// <inheritdoc />
    public bool Equals(SpecialistRecord? other) =>
        other is not null && Settlement == other.Settlement && RefillTick == other.RefillTick && Counts.SequenceEqual(other.Counts)
        && PoachTicks.SequenceEqual(other.PoachTicks);

    /// <inheritdoc />
    public override int GetHashCode() => (Settlement * 31) + Counts.Count;
}

/// <summary>
/// The specialists of the faction settlements (M5 slice C4, FR-NPC-14, FR-FAC-04; <c>data/balance/trade.json</c>). A settlement
/// of a trading race (<see cref="TradeBalanceDef.Races"/>) has, at its level, the <see cref="TradeSpecialistDef.StockAt"/> of each
/// specialist of the trade data; other races have none. Hiring at a caravan or a town and poaching take one; a settlement short
/// of its stock gets one back every <see cref="PoachingDef.RefillDays"/> days (the profession short of the most, ties: data
/// order) in the strategic layer's hourly pass, also after its level grew. No random numbers.
/// </summary>
/// <remarks>
/// <para><b>State.</b> Only a settlement that lost a specialist, or was poached from in the recent window, has a
/// <see cref="SpecialistRecord"/>; without one it has its full stock at its level. So a new game and a save from before v20 need
/// no numbers: they follow from the level and the data. The hourly pass forgets poachings older than
/// <see cref="PoachingDef.RecentDays"/> and drops a record that is back to full stock with nothing to remember.</para>
/// </remarks>
public static class SettlementSpecialists
{
    /// <summary>How many specialists of <paramref name="profession"/> <paramref name="settlement"/> has with nobody taken (its level's stock).</summary>
    public static int StockOf(ContentCatalog content, SettlementRecord settlement, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!IsTrading(content, settlement) || content.Get(profession) is not ProfessionDef def || content.Trade.SpecialistOf(def.Id) is not { } specialist)
        {
            return 0;
        }

        return specialist.StockAt(settlement.Level);
    }

    /// <summary>How many specialists of <paramref name="profession"/> <paramref name="settlement"/> has now.</summary>
    public static int CountOf(Simulation sim, SettlementRecord settlement, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world && RecordOf(world, settlement.Id) is { } record)
        {
            foreach (SpecialistCount count in record.Counts)
            {
                if (count.Profession == profession)
                {
                    return count.Count;
                }
            }
        }

        return StockOf(sim.Content, settlement, profession);
    }

    /// <summary>
    /// How many times the player poached from <paramref name="settlement"/> in the last <paramref name="days"/> game days
    /// (a poaching exactly <paramref name="days"/> days ago no longer counts).
    /// </summary>
    public static int PoachedWithin(Simulation sim, int settlement, int days)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || RecordOf(world, settlement) is not { } record)
        {
            return 0;
        }

        long window = (long)days * sim.Calendar.TicksPerDay;
        int n = 0;
        foreach (long tick in record.PoachTicks)
        {
            n += sim.Tick - tick < window ? 1 : 0;
        }

        return n;
    }

    /// <summary>The record of <paramref name="settlement"/>, or null when it has its full stock and nothing to remember.</summary>
    public static SpecialistRecord? RecordOf(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (SpecialistRecord record in world.Factions.Specialists)
        {
            if (record.Settlement == settlement)
            {
                return record;
            }
        }

        return null;
    }

    /// <summary>
    /// Takes one specialist of <paramref name="profession"/> from settlement <paramref name="id"/> (a hire or, when
    /// <paramref name="poached"/>, a poaching, which is remembered); a settlement with none left stays at 0. False when there
    /// is no such settlement or it had none of the profession.
    /// </summary>
    internal static bool Take(Simulation sim, GameWorld world, int id, DefId profession, bool poached)
    {
        if (!StrategicSettlements.TryGet(world, id, out SettlementRecord settlement))
        {
            return false;
        }

        SpecialistRecord record = RecordOf(world, id) ?? Fresh(sim.Content, settlement);
        var counts = record.Counts.ToList();
        int at = counts.FindIndex(c => c.Profession == profession);
        if (at < 0)
        {
            int stock = StockOf(sim.Content, settlement, profession);
            counts.Add(new SpecialistCount(profession, stock));
            at = counts.Count - 1;
        }

        bool took = counts[at].Count > 0;
        if (took)
        {
            counts[at] = counts[at] with { Count = counts[at].Count - 1 };
        }

        IReadOnlyList<long> ticks = poached ? [.. record.PoachTicks, sim.Tick] : record.PoachTicks;
        long refill = record.RefillTick;
        if (refill == FactionTable.Never && sim.Content.Trade.Poaching is { } poaching && Short(sim.Content, settlement, counts) >= 0)
        {
            refill = sim.Tick + ((long)poaching.RefillDays * sim.Calendar.TicksPerDay);
        }

        Write(world, new SpecialistRecord(id, counts, ticks, refill));
        return took;
    }

    /// <summary>
    /// The hourly pass (part of the factions' hourly pass, after the levels): forgets poachings older than the recent window,
    /// gives a settlement short of its stock one specialist back when its refill tick has come (and schedules the next while it
    /// is still short), and drops the records that have nothing left to keep. Destroyed settlements get nobody back.
    /// </summary>
    internal static void RunHour(Simulation sim, GameWorld world)
    {
        List<SpecialistRecord> records = world.Factions.SpecialistsList;
        if (records.Count == 0 || sim.Content.Trade.Poaching is not { } poaching)
        {
            return;
        }

        long ticksPerDay = sim.Calendar.TicksPerDay;
        long forget = poaching.RecentDays * ticksPerDay;
        long refillTicks = poaching.RefillDays * ticksPerDay;
        for (int i = records.Count - 1; i >= 0; i--)
        {
            SpecialistRecord record = records[i];
            if (!StrategicSettlements.TryGet(world, record.Settlement, out SettlementRecord settlement))
            {
                records.RemoveAt(i);
                continue;
            }

            IReadOnlyList<long> ticks = record.PoachTicks.Any(t => sim.Tick - t >= forget) ? record.PoachTicks.Where(t => sim.Tick - t < forget).ToArray() : record.PoachTicks;
            var counts = record.Counts.ToList();
            long refill = record.RefillTick;
            if (settlement.State == SettlementState.Destroyed)
            {
                refill = FactionTable.Never;
            }
            else
            {
                int shortest = Short(sim.Content, settlement, counts);
                if (shortest >= 0 && refill != FactionTable.Never && sim.Tick >= refill)
                {
                    counts[shortest] = counts[shortest] with { Count = counts[shortest].Count + 1 };
                    refill = FactionTable.Never;
                    shortest = Short(sim.Content, settlement, counts);
                }

                if (shortest < 0)
                {
                    refill = FactionTable.Never;
                }
                else if (refill == FactionTable.Never)
                {
                    refill = sim.Tick + refillTicks;
                }
            }

            var next = new SpecialistRecord(record.Settlement, counts, ticks, refill);
            if (ticks.Count == 0 && refill == FactionTable.Never && Short(sim.Content, settlement, counts) < 0 && settlement.State != SettlementState.Destroyed)
            {
                records.RemoveAt(i); // back to its full stock: the level and the data say the rest
            }
            else if (next != record)
            {
                records[i] = next;
            }
        }
    }

    // A record of `settlement` at its full stock, in the order of the trade data's specialists.
    private static SpecialistRecord Fresh(ContentCatalog content, SettlementRecord settlement)
    {
        var counts = new List<SpecialistCount>(content.Trade.Specialists.Count);
        foreach (TradeSpecialistDef specialist in content.Trade.Specialists)
        {
            if (content.TryGetId(specialist.Profession, out DefId profession))
            {
                counts.Add(new SpecialistCount(profession, IsTrading(content, settlement) ? specialist.StockAt(settlement.Level) : 0));
            }
        }

        return new SpecialistRecord(settlement.Id, counts, [], FactionTable.Never);
    }

    // Index in `counts` of the profession short of its stock by the most (ties: the first), or -1 when none is short.
    private static int Short(ContentCatalog content, SettlementRecord settlement, List<SpecialistCount> counts)
    {
        int best = -1;
        int most = 0;
        for (int i = 0; i < counts.Count; i++)
        {
            int missing = StockOf(content, settlement, counts[i].Profession) - counts[i].Count;
            if (missing > most)
            {
                (best, most) = (i, missing);
            }
        }

        return best;
    }

    // A settlement of a race that trades (the caravans' races) has specialists.
    private static bool IsTrading(ContentCatalog content, SettlementRecord settlement) =>
        FactionIds.IsAi(content, settlement.Faction) && content.Trade.Races.Contains(FactionIds.RaceOf(content, settlement.Faction).Id, StringComparer.Ordinal);

    // Puts `record` into the table in place of the settlement's earlier record (settlement order).
    private static void Write(GameWorld world, SpecialistRecord record)
    {
        List<SpecialistRecord> records = world.Factions.SpecialistsList;
        int at = 0;
        while (at < records.Count && records[at].Settlement < record.Settlement)
        {
            at++;
        }

        if (at < records.Count && records[at].Settlement == record.Settlement)
        {
            records[at] = record;
        }
        else
        {
            records.Insert(at, record);
        }
    }
}
