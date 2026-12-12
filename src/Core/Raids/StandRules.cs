using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The raids' forward stands (concept rework step 3b, wave 3б.8, A2-17, <see cref="StandDef"/>): a camp that decides a raid of its own and has no
/// stand pitches one on its war path, and its raids set out from there. A stand is a settlement of the table
/// (<see cref="SettlementKind.Stand"/>, its camp in <see cref="SettlementRecord.Owner"/>), so it is materialized, scouted, tracked and marched on like
/// a camp; what it is not is listed in ADR 0042 (wave 3б.8, the table of the consumers of the settlement list).
/// </summary>
/// <remarks>
/// <para><b>Pitching</b> (<see cref="TryPitch"/>, from <see cref="RaidParty"/> when a raid the camps decide is planned): walking the camp's war path
/// from the camp's end, the first node <see cref="StandDef.StandMinTiles"/>…<see cref="StandDef.StandMaxTiles"/> tiles (Euclidean) from the town's
/// center, outside the player's land, passable and joined to the town's end of the path in the raiders' path search, with room for the stand's
/// layout inside the map, and at least <see cref="StandDef.StandClearance"/> from every settlement that stands and every site of the world generator.
/// The stand takes the next settlement number, level 0, <see cref="StandDef.StandGarrison"/> points of garrison and no treasury; its war path is the
/// camp's from that node on. No such node (a camp nearer than the band, no path): no stand, the raid comes from the camp as before.</para>
/// <para><b>Raids</b> of the camp set out from its standing stand: the party's source is the stand (its march, its trail, its war path, the search
/// for it), the raid's points, step, units, character and clan are the camp's, and the camp's garrison pays for them. Every raid refreshes the
/// stand's <see cref="SettlementRecord.LeaveTick"/>. The survivors come home to the stand up to <see cref="StandDef.StandGarrisonMax"/>, the rest to the
/// camp (<see cref="TakeHome"/>); the might of the raid is the camp's.</para>
/// <para><b>Every game hour</b> (<see cref="Hour"/>, from <see cref="FactionRules"/> instead of a camp's growth) a stand off the map gains
/// <see cref="StandDef.StandGrowthPermillePerDay"/> of <see cref="StandDef.StandGarrison"/> a day up to <see cref="StandDef.StandGarrisonMax"/>; it has no
/// level, treasury or crafts. It is left — <see cref="SettlementState.Destroyed"/>, its guard scattered (not home: it came from nowhere) — once its camp is destroyed or
/// subjugated, or at its leave tick; a stand on the map is taken off it at once, unless it is fought over (the player's raid aims at it, or it took
/// damage within the dematerialization's quiet ticks) — then it is left once the fight is over. In winter no stand is pitched
/// (<see cref="StandDef.NoPitchInWinter"/>: the raid comes from its camp), but a stand pitched before stays (P-313). A left stand keeps its kind: an
/// abandoned stand, a place of the search (<see cref="SearchRules.CandidatesOf"/>).</para>
/// <para>Integers only; no random numbers (the place follows the path).</para>
/// </remarks>
public static class StandRules
{
    /// <summary>Why a stand was left: no raid set out from it for <see cref="StandDef.StandLeaveDays"/> days.</summary>
    public const string LeftIdle = "idle";

    /// <summary>Why a stand was left: its camp is destroyed or subjugated.</summary>
    public const string LeftCampGone = "camp_gone";

    // Half the side of a stand's layout (9×9): the stand keeps this far from the map's edge.
    private const int HalfLayout = 4;

    /// <summary>
    /// Pitches the stand of camp <paramref name="camp"/> on its war path <paramref name="campPath"/> (see the class remarks) and keeps its own war path;
    /// false (nothing changes) without the data, a path or a place.
    /// </summary>
    internal static bool TryPitch(Simulation sim, GameWorld world, SettlementRecord camp, WarPath? campPath, Territory territory, out SettlementRecord stand)
    {
        stand = default;
        if (sim.Content.Raids.Stands is not { } rules || campPath is null || campPath.Nodes.Count < 2 || camp.IsStand)
        {
            return false;
        }

        if (rules.NoPitchInWinter && Economy.Seasons.IsWinter(sim))
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Camp {camp} pitches no stand in winter", LogField.Of("camp", camp.Id));
            return false;
        }

