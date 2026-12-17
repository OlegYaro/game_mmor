using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The loot lies at the raiders' camp (concept rework step 3b, wave 3б.13, A2-18; <see cref="SearchRewardsDef"/>, <c>raids.json searchRewards</c>): what a
/// raid carried off the player's map is not gone at once, so a camp found in time pays back even a player who does not go to war for glory.
/// </summary>
/// <remarks>
/// <para><b>Carried off</b> (<see cref="OnLeave"/>, from <see cref="RaidTactics"/> as a raider of an AI faction's raid on the player walks off the map):
/// every load in his pack (one slot: one good, the treasury's gold too) becomes a <see cref="LootLot"/> of his raid bound for its source. The ledger still
/// counts it lost (<see cref="RaidTactics.LoseLoot"/>): it is the clan's now.</para>
/// <para><b>Held</b> (<see cref="OnHome"/>, from <see cref="RaidParty"/> when the survivors are home): the loads lie at the raid's source — a stand that
/// was left meanwhile hands them to its camp; a source that is gone drops them — from that tick on. The camp's might grows by the raid as before, at the
/// homecoming (<see cref="CampGrowthDef.PerStolenStack"/>): the loads are what is left to take back, not the might.</para>
/// <para><b>Eaten</b> (<see cref="Hour"/>): <see cref="SearchRewardsDef.LootKeepDays"/> whole days after they came, the loads are gone. A stand its clan
/// left hands its loads to its camp; a holder destroyed by anyone but the player, or no longer in the table, drops them; a raid that never came home
/// (gone from the table) drops what it carried.</para>
/// <para><b>Taken back</b> (<see cref="OnHolderTaken"/>, from <see cref="PlunderRules"/> when the player plunders or burns the holder): every load it
/// holds goes into the player's storages and treasury with <see cref="SearchRewardsDef.LootReturnBonusPermille"/> more, through the battle port as the
/// plunder of the camp itself (at once, not when the campaign is home: the plunder of the camp's own goods goes in at once too); the campaign's report
/// counts it with the plunder; the event <see cref="FactionEventKind.LootRecovered"/>.</para>
/// <para>Integers only, no random numbers.</para>
/// </remarks>
public static class LootRules
{
    private const int Permille = 1000;

