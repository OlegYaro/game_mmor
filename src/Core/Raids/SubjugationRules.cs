using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Subjugating a faction camp (wave 6, plan «живой мир» п. 1; <c>data/balance/factions.json subjugation</c>): the third aim of the
/// player's raid and campaign beside the plunder and the burning (<see cref="AssaultMode.Subjugate"/>), the daily tribute of a
/// subjugated camp and its release.
/// </summary>
/// <remarks>
/// <para><b>The hold</b> (<see cref="UpdateHold"/>, called by <see cref="PlunderRules.Update"/> while the raid is engaged): like the
/// plunder — in the first tick in which the camp's garrison has fallen (no melee fighter of it within the layout's
/// <see cref="SettlementTemplateDef.PlunderRadiusTiles"/>) and a member of the raid stands that near the center, the hold starts and ends
/// <see cref="SubjugationDef.SubjugateTicks"/> later (<see cref="SettlementRecord.PlunderEndTick"/>,
/// <see cref="FactionEventKind.SubjugationStarted"/>); with nobody of the raid near it starts over.</para>
/// <para><b>Subjugated</b>: at the hold's end what is left of the garrison on the map lays down its arms
/// (<see cref="SettlementMaterializer.StandDown"/>: the survivors' points back to the record, they and the peaceful figures leave the
/// map, the buildings stay), the relation with the faction gets <see cref="SubjugationDef.Reason"/> once (−20), the record is
/// subjugated (<see cref="SettlementRecord.SubjugatedSinceTick"/>; a timed plunder recovery is dropped) and the raid ends with
/// <see cref="PlunderRules.Subjugated"/> (a campaign turns home with <see cref="CampaignOutcome.Subjugated"/>). A subjugated camp sends
/// no raid (only strategic camps do, and a faction whose every camp is subjugated or destroyed decides none), does not grow (level,
/// might, garrison and treasury stand still), is no target of a raid or a campaign (<see cref="PlayerRaidRules.SubjugatedTarget"/>), opens
/// its gates to the player, cannot be razed, and comes onto the map with its buildings only — nothing of it fights.</para>
/// <para><b>Tribute</b> (<see cref="PayTribute"/>, the first tick of every game day): every camp subjugated before that tick pays
/// <see cref="TributeOf"/> gold (<see cref="SubjugationDef.TributeGoldPerDayByLevel"/> by its level) into the player's treasury
/// (<see cref="LedgerFlow.Tribute"/>), counted in <see cref="SettlementRecord.TributePaid"/>; one <see cref="FactionEventKind.TributePaid"/>
/// per faction and day.</para>
/// <para><b>Release</b> (<see cref="ReleaseCampCommand"/>, <see cref="WhyNotRelease"/>, when <see cref="SubjugationDef.ReleaseCampAllowed"/>):
/// the camp is free again — strategic off the map, still active on it (its warriors come back at its next materialization) —, it
/// pays no more, and the relation stays as it is.</para>
/// <para>The faction state's <see cref="FactionState.TributePerDay"/> is the frame of the tribute the player pays a faction (К16) and is
/// not used here: a subjugated camp's tribute follows from its level. Integers only, nothing rolls.</para>
/// </remarks>
public static class SubjugationRules
{
    /// <summary>Refusal of the release: the data do not allow releasing a camp.</summary>
    public const string ReleaseOff = "release_off";

    /// <summary>Refusal of the release: the settlement is not subjugated.</summary>
    public const string NotSubjugated = "not_subjugated";

    /// <summary>The gold settlement <paramref name="settlement"/> pays a day while subjugated (by its level; the last entry for a higher one).</summary>
    public static int TributeOf(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        IReadOnlyList<int> byLevel = content.Factions.Subjugation.TributeGoldPerDayByLevel;
        return byLevel[Math.Clamp(settlement.Level, 0, byLevel.Count - 1)];
    }

