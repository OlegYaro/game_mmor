using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Core.Trade;

/// <summary>Who the player trades with (M5 slice C3). Append only.</summary>
public enum TradePartnerKind : byte
{
    /// <summary>The caravan standing at the player's storage (slice C2).</summary>
    Caravan = 0,

    /// <summary>The market of a human town on the map at which the hero stands (slice C3).</summary>
    Town = 1,
}

/// <summary>
/// The other side of a deal right now (M5 slice C3): the standing caravan or a town's market (<see cref="TradePartners.Current"/>).
/// A snapshot: the deal rules read it and write the change back to the caravan or the town's day record.
/// </summary>
/// <param name="Kind">Caravan or town.</param>
/// <param name="Faction">The partner's faction.</param>
/// <param name="Settlement">The caravan's source settlement (0: none) or the town.</param>
/// <param name="Level">Level index of the source or the town (prices and stock follow it).</param>
/// <param name="Tile">Where a deal happens: the caravan's tile or a tile next to the market.</param>
/// <param name="Purse">Gold it has left to buy the player's goods with.</param>
/// <param name="Goods">What it has for sale, in the order of the trade data.</param>
/// <param name="Specialists">The professions of the specialists it offers for hire, in order.</param>
/// <param name="TicksLeft">Ticks until the caravan leaves, or until the town's market is full again.</param>
/// <param name="CaravanId">The caravan's number; 0 for a town.</param>
/// <param name="Closed">Why the town does not trade now (<see cref="TradeRefusal.None"/> when it does; always none for a caravan).</param>
public sealed record TradePartner(
    TradePartnerKind Kind,
    byte Faction,
    int Settlement,
    int Level,
    int Tile,
    int Purse,
    IReadOnlyList<CaravanGoods> Goods,
    IReadOnlyList<DefId> Specialists,
    long TicksLeft,
    int CaravanId,
    TradeRefusal Closed)
{
    /// <summary>How many <paramref name="item"/> it has for sale (0 when it carries none).</summary>
    public int StockOf(DefId item)
    {
        foreach (CaravanGoods goods in Goods)
        {
            if (goods.Item == item)
            {
                return goods.Count;
            }
        }

        return 0;
    }

    /// <summary>What hiring <paramref name="specialist"/> costs here: the caravan adds its markup, a town asks the bare price.</summary>
    public int HirePrice(TradeBalanceDef trade, TradeSpecialistDef specialist)
    {
        ArgumentNullException.ThrowIfNull(trade);
        ArgumentNullException.ThrowIfNull(specialist);
        return Kind == TradePartnerKind.Town ? specialist.Price : trade.HirePrice(specialist);
    }
}

/// <summary>Finds the partner of a deal (M5 slice C3). No state of its own.</summary>
public static class TradePartners
{
    /// <summary>
    /// The partner now: the market of a town on the map at which the hero stands (<see cref="TownMarkets.TryFindTown"/>), else
    /// the caravan standing at the storage, else null. A town that does not trade still is the partner (its
    /// <see cref="TradePartner.Closed"/> says why), so the hero at a closed market hears why rather than dealing with the caravan.
    /// </summary>
    public static TradePartner? Current(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        // M5 slice C5: a travelling hero stands at no market (it keeps the tile it left from while off the map).
        if (world.Factions.Travel is null && TownMarkets.TryFindTown(sim, world, out SettlementRecord town, out _, out int tile))
        {
            MarketRecord market = TownMarkets.Today(sim, world, town);
            return new TradePartner(TradePartnerKind.Town, town.Faction, town.Id, town.Level, tile, market.Purse, market.Goods,
                TownMarkets.Spared(sim, town, market.Specialists),
                TownMarkets.TicksToRefill(sim), 0, TownMarkets.WhyClosed(sim, world, town));
        }

        if (CaravanRules.Standing(world) is { } caravan)
        {
            // Wave 3 (К11): a caravan sells and buys from its town's stock and purse (one memory per town).
            if (caravan.Source > 0 && StrategicSettlements.TryGet(world, caravan.Source, out SettlementRecord source))
            {
                MarketRecord market = TownMarkets.Today(sim, world, source);
                return new TradePartner(TradePartnerKind.Caravan, caravan.Faction, caravan.Source, source.Level, caravan.Tile, market.Purse, market.Goods,
                    caravan.Specialists, Math.Max(0, caravan.LeaveTick - sim.Tick), caravan.Id, TradeRefusal.None);
            }

            return new TradePartner(TradePartnerKind.Caravan, caravan.Faction, caravan.Source, caravan.Level, caravan.Tile, caravan.Purse, caravan.Goods,
                caravan.Specialists, Math.Max(0, caravan.LeaveTick - sim.Tick), caravan.Id, TradeRefusal.None);
        }

        return null;
    }

    /// <summary>True while the player has somebody to trade with (the game lights the trade button up).</summary>
    public static bool IsAvailable(Simulation sim) => Current(sim) is not null;

    /// <summary>
    /// Writes what is left after a deal back to the partner: the town's record of today; for a caravan its record and, when it
    /// came from a town, that town's record too (wave 3: one memory per town; the town keeps its own specialists).
    /// </summary>
    internal static void Apply(Simulation sim, GameWorld world, TradePartner partner, int purse, IReadOnlyList<CaravanGoods> goods, IReadOnlyList<DefId> specialists)
    {
        if (partner.Kind == TradePartnerKind.Town)
        {
            TownMarkets.Write(world, new MarketRecord(partner.Settlement, sim.Now.Day, purse, goods, specialists));
            return;
        }

        if (partner.Settlement > 0 && StrategicSettlements.TryGet(world, partner.Settlement, out SettlementRecord source))
        {
            MarketRecord market = TownMarkets.Today(sim, world, source);
            TownMarkets.Write(world, market with { Purse = purse, Goods = goods });
        }

        List<CaravanRecord> caravans = world.Factions.CaravansList;
        int index = caravans.FindIndex(c => c.Id == partner.CaravanId);
        caravans[index] = caravans[index] with { Purse = purse, Goods = goods, Specialists = specialists };
    }
}
