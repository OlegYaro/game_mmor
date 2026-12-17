using Core.Buildings;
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
/// «Взять» a faction camp (step 4, wave 4.13, A3-21, P-341; <c>data/balance/factions.json take</c>): the second outcome of the player's raid
/// and campaign beside «Разорить» (<see cref="AssaultMode.Take"/>). It reuses the subjugation of wave 6 — the record's
/// <see cref="SettlementRecord.IsSubjugated"/> and <see cref="SettlementState.Subjugated"/> keep their names — without its hold and decay.
/// </summary>
/// <remarks>
/// <para><b>The hold</b> (<see cref="UpdateHold"/>, called by <see cref="PlunderRules.Update"/> while the raid is engaged): like the plunder —
/// in the first tick in which the camp's garrison has fallen (no melee fighter of it within the layout's
/// <see cref="SettlementTemplateDef.PlunderRadiusTiles"/>) and a member of the raid stands that near the center, the hold starts and ends
/// <see cref="TakeDef.TakeTicks"/> later (<see cref="SettlementRecord.PlunderEndTick"/>, <see cref="FactionEventKind.SubjugationStarted"/>);
/// with nobody of the raid near it starts over.</para>
/// <para><b>Taken</b> (<see cref="Take"/>): at the hold's end (or when the garrison surrenders to the envoys, wave 4.11) what is left of the
/// garrison on the map lays down its arms (<see cref="SettlementMaterializer.StandDown"/>), the relation with the faction gets
/// <see cref="TakeDef.Reason"/> once, the record is taken (<see cref="SettlementRecord.SubjugatedSinceTick"/>) and the raid ends with
/// <see cref="PlunderRules.Subjugated"/>. A taken camp is the player's: it sends no raid, does not grow, is no target, opens its gates, comes onto
/// the map with its buildings only, never joins the Great Horde, and brings <c>combat.json levy.perTakenCamp</c> recruits a week
/// (<see cref="Army.LevyRules"/>).</para>
/// <para><b>Income</b> (<see cref="PayIncome"/>, the first tick of every game day): every camp taken before that tick pays
/// <see cref="IncomeOf"/> gold (<see cref="TakeDef.IncomeGoldPerDayByLevel"/> by its level) in full into the player's treasury
/// (<see cref="LedgerFlow.Tribute"/>), counted in <see cref="SettlementRecord.TributePaid"/>; one <see cref="FactionEventKind.TributePaid"/>
/// per faction and day. There is no hold and no decay any more (the rule of iteration 2, Б20, is gone with its state, marker −391).</para>
/// <para><b>Territory</b> (<see cref="Covers"/>): the player may build within <see cref="TakeDef.TerritoryTiles"/> of a taken camp's center,
/// as within an outpost's disc; a taken or burnt camp no longer holds its land (<see cref="HoldsLand"/>).</para>
/// <para><b>The answer</b> (<see cref="RaidDecision.ScheduleRetake"/>): the faction plans a retaliation from the taken camp
/// <see cref="TakeDef.RetakeMinDays"/>…<see cref="TakeDef.RetakeMaxDays"/> days ahead (the day by a hash roll, no stream), as strong as any
/// retaliation (<see cref="RaidBalanceDef.RetaliationPermille"/>). It comes to the player's town; when it ends and was not repelled the camp is
/// its faction's again (<see cref="OnRetaliationEnd"/>, <see cref="FactionEventKind.CampRetaken"/>), else it stays
/// (<see cref="FactionEventKind.RetakeRepelled"/>). The fight at the outpost itself is the open question AX84.</para>
/// <para><b>Release</b> (<see cref="ReleaseCampCommand"/>, <see cref="WhyNotRelease"/>, when <see cref="TakeDef.ReleaseCampAllowed"/>): the camp
/// is free again, pays no more, its planned retake is called off, and the relation stays as it is.</para>
/// <para>Integers only; the one roll is a hash of the seed.</para>
/// </remarks>
public static class TakeRules
{
    /// <summary>Refusal of the release: the data do not allow releasing a camp.</summary>
    public const string ReleaseOff = "release_off";

    /// <summary>Refusal of the release: the settlement is not taken.</summary>
    public const string NotTaken = "not_taken";