    /// <summary>The loads held at settlement <paramref name="settlement"/> now (their raid is home), in the order they were taken.</summary>
    public static IReadOnlyList<LootLot> HeldAt(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. world.Factions.LootHeld.All.Where(l => !l.Carried && l.Holder == settlement)];
    }

    /// <summary>The loads raid <paramref name="party"/> carries home now.</summary>
    public static int CarriedBy(GameWorld world, int party)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.LootHeld.All.Count(l => l.Carried && l.Party == party);
    }

    /// <summary>
    /// The tick the loads held at settlement <paramref name="settlement"/> start to be eaten (the earliest of them goes then), or
    /// <see cref="FactionTable.Never"/> when it holds none or the data has no rewards.
    /// </summary>
    public static long FirstEatenTick(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Raids.SearchRewards is not { } rules)
        {
            return FactionTable.Never;
        }

        long first = FactionTable.Never;
        foreach (LootLot lot in HeldAt(world, settlement))
        {
            long eaten = EatenTick(sim, rules, lot);
            first = first == FactionTable.Never ? eaten : Math.Min(first, eaten);
        }

        return first;
    }

    /// <summary>
    /// Raider <paramref name="member"/> of party <paramref name="party"/> walks off the player's map (see the class remarks): every load in his pack becomes
    /// a load of the raid bound for its source. Nothing without the data's rewards, for the player's own parties, or a raid on another target.
    /// </summary>
    internal static void OnLeave(Simulation sim, GameWorld world, PartyRecord party, EntityId member)
    {
        if (sim.Content.Raids.SearchRewards is null || party.Kind == PartyKind.Player || party.Target != Building.PlayerSettlement
            || world.Heroes.Has(member) || !world.Inventories.TryGet(member, out Inventory pack) || !StrategicSettlements.TryGet(world, party.Source, out _))
        {
            return;
        }

        foreach (ItemSlot slot in pack.Backpack)
        {
            if (!slot.IsEmpty && world.Factions.LootHeld.All.Count < LootHeld.MostLots)
            {
                world.Factions.LootHeld.Add(new LootLot(party.Source, party.Id, slot.Item, slot.Count, FactionTable.Never));
            }
        }
    }

    /// <summary>The survivors of raid <paramref name="party"/> are home (called by <see cref="RaidParty"/>): its loads lie at its source from now on (see the class remarks).</summary>
    internal static void OnHome(Simulation sim, GameWorld world, PartyRecord party)
    {
        LootHeld held = world.Factions.LootHeld;
        if (held.IsDefault)
        {
            return;
        }

        int holder = HolderFor(world, party.Source);
        int loads = 0;
        for (int i = 0; i < held.All.Count; i++)
        {
            LootLot lot = held.All[i];
            if (!lot.Carried || lot.Party != party.Id)
            {
                continue;
            }

            if (holder == 0)
            {
                held.RemoveAt(i--);
                continue;
            }

            held.Set(i, lot with { Holder = holder, Party = 0, HeldTick = sim.Tick });
            loads++;
        }

        if (loads > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Raid {id} is home: {loads} loads lie at settlement {holder}",
                LogField.Of("id", party.Id), LogField.Of("loads", loads), LogField.Of("holder", holder));
        }
    }

    /// <summary>
    /// The player plundered or burnt settlement <paramref name="settlement"/> (called by <see cref="PlunderRules"/>): the loads it holds come back with the
    /// bonus (see the class remarks).
    /// </summary>
    internal static void OnHolderTaken(Simulation sim, GameWorld world, int settlement)
    {
        LootHeld held = world.Factions.LootHeld;
        if (held.IsDefault || sim.Content.Raids.SearchRewards is not { } rules)
        {
            return;
        }

        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        bool hasGold = Treasury.TryGetGold(sim.Content, out DefId gold);
        int loads = 0;
        int items = 0;
        int coins = 0;
        byte faction = StrategicSettlements.TryGet(world, settlement, out SettlementRecord holder) ? holder.Faction : (byte)0;
        for (int i = 0; i < held.All.Count; i++)
        {
            LootLot lot = held.All[i];
            if (lot.Carried || lot.Holder != settlement)
            {
                continue;
            }

            held.RemoveAt(i--);
            int count = WithBonus(rules, lot.Count);
            bool isGold = hasGold && lot.Item == gold;
            int delivered = isGold ? city.DeliverGold(count) : city.Deliver(lot.Item, count);
            items += delivered;
            coins += isGold ? delivered : 0;
            loads++;
        }

        if (loads == 0)
        {
            return;
        }

        CampaignRules.OnPlundered(world, coins, items - coins); // the campaign's report counts it with the plunder
        world.AddFactionEvent(sim.Tick, FactionEventKind.LootRecovered, faction, settlement, string.Empty, loads, items, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The player takes back {loads} loads from settlement {holder}: {items} items, {gold} gold",
            LogField.Of("loads", loads), LogField.Of("holder", settlement), LogField.Of("items", items - coins), LogField.Of("gold", coins));
    }

    /// <summary>The hourly pass (from <see cref="FactionRules"/>, see the class remarks): the loads eaten, passed on or dropped.</summary>
    internal static void Hour(Simulation sim, GameWorld world)
    {
        LootHeld held = world.Factions.LootHeld;
        if (held.IsDefault)
        {
            return;
        }

        SearchRewardsDef? rules = sim.Content.Raids.SearchRewards;
        for (int i = 0; i < held.All.Count; i++)
        {
            LootLot lot = held.All[i];
            if (lot.Carried)
            {
                if (!world.Factions.PartiesList.Exists(p => p.Id == lot.Party))
                {
                    held.RemoveAt(i--); // the raid never came home
                }

                continue;
            }

            int holder = HolderFor(world, lot.Holder);
            if (rules is null || holder == 0 || sim.Tick >= EatenTick(sim, rules, lot))
            {
                held.RemoveAt(i--);
                sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "{count} {item} at settlement {holder} are eaten up or gone",
                    LogField.Of("count", lot.Count), LogField.Of("item", sim.Content.Get(lot.Item).Id), LogField.Of("holder", lot.Holder));
            }
            else if (holder != lot.Holder)
            {
                held.Set(i, lot with { Holder = holder }); // a stand its clan left hands its loads to its camp
            }
        }
    }

    /// <summary>The count of a load taken back: <paramref name="count"/> with <see cref="SearchRewardsDef.LootReturnBonusPermille"/> more.</summary>
    public static int WithBonus(SearchRewardsDef rules, int count)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return (int)Math.Min(int.MaxValue, (long)Math.Max(0, count) * (Permille + rules.LootReturnBonusPermille) / Permille);
    }

    // The tick a load held is eaten: LootKeepDays whole days after it came.
    private static long EatenTick(Simulation sim, SearchRewardsDef rules, LootLot lot) =>
        lot.HeldTick + ((long)rules.LootKeepDays * sim.Calendar.TicksPerDay);

    // Who holds a load bound for `settlement`: itself while it stands (or is plundered, or subjugated); a stand its clan left hands it to its camp while the
    // camp stands; 0 when it is gone (not in the table, destroyed, or a stand the player took).
    private static int HolderFor(GameWorld world, int settlement)
    {
        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord s))
        {
            return 0;
        }

        if (s.State != SettlementState.Destroyed)
        {
            return s.Id;
        }

        return s.IsStand && !StandRules.IsTaken(s) && StrategicSettlements.TryGet(world, s.Owner, out SettlementRecord camp) && camp.State != SettlementState.Destroyed
            ? camp.Id : 0;
    }
}
