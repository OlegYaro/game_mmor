using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Heroes;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// The final «Великая орда» (wave 4b, Г7, AR3; 05_progression §4.4 and §9 п. 8, 11; <c>data/balance/chief.json horde</c>, <see cref="HordeDef"/>).
/// State in <see cref="HordeState"/>.
/// </summary>
/// <remarks>
/// <para><b>Declaration</b> (the first tick of a game hour, from day <see cref="HordeDef.MinDay"/>, while no Horde is declared or beaten, the
/// party is not lost and its difficulty has raids — step 2 wave 2.5: a peaceful party plays no act of the war, <see cref="PartyRules.HasRaids"/>): the chief of the first AI faction (by number) that raids, whose relation to the player is at most
/// <see cref="HordeDef.DeclareRelationAtMost"/>, that has no party against the player and no raid cooldown, and that holds a free stronghold
/// (a settlement of its race's last level, neither destroyed, subjugated nor plundered; the lowest number), declares it when he is roused: his
/// anger reached this cycle's threshold, or the stronghold's might reached its level's, or his scouts saw stone walls at the player's town
/// («the chief saw the castle»; the player's town hall III matters only this way). The letter comes then (<see cref="ChiefEventKind.HordeDeclared"/>);
/// it marches <see cref="HordeDef.WarnDays"/> days later.</para>
/// <para><b>Who joins</b> (<see cref="Joiners"/>): the chief's camps that are not destroyed and not on the map, the free ones and the
/// subjugated ones that are not held (<see cref="SubjugationRules.IsHeld"/>) while the relation is below
/// <see cref="HordeDef.SubjectRelationBelow"/>. Each sends <see cref="HordeDef.GarrisonSharePermille"/> of its garrison.</para>
/// <para><b>March</b> (the first hour at or after the march tick, the stronghold off the map): the shares make the Horde's points; it is composed
/// like a raid of the stronghold's level (its engines by the plan, <see cref="RaidParty.Compose"/>) but with at most <see cref="HordeDef.Cap"/>
/// fighters, each joiner gives what was spent in proportion to its share, and the party marches on the town from the stronghold with the raids'
/// warning. A stronghold destroyed or subjugated before calls it off.</para>
/// <para><b>Outcome</b> (every tick while it marches): the party ending with its fallen at the raids' retreat line, or gone, is beaten off: the
/// stronghold loses <see cref="HordeDef.WeakenPermille"/> of its garrison and does not grow back for <see cref="HordeDef.WeakenDays"/> days, the
/// milestones of the arc are counted (<see cref="PartyRules.OnHordeBeaten"/>), and no Horde comes again. A party that went home before is not
/// beaten off: the soft defeat (<see cref="PartyRules.OnHordeNotBeaten"/>, the setback of <see cref="ChiefBalanceDef.Defeat"/>, the party goes
/// on), and a chief may declare again.</para>
/// <para>Integers only; nothing rolls here (the composition rolls in the <c>factions</c> stream like any raid's).</para>
/// </remarks>
public static class HordeRules
{
    /// <summary>Log category of the Horde.</summary>
    public const string LogCategory = "horde";

    private const int Permille = 1000;

    /// <summary>The Horde's stage (<see cref="HordeStage.None"/> without a world).</summary>
    public static HordeStage Stage(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Factions.Horde.Stage ?? HordeStage.None;
    }

    /// <summary>True once the Horde was beaten off.</summary>
    public static bool IsBeaten(Simulation sim) => Stage(sim) == HordeStage.Beaten;

    /// <summary>True once the Horde was beaten off and the stronghold of its chief is destroyed or subjugated.</summary>
    public static bool StrongholdTaken(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Factions.Horde.Stage == HordeStage.Beaten
            && StrategicSettlements.TryGet(world, world.Factions.Horde.Stronghold, out SettlementRecord s) && (s.State == SettlementState.Destroyed || s.IsSubjugated);
    }