    /// <summary>Refusal of the aim «take» (step 3b, wave 3б.8, P-313): a raid's stand is no camp — it is only plundered.</summary>
    public const string StandNotTaken = "stand_not_taken";

    // Salt of the retake's day roll (an odd constant of its own).
    private const ulong RetakeSalt = 0x7A3C5E1F9B2D4C87UL;

    /// <summary>Why settlement <paramref name="settlement"/> cannot be the aim of a take (a refusal reason), or null when it can.</summary>
    public static string? WhyNotTake(SettlementRecord settlement) => settlement.IsStand ? StandNotTaken : null;

    /// <summary>The gold settlement <paramref name="settlement"/> pays a day while taken (by its level; the last entry for a higher one).</summary>
    public static int IncomeOf(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<int> byLevel = content.Factions.Take.IncomeGoldPerDayByLevel;
        return byLevel[Math.Clamp(settlement.Level, 0, byLevel.Count - 1)];
    }

    /// <summary>The gold the taken settlements of <paramref name="faction"/> pay a day; 0 without a world or such a settlement.</summary>
    public static int IncomePerDay(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long total = 0;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            total += s.Faction == faction && s.IsSubjugated ? IncomeOf(sim.Content, s) : 0;
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>The gold taken <paramref name="settlement"/> pays a day; 0 for a free or unknown camp.</summary>
    public static int IncomeNow(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && camp.IsSubjugated
            ? IncomeOf(sim.Content, camp)
            : 0;
    }

    /// <summary>True while <paramref name="settlement"/> holds its land (iteration 2, Б20): it is neither destroyed nor taken.</summary>
    public static bool HoldsLand(SettlementRecord settlement) => settlement.State != SettlementState.Destroyed && !settlement.IsSubjugated;

    /// <summary>
    /// True when the <paramref name="width"/> × <paramref name="height"/> area at (<paramref name="x"/>, <paramref name="y"/>) lies wholly within
    /// <see cref="TakeDef.TerritoryTiles"/> of a taken camp's center: the player's land there (see the class remarks). False with 0 tiles.
    /// </summary>
    public static bool Covers(Simulation sim, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int radius = sim.Content.Factions.Take.TerritoryTiles;
        if (radius <= 0 || sim.World is not { } world)
        {
            return false;
        }

        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.IsSubjugated && new Territory(s.X, s.Y, radius).ContainsArea(x, y, width, height))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while a retaliation of the faction of taken camp <paramref name="settlement"/> to win it back is planned or on its way.</summary>
    public static bool RetakeComing(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind == PartyKind.Retaliation && party.Source == settlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The tick the planned retake of taken camp <paramref name="settlement"/> is decided, or <see cref="FactionTable.Never"/> without one.</summary>
    public static long RetakeTick(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind == PartyKind.Retaliation && party.Source == settlement && party.State == PartyState.Scheduled)
            {
                return party.DecisionTick;
            }
        }

        return FactionTable.Never;
    }

