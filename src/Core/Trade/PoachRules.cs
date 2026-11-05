using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Trade;

/// <summary>A specialist of a town as the poaching tab shows it (M5 slice C4).</summary>
/// <param name="Profession">Profession id.</param>
/// <param name="Price">Gold the poaching costs now (0 when there is no town to price it).</param>
/// <param name="Count">Specialists of the profession the town has now.</param>
/// <param name="Refusal">Why the hero cannot poach one now; <see cref="TradeRefusal.None"/> when it can.</param>
/// <param name="FriendDiscountPermille">Wave 6: the friend's discount already taken off <paramref name="Price"/>, in thousandths (0: none).</param>
public sealed record PoachOffer(string Profession, int Price, int Count, TradeRefusal Refusal, int FriendDiscountPermille = 0);

/// <summary>
/// Poaching specialists (M5 slice C4, FR-NPC-14, FR-FAC-04; owner's decision d2, <c>docs/research/specialists-poaching.md</c>,
/// variant A; numbers in <see cref="PoachingDef"/>): the hero stands at the market of a human town on the map (the trade
/// partner is the town, <see cref="TradePartners.Current"/>) and talks a specialist into moving for gold. The price is
/// <c>price × pricePercent × (1 + levelStep × level) × (1 + recentStep × n)</c> (<see cref="Price"/>; wave 4, ECO-040: below the
/// town's hire, any specialist it has, paid for with the relation). The player pays like a deal
/// (<see cref="TradeRules.Pay"/>: backpack, then storages); the specialist becomes a resident who walks in from the market like
/// one hired there (<see cref="ResidentRules.SpawnHired"/>); the town has one fewer (<see cref="SettlementSpecialists.Take"/>,
/// remembered for the price and the limit), and the relation with its faction gets the poaching modifier (−5, fading).
/// No random numbers besides the new resident's name and skills (events stream, like every newcomer).
/// </summary>
public static class PoachRules
{
    /// <summary>
    /// The poaching price of <paramref name="specialist"/> from <paramref name="town"/> after <paramref name="recent"/> recent
    /// poachings from it: <c>price × pricePercent / 100 × (100 + levelStepPercent × level) / 100 × (100 + recentStepPercent ×
    /// recent) / 100 × (1000 − discount) / 1000</c>, rounded down once (wave 4, ECO-040; with 100 and 100 the old <c>price × (level + 1) ×
    /// …</c>; wave 6: <paramref name="discountPermille"/> is the friend's discount, <see cref="FriendPerks.PoachDiscountPermille"/>).
    /// </summary>
    public static int Price(PoachingDef poaching, TradeSpecialistDef specialist, SettlementRecord town, int recent, int discountPermille = 0)
    {
        ArgumentNullException.ThrowIfNull(poaching);
        ArgumentNullException.ThrowIfNull(specialist);
        long price = (long)specialist.Price * poaching.PricePercent * (100 + ((long)poaching.LevelStepPercent * town.Level))
            * (100 + ((long)poaching.RecentStepPercent * recent)) * (1000 - discountPermille) / 1_000_000_000;
        return (int)Math.Min(int.MaxValue, price);
    }

    // The price of poaching `specialist` from `town` now: its recent poachings and the friend's discount of its faction.
    private static int PriceNow(Simulation sim, PoachingDef poaching, TradeSpecialistDef specialist, SettlementRecord town) =>
        Price(poaching, specialist, town, SettlementSpecialists.PoachedWithin(sim, town.Id, poaching.RecentDays), FriendPerks.PoachDiscountPermille(sim, town.Faction));

