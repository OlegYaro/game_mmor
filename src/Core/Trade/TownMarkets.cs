using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;

namespace Core.Trade;

/// <summary>
/// What a town's market had after the player's last deal there or with its caravan (M5 slice C3, FR-ECO-07;
/// <see cref="FactionTable.Markets"/>, format v19; wave 3, К11: a memory, not a day's stock). A town without a record has its
/// full stock; with one of an earlier day, the record moved back towards the normal by the days since
/// (<see cref="TownMarkets.Today"/>, <see cref="MarketMemory"/>). Immutable: a change replaces the record in the table.
/// </summary>
/// <param name="Settlement">The town (a faction settlement number).</param>
/// <param name="Day">Game day of the last deal (the numbers are that day's).</param>
/// <param name="Purse">Gold the market has left to buy the player's goods with.</param>
/// <param name="Goods">What it has left for sale, in the order of the trade data.</param>
/// <param name="Specialists">The professions of the specialists it still offers for hire, in order.</param>
public sealed record MarketRecord(int Settlement, long Day, int Purse, IReadOnlyList<CaravanGoods> Goods, IReadOnlyList<DefId> Specialists) : IStateHashable
{
    /// <summary>Writes every field in declaration order (the lists with their count first).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt64(Day);
        writer.WriteInt32(Purse);
        writer.WriteInt32(Goods.Count);
        foreach (CaravanGoods goods in Goods)
        {
            goods.WriteState(writer);
        }

        writer.WriteInt32(Specialists.Count);
        foreach (DefId profession in Specialists)
        {
            writer.WriteInt32(profession.Value);
        }
    }

    /// <inheritdoc />
    public bool Equals(MarketRecord? other) =>
        other is not null && Settlement == other.Settlement && Day == other.Day && Purse == other.Purse && Goods.SequenceEqual(other.Goods)
        && Specialists.SequenceEqual(other.Specialists);

    /// <inheritdoc />
    public override int GetHashCode() => (int)((Settlement * 31) + Day);
}

/// <summary>
/// The markets of the human towns on the map (M5 slice C3, FR-ECO-07, FR-NPC-14; <c>data/balance/trade.json</c>). The hero
/// trades with a town while the town is materialized (<see cref="SettlementMaterializer"/>) and the hero stands within
/// <see cref="TradeBalanceDef.MarketRadiusTiles"/> (Chebyshev) of the footprint of its market building
/// (<see cref="TradeBalanceDef.MarketBuilding"/>); the same deals as with a caravan (<see cref="TradeRules"/>), at the same
/// prices.
/// </summary>
/// <remarks>
/// <para><b>Stock.</b> A town has what a caravan of its level carries (goods, purse; the trade data's levels) and, for hire,
/// as many specialists as the level's most, chosen without random numbers: the <c>i</c>-th is the trade data's specialist
/// <c>(settlement + day + i) mod n</c>, skipping a profession the town cannot spare (M5 slice C4, <see cref="Spare"/>). What the
/// player buys, sells and hires changes the town's <see cref="MarketRecord"/>; since wave 3 (К11) the market remembers it and
/// comes back to the normal stock and purse a share a day (<see cref="MarketMemory"/>), and its caravans trade from the same
/// record. A hire costs the price plus <see cref="TradeBalanceDef.TownSpecialistMarkupPercent"/> (the caravan's markup is for
/// bringing it).</para>
/// <para><b>Closed.</b> A town does not trade while the player's raid goes for it or it recovers from a plunder
/// (<see cref="TradeRefusal.TownClosed"/>, checked first), nor while its faction is hostile or the relation is below
/// <see cref="TradeBalanceDef.MinRelation"/> (<see cref="TradeRefusal.Relation"/>).</para>
/// <para>Nothing here rolls or runs by itself: the stock is worked out when asked.</para>
/// </remarks>
public static class TownMarkets
{
    /// <summary>
    /// The town whose market the hero stands at now (see the class remarks; ties: the lower settlement number), its market
    /// building and the tile a deal happens on (the first passable tile next to the market, else the hero's); false without one.
    /// </summary>
    public static bool TryFindTown(Simulation sim, GameWorld world, out SettlementRecord town, out EntityId market, out int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        town = default;
        market = EntityId.None;
        tile = -1;
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !Combat.CombatRules.IsAlive(sim, hero) || !sim.Positions.TryGet(hero, out Position at)
            || sim.Content.Trade.MarketBuilding is not { } marketId || !sim.Content.TryGetId(marketId, out DefId marketDef))
        {
            return false;
        }

