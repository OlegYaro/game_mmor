using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The tribute of an unheld subjugated camp (iteration 2, Б20): it pays <paramref name="TributePermille"/> of its full tribute; a camp without
/// a record pays in full.
/// </summary>
/// <param name="Settlement">The subjugated settlement.</param>
/// <param name="TributePermille">Share of its full tribute it pays, below 1000.</param>
public readonly record struct TributeHold(int Settlement, int TributePermille) : IStateHashable
{
    /// <summary>Writes the settlement and the share.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(TributePermille);
    }
}

/// <summary>
/// The shares of the subjugated camps that are not held (iteration 2, Б20, <see cref="SubjugationRules.PayTribute"/>), by settlement. Part
/// of the <c>factions</c> hash only while one exists (<see cref="FactionTable.WriteState"/>) and saved as its own block (<see cref="Write"/>,
/// <see cref="Read"/>): a tail block of format v25 with the natural default «every subjugated camp pays in full».
/// </summary>
public sealed class TributeHoldState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -391;

    private readonly List<TributeHold> _holds = [];

    /// <summary>The shares below full, by settlement.</summary>
    public IReadOnlyList<TributeHold> Holds => _holds;

    /// <summary>True while every subjugated camp pays in full.</summary>
    public bool IsDefault => _holds.Count == 0;

    /// <summary>Share of its full tribute <paramref name="settlement"/> pays (1000 without a record).</summary>
    public int PermilleOf(int settlement)
    {
        int at = _holds.FindIndex(h => h.Settlement == settlement);
        return at >= 0 ? _holds[at].TributePermille : 1000;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every share; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_holds.Count);
        foreach (TributeHold hold in _holds)
        {
            hold.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<TributeHold>? Write() => IsDefault ? null : [.. _holds];

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into <paramref name="sim"/>'s shares after its faction table is restored; null for none.
    /// Refused, with the shares left empty, when a record names a settlement that is not subjugated, a share outside 0..999, or comes out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<TributeHold>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "tribute holds in a simulation without a world";
        }

        TributeHoldState state = world.Factions.TributeHolds;
        state._holds.Clear();
        int previous = int.MinValue;
        foreach (TributeHold hold in dto ?? [])
        {
            if (!StrategicSettlements.TryGet(world, hold.Settlement, out SettlementRecord camp) || !camp.IsSubjugated || hold.TributePermille is < 0 or >= 1000
                || hold.Settlement <= previous)
            {
                state._holds.Clear();
                return $"tribute hold of settlement {hold.Settlement}: not subjugated, share {hold.TributePermille} or out of order";
            }

            previous = hold.Settlement;
            state._holds.Add(hold);
        }

        return null;
    }

    /// <summary>Sets the share of <paramref name="settlement"/>; 1000 (full) drops its record.</summary>
    internal void Set(int settlement, int permille)
    {
        int at = _holds.FindIndex(h => h.Settlement == settlement);
        if (permille >= 1000)
        {
            if (at >= 0)
            {
                _holds.RemoveAt(at);
            }

            return;
        }

        if (at >= 0)
        {
            _holds[at] = new TributeHold(settlement, permille);
            return;
        }

        int insert = _holds.FindIndex(h => h.Settlement > settlement);
        _holds.Insert(insert < 0 ? _holds.Count : insert, new TributeHold(settlement, permille));
    }
}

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
/// per faction and day. Iteration 2 (Б20, К5): the tribute comes only while the camp is held (<see cref="IsHeld"/>: its faction's relation
/// at least <see cref="SubjugationDef.HoldRelation"/>, or the player's outpost or soldier within <see cref="SubjugationDef.HoldTiles"/> of its
/// center); each day it is not held its share falls by <see cref="SubjugationDef.UnheldDecayPermille"/> of the full tribute
/// (<see cref="TributeHoldState"/>), a held camp pays in full again. A subjugated camp whose relation is below the hold line would join the
/// Great Horde (<see cref="JoinsHorde"/>, wave 4b).</para>
/// <para><b>Territory</b> (iteration 2, Б20, 03_combat_design §16 п. 10): a burnt or subjugated camp no longer holds its land
/// (<see cref="HoldsLand"/>): the player may build there.</para>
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
            total += s.Faction == faction && s.IsSubjugated ? (long)TributeOf(sim.Content, s) * world.Factions.TributeHolds.PermilleOf(s.Id) / 1000 : 0;
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>True while <paramref name="settlement"/> holds its land (iteration 2, Б20): it is neither destroyed nor subjugated.</summary>
    public static bool HoldsLand(SettlementRecord settlement) => settlement.State != SettlementState.Destroyed && !settlement.IsSubjugated;

    /// <summary>
    /// True while the player holds subjugated camp <paramref name="camp"/> (see the class remarks): its faction's relation is at least
    /// <see cref="SubjugationDef.HoldRelation"/>, or an active outpost of the player or a living soldier of the player on the map stands within
    /// <see cref="SubjugationDef.HoldTiles"/> of its center (Chebyshev); always with <see cref="SubjugationDef.HoldTiles"/> 0.
    /// </summary>
    public static bool IsHeld(Simulation sim, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        SubjugationDef rules = sim.Content.Factions.Subjugation;
        if (rules.HoldTiles <= 0 || sim.World is not { } world || RelationRules.Get(sim, FactionIds.Player, camp.Faction) >= rules.HoldRelation)
        {
            return true;
        }

        foreach (Building b in world.Buildings.Values)
        {
            if (b.Settlement == Building.PlayerSettlement && b.State == BuildingState.Active && Outposts.IsOutpost(Construction.DefOf(sim.Content, b))
                && AgentMovement.Distance(b.X, b.Y, camp.X, camp.Y) <= rules.HoldTiles)
            {
                return true;
            }
        }

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].State is ResidentState.Leaving or ResidentState.Travelling || !WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(residents[i].Profession))
                || !CombatRules.IsAlive(sim, owners[i]) || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            if (AgentMovement.Distance(p.TileX, p.TileY, camp.X, camp.Y) <= rules.HoldTiles)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when subjugated settlement <paramref name="settlement"/> would join the Great Horde (iteration 2, Б20, К5): its faction's relation
    /// is below <see cref="SubjugationDef.HoldRelation"/>. The Horde itself is wave 4b's; false for a free or unknown camp.
    /// </summary>
    public static bool JoinsHorde(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && camp.IsSubjugated
            && RelationRules.Get(sim, FactionIds.Player, camp.Faction) < sim.Content.Factions.Subjugation.HoldRelation;
    }

    /// <summary>The gold subjugated <paramref name="settlement"/> pays a day now: its full tribute times its share (iteration 2, Б20); 0 for a free or unknown camp.</summary>
    public static int TributeNow(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && camp.IsSubjugated
            ? (int)((long)TributeOf(sim.Content, camp) * world.Factions.TributeHolds.PermilleOf(settlement) / 1000)
            : 0;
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
        world.Factions.TributeHolds.Set(camp.Id, 1000);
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

            // Iteration 2 (Б20): a held camp pays in full; an unheld one a share falling day by day.
            int share = IsHeld(sim, s) ? 1000 : Math.Max(0, world.Factions.TributeHolds.PermilleOf(s.Id) - sim.Content.Factions.Subjugation.UnheldDecayPermille);
            world.Factions.TributeHolds.Set(s.Id, share);
            long owed = (long)TributeOf(sim.Content, s) * share / 1000;
            if (owed <= 0)
            {
                continue;
            }

            int gold = Treasury.Add(sim, (int)owed, LedgerFlow.Tribute);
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