        int node = PlaceOn(sim, world, campPath.Nodes, territory, rules);
        if (node < 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Camp {camp} finds no place for a stand on its war path", LogField.Of("camp", camp.Id));
            return false;
        }

        int size = world.Size;
        int tile = campPath.Nodes[node];
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Count == 0 ? FactionTable.FirstSettlementId : settlements[^1].Id + 1;
        long leave = sim.Tick + ((long)rules.StandLeaveDays * sim.Calendar.TicksPerDay);
        stand = new SettlementRecord(id, camp.Faction, tile % size, tile / size, 0, rules.StandGarrison, 0, SettlementState.Strategic, FactionTable.Never,
            AssaultMode.None, FactionTable.Never, Kind: SettlementKind.Stand, Owner: camp.Id, LeaveTick: leave);
        settlements.Add(stand);
        world.Factions.WarPaths.Set(new WarPath(id, [.. campPath.Nodes.Skip(node)], 0, sim.Tick));
        CompassDirection direction = RaidParty.DirectionOf(stand.X - territory.CenterX, stand.Y - territory.CenterY);
        world.AddFactionEvent(sim.Tick, FactionEventKind.StandPitched, camp.Faction, id, string.Empty, camp.Id, stand.Garrison, direction, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory,
            "Camp {camp} pitches stand {stand} at {x},{y}, {tiles} tiles from the town to the {direction}: garrison {garrison}",
            LogField.Of("camp", camp.Id), LogField.Of("stand", id), LogField.Of("x", stand.X), LogField.Of("y", stand.Y),
            LogField.Of("tiles", RaidParty.ISqrt(Squared(stand.X - territory.CenterX, stand.Y - territory.CenterY))), LogField.Of("direction", direction.ToString()),
            LogField.Of("garrison", stand.Garrison));
        return true;
    }

    /// <summary>
    /// The index in <paramref name="nodes"/> (a camp's war path, from the camp's end) where its stand is pitched (see the class remarks), or -1 for none.
    /// </summary>
    public static int PlaceOn(Simulation sim, GameWorld world, IReadOnlyList<int> nodes, Territory territory, StandDef rules)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(rules);
        if (nodes.Count < 2)
        {
            return -1;
        }

        int size = world.Size;
        Pathfinder ai = world.PathfinderFor(PathSide.Ai);
        long least = (long)rules.StandMinTiles * rules.StandMinTiles;
        long most = (long)rules.StandMaxTiles * rules.StandMaxTiles;
        int town = nodes[^1];
        for (int i = 0; i < nodes.Count - 1; i++)
        {
            int x = nodes[i] % size;
            int y = nodes[i] / size;
            long d = Squared(x - territory.CenterX, y - territory.CenterY);
            if (d < least || d > most || x < HalfLayout || y < HalfLayout || x >= size - HalfLayout || y >= size - HalfLayout || territory.Contains(x, y)
                || !ai.Grid.IsPassable(nodes[i]) || !ai.IsReachable(nodes[i], town) || !IsClear(world, x, y, rules.StandClearance))
            {
                continue;
            }

            return i;
        }

        return -1;
    }

    /// <summary>A raid sets out from stand <paramref name="stand"/>: it stays <see cref="StandDef.StandLeaveDays"/> more days.</summary>
    internal static void OnRaid(Simulation sim, GameWorld world, int stand)
    {
        if (sim.Content.Raids.Stands is not { } rules)
        {
            return;
        }

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == stand && s.IsStand);
        if (index >= 0)
        {
            settlements[index] = settlements[index] with { LeaveTick = sim.Tick + ((long)rules.StandLeaveDays * sim.Calendar.TicksPerDay) };
        }
    }

    /// <summary>
    /// The survivors of a raid of stand <paramref name="stand"/> with <paramref name="points"/> raid points are home: the stand takes them up to
    /// <see cref="StandDef.StandGarrisonMax"/>. Returns the settlement the rest goes to (the camp; <paramref name="stand"/> itself when it is no stand)
    /// and the points left for it.
    /// </summary>
    internal static (int Home, int Points) TakeHome(Simulation sim, GameWorld world, int stand, int points)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == stand);
        if (index < 0 || !settlements[index].IsStand)
        {
            return (stand, points);
        }

        SettlementRecord s = settlements[index];
        if (s.State != SettlementState.Destroyed && sim.Content.Raids.Stands is { } rules)
        {
            int room = Math.Max(0, rules.StandGarrisonMax - s.Garrison);
            int kept = Math.Min(room, Math.Max(0, points));
            settlements[index] = s with { Garrison = s.Garrison + kept };
            points -= kept;
        }

        return (s.Owner, points);
    }

    /// <summary>
    /// The hourly part of stand <paramref name="index"/> of the table (from <see cref="FactionRules"/>, <paramref name="hours"/> game hours since the
    /// start, see the class remarks): its guard grows, a plunder's rest ends, or it is left.
    /// </summary>
    internal static void Hour(Simulation sim, GameWorld world, int index, long hours)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        SettlementRecord s = settlements[index];
        StandDef? rules = sim.Content.Raids.Stands;
        string? why = !StrategicSettlements.TryGet(world, s.Owner, out SettlementRecord camp) || camp.State == SettlementState.Destroyed || camp.IsSubjugated
            ? LeftCampGone
            : rules is null || sim.Tick >= s.LeaveTick ? LeftIdle
            : null;
        if (why is not null)
        {
            // A stand on the map is taken down at once unless it is fought over (the player's raid aims at it, or its garrison or buildings took
            // damage lately): the hero at home is often within the dematerialization's reach of a stand, which then would never leave the map.
            if (s.State != SettlementState.Active)
            {
                Leave(sim, world, index, why);
                return;
            }

            if (!PlayerRaidRules.IsTargeted(world, s.Id) && SettlementMaterializer.IsQuiet(sim, world, s))
            {
                SettlementMaterializer.RemoveFromMap(sim, world, s);
                Leave(sim, world, index, why);
                return;
            }
        }

        int garrison = s.Garrison;
        if (rules is not null && s.State != SettlementState.Active && garrison < rules.StandGarrisonMax)
        {
            long credit = FactionRules.HourlyCredit((long)rules.StandGarrison * rules.StandGrowthPermillePerDay, hours);
            garrison = (int)Math.Min(rules.StandGarrisonMax, garrison + credit);
        }

        SettlementState state = s.State;
        long until = s.StateUntilTick;
        if (state == SettlementState.Plundered && until != FactionTable.Never && sim.Tick >= until)
        {
            (state, until) = (SettlementState.Strategic, FactionTable.Never);
        }

        settlements[index] = s with { Garrison = garrison, State = state, StateUntilTick = until };
    }

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17, P-314): stand <paramref name="index"/> of the table was plundered or burnt by the player (<paramref name="how"/>: the
    /// raid's end reason, <see cref="PlunderRules.Plundered"/> or <see cref="PlunderRules.Destroyed"/>; called by <see cref="PlunderRules"/> after the
    /// loot, the relation and the fame). It is left for good: off the map (its tents burn, what is left of its guard goes), destroyed with its kind and
    /// with no leave tick (<see cref="IsTaken"/>: the player took it, its clan did not leave it). Its clan's raids keep away
    /// <see cref="StandDef.StandPeaceDays"/> whole days (the faction's cooldown, never shortened; no retaliation is planned for a stand and
    /// <see cref="PlunderRules"/> writes it no relation mark), and the map in
    /// it joins the search for its camp (<see cref="SearchRules.OnStandTaken"/>).
    /// </summary>
    internal static void OnTaken(Simulation sim, GameWorld world, int index, string how)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        SettlementRecord s = settlements[index];
        int burnt = PlunderRules.Burn(sim, world, s.Id);
        SettlementMaterializer.RemoveFromMap(sim, world, s);
        settlements[index] = s with
        {
            State = SettlementState.Destroyed,
            Garrison = 0,
            Treasury = 0,
            StateUntilTick = FactionTable.Never,
            AssaultMode = AssaultMode.None,
            PlunderEndTick = FactionTable.Never,
            LeaveTick = FactionTable.Never,
        };

        int days = sim.Content.Raids.Stands?.StandPeaceDays ?? 0;
        long until = sim.Tick + ((long)days * sim.Calendar.TicksPerDay);
        List<FactionState> states = world.Factions.StatesList;
        for (int i = 0; i < states.Count && days > 0; i++)
        {
            if (states[i].Faction == s.Faction)
            {
                states[i] = states[i] with { CooldownUntilTick = Math.Max(states[i].CooldownUntilTick, until) };
            }
        }

        SearchRules.OnStandTaken(sim, world, s);
        world.AddFactionEvent(sim.Tick, FactionEventKind.StandTaken, s.Faction, s.Id, how, s.Owner, days, CompassDirection.North, until);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory,
            "Stand {stand} of camp {camp} is taken ({how}, {burnt} tents burnt): its clan keeps away {days} days, until tick {until}",
            LogField.Of("stand", s.Id), LogField.Of("camp", s.Owner), LogField.Of("how", how), LogField.Of("burnt", burnt), LogField.Of("days", days),
            LogField.Of("until", until));
    }

    /// <summary>True for a stand the player plundered or burnt (<see cref="OnTaken"/>): destroyed, with no leave tick.</summary>
    public static bool IsTaken(SettlementRecord settlement) =>
        settlement.IsStand && settlement.State == SettlementState.Destroyed && settlement.LeaveTick == FactionTable.Never;

    /// <summary>The stands the player plundered or burnt, in number order.</summary>
    public static IReadOnlyList<SettlementRecord> Taken(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. world.Factions.Settlements.Where(IsTaken)];
    }

    /// <summary>
    /// Step 3b, wave 3б.9: the stands of the evil races standing now whose place the player knows (<see cref="Scouting.IsKnownCamp"/>: seen, or of
    /// his intel), in number order — those a campaign may go for.
    /// </summary>
    public static IReadOnlyList<SettlementRecord> Found(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is not { } world ? []
            : [.. world.Factions.Settlements.Where(s => s.IsStand && s.State != SettlementState.Destroyed && FactionIds.IsEvil(sim.Content, s.Faction)
                && Scouting.IsKnownCamp(sim, s.Id))];
    }

    /// <summary>The stands of the table that were left (abandoned stands, the search's places), in number order.</summary>
    public static IReadOnlyList<SettlementRecord> Abandoned(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. world.Factions.Settlements.Where(s => s.IsStand && s.State == SettlementState.Destroyed)];
    }

    // The stand is left: destroyed (it keeps its kind), its guard scatters. It does not go home: the stand's guard came from nowhere (it is
    // pitched with one and grows by itself), so going home would feed the camp for free (wave 3б.8: the camp of seed 4004 on 512 grew too strong for
    // any campaign of LadderEnginesScenarioTests).
    private static void Leave(Simulation sim, GameWorld world, int index, string why)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        SettlementRecord s = settlements[index];
        settlements[index] = s with
        {
            State = SettlementState.Destroyed,
            Garrison = 0,
            StateUntilTick = FactionTable.Never,
            AssaultMode = AssaultMode.None,
            PlunderEndTick = FactionTable.Never,
        };

        world.AddFactionEvent(sim.Tick, FactionEventKind.StandLeft, s.Faction, s.Id, why, s.Owner, s.Garrison, CompassDirection.North, 0);
        AbductionRules.OnStandLeft(sim, world, s, why); // step 3b, wave 3б.11 (A2-19): who it held goes on to its camp
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Stand {stand} of camp {camp} is left ({why}): its {garrison} points scatter",
            LogField.Of("stand", s.Id), LogField.Of("camp", s.Owner), LogField.Of("why", why), LogField.Of("garrison", s.Garrison));
    }

    // At least `clearance` tiles from every settlement that stands and every site of the generator, and on no settlement's tile at all.
    private static bool IsClear(GameWorld world, int x, int y, int clearance)
    {
        long least = (long)clearance * clearance;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            long d = Squared(s.X - x, s.Y - y);
            if (d == 0 || (s.State != SettlementState.Destroyed && d < least))
            {
                return false;
            }
        }

        foreach (WorldGen.SettlementSite site in world.Map.SettlementSites)
        {
            if (Squared(site.X - x, site.Y - y) < least)
            {
                return false;
            }
        }

        return true;
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