        int radius = sim.Content.Trade.MarketRadiusTiles;
        int best = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def != marketDef || b.Settlement <= Building.PlayerSettlement || b.Settlement >= best
                || !StrategicSettlements.TryGet(world, b.Settlement, out SettlementRecord s) || s.State != SettlementState.Active || !Trades(sim, s)
                || DistanceToFootprint(sim, b, at.TileX, at.TileY) > radius)
            {
                continue;
            }

            (best, town, market) = (b.Settlement, s, owners[i]);
        }

        if (market == EntityId.None)
        {
            return false;
        }

        tile = TileNextTo(sim, world, market);
        if (tile < 0)
        {
            tile = (at.TileY * world.Size) + at.TileX;
        }

        return true;
    }

    /// <summary>
    /// Why <paramref name="town"/> does not trade now (<see cref="TradeRefusal.Relation"/>, <see cref="TradeRefusal.TownClosed"/>),
    /// or <see cref="TradeRefusal.None"/>.
    /// </summary>
    public static TradeRefusal WhyClosed(Simulation sim, GameWorld world, SettlementRecord town)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        // The raid first: while it is engaged the factions are hostile, and the market is closed for the raid, not the relation.
        bool recovering = town.StateUntilTick != FactionTable.Never && sim.Tick < town.StateUntilTick;
        if (recovering || PlayerRaidRules.IsTargeted(world, town.Id))
        {
            return TradeRefusal.TownClosed;
        }

        bool hostile = FactionRules.IsHostile(sim, FactionIds.Player, town.Faction) || RelationRules.Get(sim, FactionIds.Player, town.Faction) < sim.Content.Trade.MinRelation;
        return hostile ? TradeRefusal.Relation : TradeRefusal.None;
    }

    /// <summary>
    /// What the market of <paramref name="town"/> has today (wave 3, <see cref="MarketMemory"/>): the record of its last deal,
    /// moved back towards the normal stock and purse by the days since; the full stock without a record. The specialists are
    /// today's (a record of an earlier day has the day's rotation).
    /// </summary>
    public static MarketRecord Today(Simulation sim, GameWorld world, SettlementRecord town)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        long day = sim.Now.Day;
        foreach (MarketRecord record in world.Factions.Markets)
        {
            if (record.Settlement != town.Id)
            {
                continue;
            }

            if (record.Day == day)
            {
                return record;
            }

            (int purse, IReadOnlyList<CaravanGoods> goods) = MarketMemory.Restore(sim, town.Level, record.Purse, record.Goods, day - record.Day);
            return new MarketRecord(town.Id, day, purse, goods, SpecialistsOn(sim, town, day));
        }

        return Full(sim, town, day);
    }

    /// <summary>The full stock of <paramref name="town"/> on game day <paramref name="day"/> (see the class remarks).</summary>
    public static MarketRecord Full(Simulation sim, SettlementRecord town, long day)
    {
        ArgumentNullException.ThrowIfNull(sim);
        (int purse, IReadOnlyList<CaravanGoods> goods) = MarketMemory.Normal(sim, town.Level);
        return new MarketRecord(town.Id, day, purse, goods, SpecialistsOn(sim, town, day));
    }

    // The specialists a town offers on `day`: the i-th of the rotation, skipping a profession it cannot spare.
    private static List<DefId> SpecialistsOn(Simulation sim, SettlementRecord town, long day)
    {
        TradeBalanceDef trade = sim.Content.Trade;
        TradeLevelDef level = trade.LevelAt(town.Level);

        // The i-th of the rotation, skipping a profession the town cannot spare (M5 slice C4: it keeps its last specialists).
        int count = trade.Specialists.Count == 0 ? 0 : level.MaxSpecialists;
        var specialists = new List<DefId>(count);
        for (int i = 0; i < trade.Specialists.Count && specialists.Count < count; i++)
        {
            long index = (town.Id + day + i) % trade.Specialists.Count;
            if (sim.Content.TryGetId(trade.Specialists[(int)index].Profession, out DefId profession)
                && specialists.Count(p => p == profession) < Spare(sim, town, profession))
            {
                specialists.Add(profession);
            }
        }

        return specialists;
    }

    /// <summary>
    /// How many specialists of <paramref name="profession"/> <paramref name="town"/> can give away now (M5 slice C4): what it has
    /// above the <see cref="PoachingDef.KeepAtLeast"/> it always keeps.
    /// </summary>
    public static int Spare(Simulation sim, SettlementRecord town, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int keep = sim.Content.Trade.Poaching?.KeepAtLeast ?? 0;
        return Math.Max(0, SettlementSpecialists.CountOf(sim, town, profession) - keep);
    }

    /// <summary>The specialists of <paramref name="offered"/> the town can still spare, in order (M5 slice C4: a hire elsewhere or a poaching may have taken some).</summary>
    public static IReadOnlyList<DefId> Spared(Simulation sim, SettlementRecord town, IReadOnlyList<DefId> offered)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(offered);
        var kept = new List<DefId>(offered.Count);
        foreach (DefId profession in offered)
        {
            if (kept.Count(p => p == profession) < Spare(sim, town, profession))
            {
                kept.Add(profession);
            }
        }

        return kept.Count == offered.Count ? offered : kept;
    }

    /// <summary>Ticks until the markets restock again (wave 3: a share of the normal every new game day; the first tick of the next day).</summary>
    public static long TicksToRefill(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(0, sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0) - sim.Tick);
    }

    /// <summary>Puts <paramref name="record"/> into the table in place of the town's earlier record (settlement order).</summary>
    internal static void Write(GameWorld world, MarketRecord record)
    {
        List<MarketRecord> markets = world.Factions.MarketsList;
        int at = 0;
        while (at < markets.Count && markets[at].Settlement < record.Settlement)
        {
            at++;
        }

        if (at < markets.Count && markets[at].Settlement == record.Settlement)
        {
            markets[at] = record;
        }
        else
        {
            markets.Insert(at, record);
        }
    }

    // A materialized settlement of a trading race (the caravans' races).
    private static bool Trades(Simulation sim, SettlementRecord s) =>
        FactionIds.IsAi(sim.Content, s.Faction) && sim.Content.Trade.Races.Contains(FactionIds.RaceOf(sim.Content, s.Faction).Id, StringComparer.Ordinal);

    // Chebyshev distance from (x, y) to the building's footprint (0 on it).
    private static int DistanceToFootprint(Simulation sim, Building b, int x, int y)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int dx = Math.Max(Math.Max(b.X - x, 0), x - (b.X + width - 1));
        int dy = Math.Max(Math.Max(b.Y - y, 0), y - (b.Y + height - 1));
        return Math.Max(dx, dy);
    }

    // The first passable tile (row by row) of the ring around the building; -1 when none.
    private static int TileNextTo(Simulation sim, GameWorld world, EntityId building)
    {
        Building b = world.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        for (int y = b.Y - 1; y <= b.Y + height; y++)
        {
            for (int x = b.X - 1; x <= b.X + width; x++)
            {
                bool ring = x == b.X - 1 || x == b.X + width || y == b.Y - 1 || y == b.Y + height;
                if (ring && grid.Contains(x, y) && grid.IsPassable(x, y))
                {
                    return grid.Index(x, y);
                }
            }
        }

        return -1;
    }
}