    /// <summary>
    /// Why <see cref="ReleaseCampCommand"/> on settlement <paramref name="settlement"/> would be refused now, or null (read only; the game
    /// greys its button out and tells why).
    /// </summary>
    public static string? WhyNotRelease(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!sim.Content.Factions.Take.ReleaseCampAllowed)
        {
            return ReleaseOff;
        }

        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp))
        {
            return PlayerRaidRules.NoSettlement;
        }

        return camp.IsSubjugated ? null : NotTaken;
    }

    /// <summary>Executes <see cref="ReleaseCampCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Release(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNotRelease(sim, settlement) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind} ({settlement}) ignored: {why}",
                LogField.Of("kind", ReleaseCampCommand.KindName), LogField.Of("settlement", settlement), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, ReleaseCampCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        SettlementRecord camp = Free(world, settlement);
        world.Factions.PartiesList.RemoveAll(p => p.Kind == PartyKind.Retaliation && p.Source == settlement && p.State == PartyState.Scheduled);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CampReleased, camp.Faction, camp.Id, string.Empty, 0, camp.TributePaid, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Settlement {id} of {faction} is released after paying {gold} gold",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, camp.Faction)), LogField.Of("gold", camp.TributePaid));
    }

    /// <summary>
    /// The hold of the engaged raid on settlement index <paramref name="index"/> that aims to take it (see the class remarks; the camp is on the
    /// map and has a layout).
    /// </summary>
    internal static void UpdateHold(Simulation sim, GameWorld world, int index, SettlementTemplateDef template, List<EntityId> members)
    {
        SettlementRecord camp = world.Factions.SettlementsList[index];
        if (camp.IsStand)
        {
            return; // step 3b, wave 3б.8: a raid's stand is never taken (wave 3б.9 refuses the aim)
        }

        bool near = PlunderRules.AnyWithin(sim, members, camp, template.PlunderRadiusTiles);
        if (camp.PlunderEndTick == FactionTable.Never)
        {
            if (near && !PlunderRules.GarrisonHolds(sim, world, camp, template.PlunderRadiusTiles))
            {
                long end = sim.Tick + (ChiefHallRules.HoldIsOver(sim, world, camp) ? 0 : sim.Content.Factions.Take.TakeTicks); // step 4, wave 4.14
                world.Factions.SettlementsList[index] = camp with { PlunderEndTick = end };
                world.AddFactionEvent(sim.Tick, FactionEventKind.SubjugationStarted, camp.Faction, camp.Id, string.Empty, 0, 0, CompassDirection.North, end);
                sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The garrison of settlement {id} has fallen: the hold ends at tick {end}",
                    LogField.Of("id", camp.Id), LogField.Of("end", end));
            }

            return;
        }

        if (!near)
        {
            world.Factions.SettlementsList[index] = camp with { PlunderEndTick = FactionTable.Never };
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Nobody of the raid is at settlement {id}: the hold stops", LogField.Of("id", camp.Id));
            return;
        }

        if (sim.Tick >= camp.PlunderEndTick)
        {
            Take(sim, world, index);
            PlayerRaidRules.End(sim, world, PlunderRules.Subjugated);
        }
    }

    /// <summary>The day's income (see the class remarks): called in the first tick of every game day; nothing without a taken camp.</summary>
    internal static void PayIncome(Simulation sim, GameWorld world)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        var paid = new SortedDictionary<byte, (long Gold, int Camps, int Settlement)>();
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (!s.IsSubjugated || s.SubjugatedSinceTick >= sim.Tick)
            {
                continue;
            }

            int owed = IncomeOf(sim.Content, s);
            if (owed <= 0)
            {
                continue;
            }

            int gold = Treasury.Add(sim, owed, LedgerFlow.Tribute);
            settlements[i] = s with { TributePaid = (int)Math.Min(int.MaxValue, (long)s.TributePaid + gold) };
            (long sum, int camps, _) = paid.GetValueOrDefault(s.Faction);
            paid[s.Faction] = (sum + gold, camps + 1, camps == 0 ? s.Id : 0);
        }

        foreach ((byte faction, (long gold, int camps, int settlement)) in paid)
        {
            int total = (int)Math.Min(int.MaxValue, gold);
            world.AddFactionEvent(sim.Tick, FactionEventKind.TributePaid, faction, settlement, string.Empty, total, camps, CompassDirection.North, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "{camps} taken settlements of {faction} bring {gold} gold",
                LogField.Of("camps", camps), LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("gold", total));
        }
    }

    /// <summary>
    /// A raid ended (<see cref="RaidTactics"/>): a retaliation from a taken camp that was not repelled wins it back for its faction; a repelled one
    /// leaves it the player's (see the class remarks). Nothing for any other party.
    /// </summary>
    internal static void OnRetaliationEnd(Simulation sim, GameWorld world, PartyRecord party, bool repelled)
    {
        if (party.Kind != PartyKind.Retaliation || !StrategicSettlements.TryGet(world, party.Source, out SettlementRecord camp) || !camp.IsSubjugated)
        {
            return;
        }

        if (repelled)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.RetakeRepelled, camp.Faction, camp.Id, string.Empty, 0, 0, CompassDirection.North, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The retake of settlement {id} is repelled: it stays the player's", LogField.Of("id", camp.Id));
            return;
        }

        if (PlayerRaidRules.IsTargeted(world, camp.Id))
        {
            PlayerRaidRules.End(sim, world, PlayerRaidRules.Gone);
        }

        camp = Free(world, camp.Id);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CampRetaken, camp.Faction, camp.Id, string.Empty, camp.TributePaid, 0, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Settlement {id} of {faction} is won back by its faction after paying {gold} gold",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, camp.Faction)), LogField.Of("gold", camp.TributePaid));
    }

    /// <summary>
    /// The day the retake of camp <paramref name="settlement"/> taken at <paramref name="tick"/> is decided: <see cref="TakeDef.RetakeMinDays"/>…
    /// <see cref="TakeDef.RetakeMaxDays"/> days on, uniform in ticks by a hash of the seed, the camp and the tick (no stream is drawn).
    /// </summary>
    public static long RetakeDelay(Simulation sim, int settlement, long tick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TakeDef rules = sim.Content.Factions.Take;
        long ticksPerDay = sim.Calendar.TicksPerDay;
        long min = rules.RetakeMinDays * ticksPerDay;
        long span = ((long)(rules.RetakeMaxDays - rules.RetakeMinDays) * ticksPerDay) + 1;
        ulong roll = SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(RetakeSalt ^ SplitMix64.Mix(((ulong)(uint)settlement * SplitMix64.Gamma) ^ (ulong)tick)));
        return min + (long)(roll % (ulong)span);
    }

    // The hold is over (or, step 4 wave 4.11, the garrison surrendered to the envoys): the garrison lays down its arms, the relation mark once, the
    // camp is taken, and its faction plans to win it back.
    internal static void Take(Simulation sim, GameWorld world, int index)
    {
        ContentCatalog content = sim.Content;
        ChiefHallRules.OnFell(sim, world, world.Factions.SettlementsList[index].Id); // step 4, wave 4.14 (A3-33): the hall is won first
        int laidDown = SettlementMaterializer.StandDown(sim, world, index);
        SettlementRecord camp = world.Factions.SettlementsList[index];
        Heroes.WarTrophyRules.OnCampFell(sim, world, camp); // step 4, wave 4.18 (A3-30): the camp's banner in the hall
        string reasonId = content.Factions.Take.Reason;
        int shift = 0;
        if (content.TryGetId(reasonId, out DefId reason) && RelationRules.Add(sim, FactionIds.Player, camp.Faction, reason, camp.Id))
        {
            shift = content.Get<RelationModifierDef>(reason).Delta;
        }

        world.Factions.SettlementsList[index] = camp with
        {
            SubjugatedSinceTick = sim.Tick,
            TributePaid = 0,
            StateUntilTick = FactionTable.Never,
            AssaultMode = AssaultMode.None,
            PlunderEndTick = FactionTable.Never,
        };
        int income = IncomeOf(content, camp);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CampSubjugated, camp.Faction, camp.Id, reasonId, shift, income, CompassDirection.North, 0);
        AbductionRules.OnHolderTaken(sim, world, camp.Id); // step 3b, wave 3б.11 (A2-19): who they held comes home
        if (RaidDecision.ScheduleRetake(sim, camp.Faction, camp.Id) is var at && at != FactionTable.Never)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.RetakePlanned, camp.Faction, camp.Id, string.Empty, 0, 0, CompassDirection.North, at);
        }

        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory,
            "Settlement {id} of {faction} is taken: {laid} fighters lay down their arms, it brings {income} gold a day",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(content, camp.Faction)), LogField.Of("laid", laidDown),
            LogField.Of("income", income));
        Heroes.PartyRules.OnCampSubjugated(sim); // wave 6: milestones of the goal (camp_subjugated, camps_all_pacified)
    }

    // The camp is free again (released or won back): strategic off the map, still active on it; it pays no more.
    private static SettlementRecord Free(GameWorld world, int settlement)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == settlement);
        SettlementRecord camp = settlements[index];
        settlements[index] = camp with
        {
            State = camp.State == SettlementState.Subjugated ? SettlementState.Strategic : camp.State,
            SubjugatedSinceTick = FactionTable.Never,
            TributePaid = 0,
        };
        return camp;
    }
}
