using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Captives of a repelled raid (wave 6, plan «живой мир» п. 3, К18; <c>data/balance/captives.json</c>): a share of the fallen raiders
/// is taken captive by the player, who sets them free for the faction's goodwill, hands them back for a ransom, or lets them go after
/// <see cref="CaptivesBalanceDef.HoldDays"/>. The records are the frame's <see cref="CaptiveRecord"/>s (format v23) held by the player
/// (<see cref="FactionIds.Player"/>) in the player's settlement; a captive is never a resident and never works.
/// </summary>
/// <remarks>
/// <para><b>Taken</b> (<see cref="OnRaidRepelled"/>, called by <see cref="RaidTactics.Finish"/> when a raid is repelled): of the
/// party's fallen fighters that are no engine (<see cref="UnitDef.Engine"/> is null), <see cref="CaptivesBalanceDef.TakeShareStartPermille"/>
/// are taken — the whole part of the share, and one more when a roll on the world seed and the party's number falls below the
/// remainder (no random stream is touched) —, at most what is left below <see cref="CaptivesBalanceDef.MaxCaptives"/> held at once.
/// Each captive's unit is drawn from the fallen by their counts (a roll per captive on the same key), so a captive is of a unit that
/// fell. One <see cref="FactionEventKind.CaptivesTaken"/> per raid that took any.</para>
/// <para><b>Set free</b> (<see cref="CaptiveReleaseCommand"/>): the captive goes home; the relation with its faction gets
/// <see cref="CaptivesBalanceDef.ReleasedReason"/> (+8, fading). Being a positive modifier with an evil faction, it also gives the
/// good factions their <c>friend_of_evil</c> modifier with the player (<see cref="RelationRules.Add(Simulation, int, int, DefId, int)"/>).</para>
/// <para><b>Ransomed</b> (<see cref="CaptiveRansomCommand"/>): the captive's faction buys it back — the owner's decision of 05.11.2026
/// «вернуть за выкуп» and the plan's «золото из казны фракции»: <see cref="CaptivesBalanceDef.RansomGoldPerUnit"/> gold goes from the
/// treasury of the faction's richest settlement that is not destroyed (<see cref="SettlementRecord.Treasury"/>; ties to the lower number)
/// into the player's treasury (<see cref="LedgerFlow.Ransom"/>), and the relation gets <see cref="CaptivesBalanceDef.RansomedReason"/>
/// (+3). Refused while no settlement of the faction holds that much (<see cref="FactionPoor"/>).</para>
/// <para><b>Let go</b> (<see cref="ReleaseExpired"/>, the first tick of every game hour while a captive is held): a captive held
/// <see cref="CaptivesBalanceDef.HoldDays"/> days or longer goes home without any modifier, in number order.</para>
/// <para><b>Upkeep:</b> every captive the player holds eats a resident's ration at the daily meal
/// (<see cref="FoodSupply.DailyNeed"/>: <see cref="EconomyBalanceDef.FoodPerResidentPerDay"/>), but pays no tax and is counted by no
/// other rule of the residents.</para>
/// <para>Captives held by an AI faction (the frame's <see cref="CaptiveRecord.Holder"/> other than the player) are not taken by any
/// rule of wave 6; the rules here neither count nor touch them.</para>
/// </remarks>
public static class CaptiveRules
{
    /// <summary>Refusal of a command: no captive of that number is held by the player.</summary>
    public const string NoCaptive = "no_captive";

    /// <summary>Refusal of the ransom: no settlement of the captive's faction holds the ransom in its treasury.</summary>
    public const string FactionPoor = "faction_poor";

    private const int Permille = 1000;
    private const ulong TakeSalt = 0x4341505449564553UL; // "CAPTIVES"

    /// <summary>The captives the player holds, in number order.</summary>
    public static IEnumerable<CaptiveRecord> Held(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.Captives.Where(c => c.Holder == FactionIds.Player);
    }

    /// <summary>How many captives the player holds; 0 without a world.</summary>
    public static int HeldCount(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? HeldCount(world) : 0;
    }