    /// <summary>
    /// Whether the hero can poach a specialist of <paramref name="profession"/> now, its price in <paramref name="price"/> (0
    /// when refused before it is known) and the town in <paramref name="town"/>. Checked in this order: no poaching data or no
    /// town's market (<see cref="TradeRefusal.NotInTown"/>), the town is closed for a raid or a plunder
    /// (<see cref="TradeRefusal.TownClosed"/>), hostile or too low a relation (<see cref="TradeRefusal.PoachRelation"/>), no
    /// such specialist (<see cref="TradeRefusal.NoSpecialist"/>), the last ones (<see cref="TradeRefusal.LastSpecialist"/>), the
    /// limit (<see cref="TradeRefusal.PoachLimit"/>), gold (<see cref="TradeRefusal.NoGold"/>), the most residents
    /// (<see cref="TradeRefusal.PopulationCap"/>), a free place in the houses (<see cref="TradeRefusal.NoHousing"/>).
    /// </summary>
    public static TradeRefusal Check(Simulation sim, string profession, out int price, out SettlementRecord town)
    {
        ArgumentNullException.ThrowIfNull(sim);
        price = 0;
        town = default;
        if (sim.Content.Trade.Poaching is not { } poaching || sim.World is not { } world || TradePartners.Current(sim) is not { Kind: TradePartnerKind.Town } partner
            || !StrategicSettlements.TryGet(world, partner.Settlement, out town))
        {
            return TradeRefusal.NotInTown;
        }

        if (partner.Closed == TradeRefusal.TownClosed)
        {
            return TradeRefusal.TownClosed;
        }

        if (FactionRules.IsHostile(sim, FactionIds.Player, town.Faction) || RelationRules.Get(sim, FactionIds.Player, town.Faction) < poaching.MinRelation)
        {
            return TradeRefusal.PoachRelation;
        }

        if (!sim.Content.TryGetId(profession ?? string.Empty, out DefId id) || sim.Content.Trade.SpecialistOf(profession!) is not { } specialist)
        {
            return TradeRefusal.NoSpecialist;
        }

        int count = SettlementSpecialists.CountOf(sim, town, id);
        if (count <= 0)
        {
            return TradeRefusal.NoSpecialist;
        }

        price = PriceNow(sim, poaching, specialist, town);
        if (count <= poaching.KeepAtLeast)
        {
            return TradeRefusal.LastSpecialist;
        }

        if (SettlementSpecialists.PoachedWithin(sim, town.Id, poaching.LimitDays) >= poaching.LimitCount)
        {
            return TradeRefusal.PoachLimit;
        }

        if (TradeRules.GoldOf(sim) < price)
        {
            return TradeRefusal.NoGold;
        }

        if (Construction.SettlementPopulation(sim) >= Construction.PopulationLimit(sim))
        {
            return TradeRefusal.PopulationCap;
        }

        return Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world) <= 0 ? TradeRefusal.NoHousing : TradeRefusal.None;
    }

    /// <summary>
    /// What the poaching tab shows: every specialist of the trade data, in data order, with its price, how many the town has and
    /// why it cannot be poached now (without a town: no price, no count, <see cref="TradeRefusal.NotInTown"/>).
    /// </summary>
    public static IReadOnlyList<PoachOffer> Offers(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TradeBalanceDef trade = sim.Content.Trade;
        var offers = new List<PoachOffer>(trade.Specialists.Count);
        foreach (TradeSpecialistDef specialist in trade.Specialists)
        {
            TradeRefusal refusal = Check(sim, specialist.Profession, out int price, out SettlementRecord town);
            int count = town.Id != 0 && sim.Content.TryGetId(specialist.Profession, out DefId id) ? SettlementSpecialists.CountOf(sim, town, id) : 0;
            if (town.Id != 0 && price == 0 && trade.Poaching is { } poaching)
            {
                price = PriceNow(sim, poaching, specialist, town);
            }

            offers.Add(new PoachOffer(specialist.Profession, price, count, refusal, town.Id != 0 ? FriendPerks.PoachDiscountPermille(sim, town.Faction) : 0));
        }

        return offers;
    }

    /// <summary>Executes <see cref="PoachCommand"/>.</summary>
    internal static void Poach(Simulation sim, string profession)
    {
        TradeRefusal refusal = Check(sim, profession, out int price, out SettlementRecord town);
        if (refusal != TradeRefusal.None)
        {
            TradeRules.Refuse(sim, PoachCommand.KindName, refusal, profession, 1, price);
            return;
        }

        GameWorld world = sim.World!;
        TradePartner partner = TradePartners.Current(sim)!;
        sim.Content.TryGetId(profession, out DefId id);
        TradeRules.Pay(sim, price);
        SettlementSpecialists.Take(sim, world, town.Id, id, poached: true);
        ResidentRules.SpawnHired(sim, id, partner.Tile);
        PoachingDef poaching = sim.Content.Trade.Poaching!;
        if (sim.Content.TryGetId(poaching.Reason, out DefId reason))
        {
            RelationRules.Add(sim, FactionIds.Player, town.Faction, reason, town.Id);
        }

        int left = SettlementSpecialists.CountOf(sim, town, id);
        world.AddTradeEvent(sim.Tick, TradeEventKind.Poached, town.Faction, town.Id, profession, left, price, string.Empty, partner.Tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, CaravanRules.LogCategory, "Poached a {profession} from town {town} for {gold} gold ({left} left)",
            LogField.Of("profession", profession), LogField.Of("town", town.Id), LogField.Of("gold", price), LogField.Of("left", left));
    }
}