    /// <summary>
    /// How far the declared Horde is from its march, in thousandths (the readiness bar around the stronghold); 0 without a declared Horde,
    /// 1000 once it marches or was beaten.
    /// </summary>
    public static int ReadinessPermille(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        HordeState horde = world.Factions.Horde;
        return horde.Stage switch
        {
            HordeStage.Declared when horde.MarchTick > horde.DeclaredTick =>
                (int)Math.Clamp((sim.Tick - horde.DeclaredTick) * Permille / (horde.MarchTick - horde.DeclaredTick), 0, Permille),
            HordeStage.Declared or HordeStage.Marching or HordeStage.Beaten => Permille,
            _ => 0,
        };
    }

    /// <summary>
    /// The settlements of <paramref name="faction"/> that join its chief's Horde now (see the class remarks), by number; empty without a world or
    /// the Horde's rules.
    /// </summary>
    public static IReadOnlyList<int> Joiners(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var joiners = new List<int>();
        if (sim.World is not { } world || sim.Content.Chief.Horde is not { } rules)
        {
            return joiners;
        }

        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (Joins(sim, rules, faction, s))
            {
                joiners.Add(s.Id);
            }
        }

        return joiners;
    }

    /// <summary>The raid points the joiners of <paramref name="faction"/> would send now: each its share of its garrison, summed.</summary>
    public static int Points(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Chief.Horde is not { } rules)
        {
            return 0;
        }

        long points = 0;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            points += Joins(sim, rules, faction, s) ? ShareOf(rules, s) : 0;
        }

        return (int)Math.Min(int.MaxValue, points);
    }

    /// <summary>
    /// The Horde's part of the <c>factions</c> system, every tick before the strategic layer moves the parties: in the first tick of a game hour
    /// the declaration, the march and the stronghold's weakness; in every tick the outcome of the marching Horde. Nothing without the Horde's rules
    /// or before the table is set up.
    /// </summary>
    internal static void Tick(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Chief.Horde is not { } rules || !world.Factions.IsSetUp)
        {
            return;
        }

        HordeState horde = world.Factions.Horde;
        bool hour = sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) == sim.Tick;
        switch (horde.Stage)
        {
            case HordeStage.None when hour && world.Chief.Outcome != PartyRules.Defeat:
                TryDeclare(sim, world, rules);
                break;
            case HordeStage.Declared when hour:
                TryMarch(sim, world, rules);
                break;
            case HordeStage.Marching:
                Watch(sim, world, rules);
                break;
            case HordeStage.Beaten when hour && sim.Tick < horde.WeakUntilTick:
                KeepWeak(world, horde);
                break;
        }
    }

    private static void TryDeclare(Simulation sim, GameWorld world, HordeDef rules)
    {
        if (sim.Now.Day < rules.MinDay || !PartyRules.HasRaids(sim))
        {
            return;
        }

        FactionTable table = world.Factions;
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(sim.Content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(sim.Content, faction);
            FactionState state = table.States.FirstOrDefault(s => s.Faction == faction);
            if (!race.Raids || state.Faction != faction || RelationRules.Get(sim, FactionIds.Player, faction) > rules.DeclareRelationAtMost
                || state.CooldownUntilTick > sim.Tick || table.Parties.Any(p => p.Faction == faction && p.Target == Building.PlayerSettlement)
                || StrongholdOf(world, race, faction) is not { } stronghold || !Roused(sim, world, race, state, stronghold))
            {
                continue;
            }

            long march = sim.Tick + ((long)rules.WarnDays * sim.Calendar.TicksPerDay);
            table.Horde.Declare((byte)faction, stronghold.Id, sim.Tick, march);
            world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeDeclared, race.Id, stronghold.Id.ToString(CultureInfo.InvariantCulture), rules.WarnDays);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The chief of {faction} declares the Great Horde from settlement {stronghold}: it marches at tick {march}",
                LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("stronghold", stronghold.Id), LogField.Of("march", march));
            return;
        }
    }

    // The faction's free stronghold of the lowest number: a settlement of its race's last level, neither destroyed, subjugated nor plundered.
    private static SettlementRecord? StrongholdOf(GameWorld world, RaceDef race, int faction)
    {
        int top = race.SettlementLevels.Count - 1;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Faction == faction && s.Level == top && s.State is SettlementState.Strategic or SettlementState.Active && !s.IsSubjugated)
            {
                return s;
            }
        }

        return null;
    }

    // The chief is roused: his anger reached the cycle's threshold, or the stronghold's might reached its level's, or his scouts saw stone walls.
    private static bool Roused(Simulation sim, GameWorld world, RaceDef race, FactionState state, SettlementRecord stronghold) =>
        (state.CycleThreshold != FactionTable.NoThreshold && state.Anger >= state.CycleThreshold)
        || stronghold.Might >= race.SettlementLevels[stronghold.Level].Might
        || (world.Factions.Intel.TryGet(state.Faction, Building.PlayerSettlement, out IntelRecord intel) && CampGrowth.SignalHolds(CampGrowth.StoneWallsSignal, intel));

    private static void TryMarch(Simulation sim, GameWorld world, HordeDef rules)
    {
        HordeState horde = world.Factions.Horde;
        if (!StrategicSettlements.TryGet(world, horde.Stronghold, out SettlementRecord stronghold) || stronghold.State == SettlementState.Destroyed || stronghold.IsSubjugated)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The Great Horde is called off: its stronghold {stronghold} fell", LogField.Of("stronghold", horde.Stronghold));
            horde.CallOff();
            return;
        }

        if (sim.Tick < horde.MarchTick || stronghold.State == SettlementState.Active || RaidDecision.RaidUnderway(world))
        {
            return; // not yet, the stronghold is on the map, or (stream 7-F) a raid is on its way: one raid at a time; the next hour
        }

        int entry = RaidParty.FindEntryTile(sim, world, stronghold.X, stronghold.Y);
        if (entry < 0)
        {
            return;
        }

        ContentCatalog content = sim.Content;
        RaceDef race = FactionIds.RaceOf(content, horde.Faction);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        long points = 0;
        foreach (SettlementRecord s in settlements)
        {
            points += Joins(sim, rules, horde.Faction, s) ? ShareOf(rules, s) : 0;
        }

        List<PartyUnitCount> composition = RaidParty.Compose(sim, race, stronghold.Level, (int)Math.Min(int.MaxValue, points),
            Siege.Assault.AssaultFronts.HasWholeGate(world, Building.PlayerSettlement), stronghold.Id, rules.Cap);
        if (composition.Count == 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The Great Horde is called off: no unit fits {points} points", LogField.Of("points", points));
            horde.CallOff();
            return;
        }

        // Each joiner gives what was spent in proportion to its share (the cap leaves the rest at home).
        int spent = RaidParty.PointsOf(content, composition);
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (Joins(sim, rules, horde.Faction, s))
            {
                long given = Math.Min(s.Garrison, (long)ShareOf(rules, s) * spent / Math.Max(1, points));
                settlements[i] = s with { Garrison = (int)(s.Garrison - given) };
            }
        }

        RaidBalanceDef raids = content.Raids;
        long now = sim.Tick;
        long warning = Math.Max(raids.WarningTicks, CampaignRules.AwayWarnTicks(sim));
        long arrive = Math.Max(now + RaidParty.TravelTicks(sim, world, stronghold.Id, entry), now + warning);
        long lastEnd = world.Factions.States.Count == 0 ? FactionTable.Never : world.Factions.States.Max(s => s.LastRaidEndTick);
        if (lastEnd != FactionTable.Never)
        {
            arrive = Math.Max(arrive, lastEnd + raids.MinArrivalGapTicks);
        }

        FactionTable table = world.Factions;
        int id = table.NextPartyId++;
        int fighters = RaidParty.CountOf(composition);
        table.PartiesList.Add(new PartyRecord(id, horde.Faction, PartyKind.Raid, stronghold.Id, Building.PlayerSettlement, spent, composition, PartyState.Marching,
            now, now, arrive, arrive - warning, entry, 0, FactionTable.Never));
        horde.March(id, fighters);
        world.AddChiefEvent(now, ChiefEventKind.HordeMarched, race.Id, stronghold.Id.ToString(CultureInfo.InvariantCulture), fighters);
        sim.Log.Write(now, LogLevel.Warning, LogCategory, "The Great Horde of {faction} marches ({id}): {fighters} fighters, {points} points; arrives at tick {arrive}",
            LogField.Of("faction", FactionIds.NameOf(content, horde.Faction)), LogField.Of("id", id), LogField.Of("fighters", fighters), LogField.Of("points", spent),
            LogField.Of("arrive", arrive));
    }

    /// <summary>
    /// Stream 7-F: party <paramref name="party"/> ends without a fighter ever standing on the map (<see cref="PartyRecord.InitialCount"/> 0).
    /// When it is the marching Horde's, the Horde is called off like one whose stronghold fell before the march: neither beaten off nor
    /// failed, no milestone. A party wiped out on the map is removed too, and <see cref="Watch"/> books it as beaten off.
    /// </summary>
    internal static void OnPartyVanished(Simulation sim, GameWorld world, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        HordeState horde = world.Factions.Horde;
        if (horde.Stage != HordeStage.Marching || horde.Party != party)
        {
            return;
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The Great Horde is called off: its party {id} came with no fighter", LogField.Of("id", party));
        horde.CallOff();
    }

    // The marching Horde's party: once it is home-bound or gone (wiped out on the map), it was beaten off or not.
    private static void Watch(Simulation sim, GameWorld world, HordeDef rules)
    {
        HordeState horde = world.Factions.Horde;
        List<PartyRecord> parties = world.Factions.PartiesList;
        int at = parties.FindIndex(p => p.Id == horde.Party);
        if (at >= 0 && parties[at].State != PartyState.Returning)
        {
            return;
        }

        RaceDef race = FactionIds.RaceOf(sim.Content, horde.Faction);
        if (at >= 0 && !Repelled(sim.Content.Raids, parties[at]))
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The Great Horde of {faction} was not beaten off",
                LogField.Of("faction", FactionIds.NameOf(sim.Content, horde.Faction)));
            horde.Fail();
            world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeNotBeaten, race.Id, string.Empty, horde.Failed);
            PartyRules.OnHordeNotBeaten(sim);
            return;
        }

        // Beaten off: the stronghold loses its share and stays weak for the days of the rules.
        long until = sim.Tick + ((long)rules.WeakenDays * sim.Calendar.TicksPerDay);
        int weak = 0;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.Id == horde.Stronghold && s.State != SettlementState.Destroyed)
            {
                weak = (int)((long)s.Garrison * (Permille - rules.WeakenPermille) / Permille);
                settlements[i] = s with { Garrison = weak };
            }
        }

        horde.Beat(sim.Tick, weak, until);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.HordeBeaten, race.Id, horde.Stronghold.ToString(CultureInfo.InvariantCulture), rules.WeakenDays);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The Great Horde is beaten off: stronghold {stronghold} weakened to {garrison} until tick {until}",
            LogField.Of("stronghold", horde.Stronghold), LogField.Of("garrison", weak), LogField.Of("until", until));
        PartyRules.OnHordeBeaten(sim);
    }

    // A party is beaten off when its fallen reached the raids' retreat line (RaidTactics.Finish).
    private static bool Repelled(RaidBalanceDef raids, PartyRecord party) =>
        party.InitialCount > 0 && (long)RaidParty.CountOf(party.FallenList) * Permille >= (long)party.InitialCount * (Permille - raids.RetreatAtPermille);

    // The weakened stronghold off the map does not grow beyond what it kept (the survivors coming home included).
    private static void KeepWeak(GameWorld world, HordeState horde)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.Id == horde.Stronghold && s.State is SettlementState.Strategic or SettlementState.Plundered && s.Garrison > horde.WeakGarrison)
            {
                settlements[i] = s with { Garrison = horde.WeakGarrison };
            }
        }
    }

    private static bool Joins(Simulation sim, HordeDef rules, int faction, SettlementRecord s) =>
        s.Faction == faction && s.State != SettlementState.Destroyed && s.State != SettlementState.Active
        && (!s.IsSubjugated || (RelationRules.Get(sim, FactionIds.Player, faction) < rules.SubjectRelationBelow && !SubjugationRules.IsHeld(sim, s)));

    private static int ShareOf(HordeDef rules, SettlementRecord s) => (int)((long)Math.Max(0, s.Garrison) * rules.GarrisonSharePermille / Permille);
}