    private static int HeldCount(GameWorld world)
    {
        int count = 0;
        foreach (CaptiveRecord c in world.Factions.CaptivesList)
        {
            count += c.Holder == FactionIds.Player ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// How many of <paramref name="fallen"/> fallen raiders of party <paramref name="partyId"/> are taken captive before the cap: the whole
    /// part of <see cref="CaptivesBalanceDef.TakeShareStartPermille"/>, plus one when the party's roll falls below the remainder.
    /// </summary>
    public static int ShareOf(Simulation sim, int partyId, int fallen)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long share = (long)Math.Max(0, fallen) * sim.Content.Captives.TakeShareStartPermille;
        long whole = share / Permille;
        long remainder = share % Permille;
        return (int)whole + (remainder > 0 && (long)(Roll(sim, partyId, 0) % Permille) < remainder ? 1 : 0);
    }

    /// <summary>The tick captive <paramref name="captive"/> is let go without a bonus.</summary>
    public static long ReleaseTickOf(Simulation sim, CaptiveRecord captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return captive.TakenTick + ((long)sim.Content.Captives.HoldDays * sim.Calendar.TicksPerDay);
    }

    /// <summary>
    /// The settlement of <paramref name="faction"/> that would pay a ransom of <paramref name="gold"/> now: the richest one not destroyed
    /// (ties to the lower number); false when none holds that much.
    /// </summary>
    public static bool TryGetPayer(GameWorld world, int faction, int gold, out SettlementRecord payer)
    {
        ArgumentNullException.ThrowIfNull(world);
        payer = default;
        bool found = false;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Faction == faction && s.State != SettlementState.Destroyed && s.Treasury >= gold && (!found || s.Treasury > payer.Treasury))
            {
                payer = s;
                found = true;
            }
        }