    /// <summary>The gold the subjugated settlements of <paramref name="faction"/> pay a day now; 0 without a world or such a settlement.</summary>
    public static int TributePerDay(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long total = 0;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            total += s.Faction == faction && s.IsSubjugated ? TributeOf(sim.Content, s) : 0;
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>
    /// Why <see cref="ReleaseCampCommand"/> on settlement <paramref name="settlement"/> would be refused now, or null (read only; the game
    /// greys its button out and tells why).
    /// </summary>
    public static string? WhyNotRelease(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!sim.Content.Factions.Subjugation.ReleaseCampAllowed)
        {
            return ReleaseOff;
        }

        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp))
        {
            return PlayerRaidRules.NoSettlement;
        }

        return camp.IsSubjugated ? null : NotSubjugated;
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
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == settlement);
        SettlementRecord camp = settlements[index];
        settlements[index] = camp with
        {
            State = camp.State == SettlementState.Subjugated ? SettlementState.Strategic : camp.State,
            SubjugatedSinceTick = FactionTable.Never,
            TributePaid = 0,
        };
        world.AddFactionEvent(sim.Tick, FactionEventKind.CampReleased, camp.Faction, camp.Id, string.Empty, 0, camp.TributePaid, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Settlement {id} of {faction} is released after paying {gold} gold",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, camp.Faction)), LogField.Of("gold", camp.TributePaid));
    }

    /// <summary>
    /// The hold of the engaged raid on settlement index <paramref name="index"/> that aims to subjugate it (see the class remarks; the
    /// camp is on the map and has a layout).
    /// </summary>
    internal static void UpdateHold(Simulation sim, GameWorld world, int index, SettlementTemplateDef template, List<EntityId> members)
    {
        SettlementRecord camp = world.Factions.SettlementsList[index];
        bool near = PlunderRules.AnyWithin(sim, members, camp, template.PlunderRadiusTiles);
        if (camp.PlunderEndTick == FactionTable.Never)
        {
            if (near && !PlunderRules.GarrisonHolds(sim, world, camp, template.PlunderRadiusTiles))
            {
                long end = sim.Tick + sim.Content.Factions.Subjugation.SubjugateTicks;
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
            Subjugate(sim, world, index);
            PlayerRaidRules.End(sim, world, PlunderRules.Subjugated);
        }
    }

    /// <summary>
    /// The day's tribute (see the class remarks): called in the first tick of every game day; nothing without a subjugated camp.
    /// </summary>
    internal static void PayTribute(Simulation sim, GameWorld world)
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

            int gold = Treasury.Add(sim, TributeOf(sim.Content, s), LedgerFlow.Tribute);
            settlements[i] = s with { TributePaid = (int)Math.Min(int.MaxValue, (long)s.TributePaid + gold) };
            (long sum, int camps, _) = paid.GetValueOrDefault(s.Faction);
            paid[s.Faction] = (sum + gold, camps + 1, camps == 0 ? s.Id : 0);
        }

        foreach ((byte faction, (long gold, int camps, int settlement)) in paid)
        {
            int total = (int)Math.Min(int.MaxValue, gold);
            world.AddFactionEvent(sim.Tick, FactionEventKind.TributePaid, faction, settlement, string.Empty, total, camps, CompassDirection.North, 0);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "{camps} subjugated settlements of {faction} pay {gold} gold of tribute",
                LogField.Of("camps", camps), LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("gold", total));
        }
    }

    // The hold is over: the garrison lays down its arms, −20 once, the camp is subjugated.
    private static void Subjugate(Simulation sim, GameWorld world, int index)
    {
        ContentCatalog content = sim.Content;
        int laidDown = SettlementMaterializer.StandDown(sim, world, index);
        SettlementRecord camp = world.Factions.SettlementsList[index];
        string reasonId = content.Factions.Subjugation.Reason;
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
        int tribute = TributeOf(content, camp);
        world.AddFactionEvent(sim.Tick, FactionEventKind.CampSubjugated, camp.Faction, camp.Id, reasonId, shift, tribute, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory,
            "Settlement {id} of {faction} is subjugated: {laid} fighters lay down their arms, it pays {tribute} gold a day",
            LogField.Of("id", camp.Id), LogField.Of("faction", FactionIds.NameOf(content, camp.Faction)), LogField.Of("laid", laidDown),
            LogField.Of("tribute", tribute));
        Heroes.PartyRules.OnCampSubjugated(sim); // wave 6: milestones of the goal (camp_subjugated, camps_all_pacified)
    }
}