        return found;
    }

    /// <summary>Why <see cref="CaptiveReleaseCommand"/> on captive <paramref name="captive"/> would be refused now, or null (read only).</summary>
    public static string? WhyNotRelease(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return TryFind(sim, captive, out _) ? null : NoCaptive;
    }

    /// <summary>Why <see cref="CaptiveRansomCommand"/> on captive <paramref name="captive"/> would be refused now, or null (read only).</summary>
    public static string? WhyNotRansom(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!TryFind(sim, captive, out int index))
        {
            return NoCaptive;
        }

        CaptiveRecord c = sim.World!.Factions.CaptivesList[index];
        return TryGetPayer(sim.World, c.Origin, sim.Content.Captives.RansomGoldPerUnit, out _) ? null : FactionPoor;
    }

    /// <summary>
    /// A raid of party <paramref name="party"/> was repelled (see the class remarks): takes its share of the fallen captive; returns how
    /// many were taken.
    /// </summary>
    internal static int OnRaidRepelled(Simulation sim, GameWorld world, PartyRecord party)
    {
        CaptivesBalanceDef rules = sim.Content.Captives;
        var fallen = new List<PartyUnitCount>();
        int total = 0;
        foreach (PartyUnitCount f in party.FallenList)
        {
            if (sim.Content.Get<UnitDef>(f.Unit).Engine is null && f.Count > 0)
            {
                fallen.Add(f);
                total += f.Count;
            }
        }

        int room = rules.MaxCaptives - HeldCount(world);
        int take = Math.Min(Math.Min(room, total), ShareOf(sim, party.Id, total));
        for (int k = 0; k < take; k++)
        {
            int pick = (int)(Roll(sim, party.Id, k + 1) % (ulong)total);
            int at = 0;
            while (pick >= fallen[at].Count)
            {
                pick -= fallen[at].Count;
                at++;
            }

            DefId unit = fallen[at].Unit;
            fallen[at] = fallen[at] with { Count = fallen[at].Count - 1 };
            total--;
            int id = world.Factions.NextCaptiveId++;
            world.Factions.CaptivesList.Add(new CaptiveRecord(id, FactionIds.Player, party.Faction, Buildings.Building.PlayerSettlement, unit, sim.Tick));
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Captive {id} ({unit}) of {faction} is taken from raid {party}",
                LogField.Of("id", id), LogField.Of("unit", sim.Content.Get(unit).Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)),
                LogField.Of("party", party.Id));
        }

        if (take > 0)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.CaptivesTaken, party.Faction, party.Source, string.Empty, take, HeldCount(world),
                CompassDirection.North, 0);
        }

        return Math.Max(0, take);
    }

    /// <summary>Executes <see cref="CaptiveReleaseCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Release(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNotRelease(sim, captive) is { } why)
        {
            Refuse(sim, CaptiveReleaseCommand.KindName, captive, why);
            return;
        }

        CaptiveRecord c = Remove(sim, captive);
        int shift = AddRelation(sim, c, sim.Content.Captives.ReleasedReason);
        sim.World!.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveReleased, c.Origin, 0, sim.Content.Captives.ReleasedReason, shift, c.Id,
            CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Captive {id} of {faction} is set free: relation {shift}",
            LogField.Of("id", c.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, c.Origin)), LogField.Of("shift", shift));
    }

    /// <summary>Executes <see cref="CaptiveRansomCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Ransom(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNotRansom(sim, captive) is { } why)
        {
            Refuse(sim, CaptiveRansomCommand.KindName, captive, why);
            return;
        }

        GameWorld world = sim.World!;
        int gold = sim.Content.Captives.RansomGoldPerUnit;
        CaptiveRecord c = Remove(sim, captive);
        TryGetPayer(world, c.Origin, gold, out SettlementRecord payer);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == payer.Id);
        settlements[index] = payer with { Treasury = payer.Treasury - gold };
        int received = Treasury.Add(sim, gold, LedgerFlow.Ransom);
        int shift = AddRelation(sim, c, sim.Content.Captives.RansomedReason);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveRansomed, c.Origin, payer.Id, sim.Content.Captives.RansomedReason, shift, received,
            CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Captive {id} of {faction} is ransomed by settlement {payer} for {gold} gold",
            LogField.Of("id", c.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, c.Origin)), LogField.Of("payer", payer.Id),
            LogField.Of("gold", received));
    }

    /// <summary>The hourly pass (see the class remarks): lets go every captive held its days, in number order.</summary>
    internal static void ReleaseExpired(Simulation sim, GameWorld world)
    {
        List<CaptiveRecord> captives = world.Factions.CaptivesList;
        for (int i = 0; i < captives.Count; i++)
        {
            CaptiveRecord c = captives[i];
            if (c.Holder != FactionIds.Player || sim.Tick < ReleaseTickOf(sim, c))
            {
                continue;
            }

            captives.RemoveAt(i--);
            int days = (int)((sim.Tick - c.TakenTick) / sim.Calendar.TicksPerDay);
            world.AddFactionEvent(sim.Tick, FactionEventKind.CaptiveLetGo, c.Origin, 0, string.Empty, days, c.Id, CompassDirection.North, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Captive {id} of {faction} is let go after {days} days",
                LogField.Of("id", c.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, c.Origin)), LogField.Of("days", days));
        }
    }

    // The index of the player's captive `captive` in the table; false without a world or such a captive.
    private static bool TryFind(Simulation sim, int captive, out int index)
    {
        index = sim.World is { } world ? world.Factions.CaptivesList.FindIndex(c => c.Id == captive && c.Holder == FactionIds.Player) : -1;
        return index >= 0;
    }

    private static CaptiveRecord Remove(Simulation sim, int captive)
    {
        TryFind(sim, captive, out int index);
        List<CaptiveRecord> captives = sim.World!.Factions.CaptivesList;
        CaptiveRecord c = captives[index];
        captives.RemoveAt(index);
        return c;
    }

    // The modifier of `reasonId` with the captive's faction (about the captive's number); its shift, or 0 when none was added.
    private static int AddRelation(Simulation sim, CaptiveRecord c, string reasonId) =>
        sim.Content.TryGetId(reasonId, out DefId reason) && RelationRules.Add(sim, FactionIds.Player, c.Origin, reason, c.Id)
            ? sim.Content.Get<RelationModifierDef>(reason).Delta
            : 0;

    private static void Refuse(Simulation sim, string kind, int captive, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind} ({captive}) ignored: {why}",
            LogField.Of("kind", kind), LogField.Of("captive", captive), LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, why, -1, -1);
    }

    private static ulong Roll(Simulation sim, int partyId, int k) =>
        SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(TakeSalt ^ SplitMix64.Mix(((ulong)(uint)partyId * SplitMix64.Gamma) ^ ((ulong)(uint)k + 0x632BE59BD9B4E019UL))));
}
