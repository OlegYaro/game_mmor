using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// A raid party on the strategic layer (FR-WAR-05, FR-WAR-16, <c>docs/research/raid-decision.md</c>, ADR 0014; slice C3):
/// its strength and fighters, the source settlement, the entry tile, the timeline (gathering, march, warning, arrival),
/// the warning itself and the materialization of its fighters on the map. On the map the <c>raid</c> system takes over
/// (<see cref="RaidTactics"/>); the survivors walk home on this layer and give their points back to the garrison.
/// </summary>
/// <remarks>
/// <para>Timeline of a party decided at tick <c>D</c>: it gathers until <c>D + gatherTicks</c>, then marches; it arrives at
/// <c>max(departure + distance × strategicTicksPerTile, D + gatherTicks + warningTicks)</c>, and never earlier than
/// <see cref="RaidBalanceDef.MinArrivalGapTicks"/> after the last raid ended. The warning comes exactly
/// <see cref="RaidBalanceDef.WarningTicks"/> before the arrival and raises the alarm. The march is not searched tile by
/// tile: its distance is the length of the camp's war path to the entry tile (step 3b, WLD-11, <see cref="WarPathRules"/>), or without one the
/// straight line from the source to the entry tile.</para>
/// <para>The entry tile lies where the camp's war path crosses into the land, <c>territory radius + entryMarginTiles</c> from the center; without a
/// path, on the line from the settlement center towards the source at that distance (clamped to the map). The nearest tile to that point (ring by
/// ring, row by row) that is passable and connected to a meeting tile next to the center in the AI factions' path search is taken. Its
/// direction from the center is the warning's direction. The fighters appear at the party's approach tile further out along the way (VIS-25,
/// <see cref="ExitTileOf"/>) and walk in.</para>
/// <para>Size (V1-C, wave 2): the source camp's raid points (<see cref="RaidDecision.RaidPoints"/>: its level, the difficulty,
/// the faction's adaptation, at most the garrison's share and the population cap). Composition: units of the race's army whose
/// minimum level the source has reached are picked by weight (rolls from the <c>factions</c> stream) among those whose power
/// still fits the points left, until none fits or <see cref="RaidBalanceDef.MaxFighters"/> are picked; then the habit is
/// rolled (one draw of the same stream). A raid takes its points out of the source's garrison. The warning announces the
/// composition and the habit (<see cref="RaidAnnouncement"/>); a raid of the habit «weak wall» picks the stretch of wall it
/// storms when it arrives (<see cref="Siege.ISiegeHooks.WeakestWall"/>) and keeps it.</para>
/// <para>Home: the survivors give their points back to the garrison, and the camp gathers might by the loads they carried
/// home and the residents they killed (<see cref="CampGrowth"/>).</para>
/// </remarks>
public static class RaidParty
{
    private const int Permille = 1000;

    // The engine kind of the ram (units.json engine), the one engine the plan buys for a gate.
    private const string RamEngine = "ram";

    /// <summary>Rings searched around the entry tile for tiles to put the arriving fighters on (one fighter per tile while they last).</summary>
    public const int SpawnRings = 8;

    /// <summary>
    /// Decides a party of <paramref name="faction"/> of <paramref name="kind"/> now and adds it to the table (gathering):
    /// <paramref name="points"/> above 0 replaces the formula's points (the console), <paramref name="source"/> above 0
    /// names the settlement it comes from (a retaliation), otherwise the nearest settlement of the faction on the
    /// strategic layer with a garrison of at least <see cref="RaidBalanceDef.MinSourceGarrison"/>. With <paramref name="ladder"/> (a raid the camps
    /// decide by themselves, <see cref="RaidDecision"/>; step 3b, wave 3б.7, A2-26) a raid of the formula's points takes its step of the ladder of
    /// threats (<see cref="RaidTiers"/>): the step caps its fighters, allows its engines and names its objective. False with the reason
    /// (nothing changes, nothing is rolled) without a settlement center, without a source, without a tile to enter from, or
    /// when no unit fits the points.
    /// </summary>
    public static bool TryLaunch(Simulation sim, GameWorld world, byte faction, PartyKind kind, int points, int source, out PartyRecord? party,
        out string? reason, bool ladder = false, bool lessonOnly = false)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        FactionTable table = world.Factions;
        if (!TryPlan(sim, world, table.NextPartyId, faction, kind, points, source, out party, out reason, ladder, lessonOnly))
        {
            return false;
        }

        table.NextPartyId++;
        table.PartiesList.Add(party!);
        return true;
    }

    /// <summary>
    /// The console's test raid (<see cref="DevTestRaidCommand"/>, 24.10.2026, P-68): a raid party of <paramref name="faction"/>
    /// with <paramref name="composition"/> enters the map <see cref="TestRaidDef.DistanceTiles"/> from the settlement
    /// center towards <paramref name="side"/> (null: towards the faction's nearest settlement that is not destroyed, the
    /// north without one) <see cref="TestRaidDef.WarningTicks"/> after the warning event and the alarm of this tick (25.10.2026,
    /// P-91: soldiers away from their posts reach them first, as before a real raid; 0: it enters at once), and storms like
    /// any raid that arrived. Its
    /// source is that nearest settlement (0 without one): the survivors walk home there, but its garrison pays nothing. False
    /// with the reason (nothing changes) without a settlement center or an entry tile.
    /// </summary>
    internal static bool TryLaunchTest(Simulation sim, GameWorld world, byte faction, IReadOnlyList<PartyUnitCount> composition, CompassDirection? side,
        out PartyRecord? party, out string? reason, RaidHabit habit = RaidHabit.None)
    {
        party = null;
        if (Construction.GetTerritory(sim) is not { } territory)
        {
            reason = "the player has no settlement center";
            return false;
        }

        int source = 0;
        (long dx, long dy) = (0, -1);
        if (StrategicSettlements.TryGetNearest(world, faction, territory.CenterX, territory.CenterY, out SettlementRecord origin,
            s => s.State != SettlementState.Destroyed && !s.IsStand))
        {
            source = origin.Id;
            (dx, dy) = (origin.X - territory.CenterX, origin.Y - territory.CenterY);
        }

        if (side is { } direction)
        {
            (int vx, int vy) = Siege.SiegeHooks.Vector(direction);
            (dx, dy) = (vx, vy);
        }

        long length = ISqrt((dx * dx) + (dy * dy));
        if (length == 0)
        {
            (dx, dy, length) = (0, -1, 1);
        }

        int entry = EntryToward(sim, world, territory, dx, dy, length, sim.Content.Raids.TestRaidRules.DistanceTiles);
        if (entry < 0)
        {
            reason = "no tile to enter the map from reaches the settlement";
            return false;
        }

        FactionTable table = world.Factions;
        int id = table.NextPartyId++;
        long now = sim.Tick;
        long arrive = now + Math.Max(0, sim.Content.Raids.TestRaidRules.WarningTicks);
        party = new PartyRecord(id, faction, PartyKind.Raid, source, Building.PlayerSettlement, PointsOf(sim.Content, composition), [.. composition],
            PartyState.Marching, now, now, arrive, now, entry, 0, FactionTable.Never, Habit: habit);
        if (arrive == now)
        {
            Warn(sim, world, party);
            party = Materialize(sim, world, party);
        }

        // 25.10.2026 (P-91): with a warning time the party marches like a real raid: the factions system of this very tick
        // (after the commands) warns and raises the alarm, and the fighters appear at the arrival tick.
        table.PartiesList.Add(party);
        if (arrive == now)
        {
            Battle.BattleRules.OpenDefense(sim, id); // warned and on the map at once: the theatre opens once the record is in the table
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// The event part of the strategic layer for the parties against the player (called by <see cref="FactionRules"/> every
    /// tick, after the hourly part): a planned retaliation is decided at its tick, a gathering party marches, the warning
    /// comes and raises the alarm, a marching party arrives on the map, and the survivors that walked home give their points
    /// back to their garrison.
    /// </summary>
    internal static void UpdateStrategic(Simulation sim, GameWorld world)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        for (int i = 0; i < parties.Count; i++)
        {
            PartyRecord party = parties[i];
            if (party.Target != Building.PlayerSettlement)
            {
                continue;
            }

            if (party.State == PartyState.Scheduled)
            {
                if (sim.Tick < party.DecisionTick)
                {
                    continue;
                }

                if (!TryPlan(sim, world, party.Id, party.Faction, PartyKind.Retaliation, 0, party.Source, out PartyRecord? decided, out string? why))
                {
                    sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The retaliation {id} of {faction} is called off: {reason}",
                        LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)), LogField.Of("reason", why ?? string.Empty));
                    parties.RemoveAt(i--);
                    continue;
                }

                parties[i] = party = decided!;
            }

            if (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick == party.WarnTick)
            {
                Warn(sim, world, party);
            }
            else if (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick == CampWatch.ForeseenTick(sim, world, party))
            {
                CampWatch.Foresee(sim, world, party); // step 3b, wave 3б.13 (A2-24): a found clan's raid is told earlier, without the alarm
            }

            if (party.State == PartyState.Gathering && sim.Tick >= party.DepartTick)
            {
                parties[i] = party = party with { State = PartyState.Marching };
                if (FirstRaidLesson.IsLesson(sim.Content, world, party))
                {
                    SetOutLesson(sim, world, party); // step 4, wave 4.3 (AX66 (в))
                }
            }

            if (party.State == PartyState.Marching && sim.Tick >= party.ArriveTick)
            {
                parties[i] = party = Materialize(sim, world, party);
                if (party.InitialCount == 0 && RaidTactics.Finish(sim, world, i))
                {
                    i--;
                }
            }
            else if (party.State == PartyState.Returning && sim.Tick >= party.ReturnTick)
            {
                Return(sim, world, party);
                parties.RemoveAt(i--);
            }
        }
    }

    /// <summary>
    /// The entry tile of a party from (<paramref name="sourceX"/>, <paramref name="sourceY"/>) (see the class remarks), or
    /// -1 without a settlement center or when no tile near the line reaches it.
    /// </summary>
    public static int FindEntryTile(Simulation sim, GameWorld world, int sourceX, int sourceY)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return -1;
        }

        long dx = sourceX - territory.CenterX;
        long dy = sourceY - territory.CenterY;
        long length = ISqrt((dx * dx) + (dy * dy));
        if (length == 0)
        {
            (dx, dy, length) = (0, -1, 1);
        }

        return EntryToward(sim, world, territory, dx, dy, length, territory.Radius + sim.Content.Raids.EntryMarginTiles);
    }

    /// <summary>
    /// The tile where the fighters of <paramref name="party"/> appear on the map and leave it: its approach tile (step 3b, VIS-25), else its entry
    /// tile.
    /// </summary>
    public static int ExitTileOf(PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return party.ApproachTile >= 0 ? party.ApproachTile : party.EntryTile;
    }

    // The entry tile `reach` tiles from the center in direction (dx, dy) / length (clamped to the map): see EntryAround.
    private static int EntryToward(Simulation sim, GameWorld world, Territory territory, long dx, long dy, long length, long reach)
    {
        int last = world.Size - 1;
        int px = (int)Math.Clamp(territory.CenterX + (dx * reach / length), 0, last);
        int py = (int)Math.Clamp(territory.CenterY + (dy * reach / length), 0, last);
        return EntryAround(sim, world, territory, px, py, reach);
    }

    // The entry tile near point (px, py): the nearest tile to it (ring by ring up to `reach`, row by row) that is passable and reaches a meeting
    // tile in the AI path search, or the first such tile on the straight line to the center; -1 for none.
    private static int EntryAround(Simulation sim, GameWorld world, Territory territory, int px, int py, long reach)
    {
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        if (meeting.Count == 0)
        {
            return -1;
        }

        Pathfinder ai = world.PathfinderFor(PathSide.Ai);
        PassabilityGrid grid = ai.Grid;
        for (int ring = 0; ring <= reach; ring++)
        {
            for (int y = py - ring; y <= py + ring; y++)
            {
                for (int x = px - ring; x <= px + ring; x++)
                {
                    if (AgentMovement.Distance(x, y, px, py) == ring && grid.IsPassable(x, y) && ReachesAny(ai, grid.Index(x, y), meeting))
                    {
                        return grid.Index(x, y);
                    }
                }
            }
        }

        // Nothing near the point (water, a mountain): the first tile on the straight line to the center that reaches it.
        int steps = AgentMovement.Distance(px, py, territory.CenterX, territory.CenterY);
        for (int step = 0; step <= steps; step++)
        {
            int x = px + (int)((long)(territory.CenterX - px) * step / Math.Max(1, steps));
            int y = py + (int)((long)(territory.CenterY - py) * step / Math.Max(1, steps));
            if (grid.IsPassable(x, y) && ReachesAny(ai, grid.Index(x, y), meeting))
            {
                return grid.Index(x, y);
            }
        }

        return -1;
    }

    /// <summary>
    /// Which of the eight directions the vector (<paramref name="dx"/>, <paramref name="dy"/>) points to (north is towards
    /// row 0): a straight direction within about 22.5° of an axis, a diagonal otherwise; north for the zero vector.
    /// </summary>
    public static CompassDirection DirectionOf(long dx, long dy)
    {
        long ax = Math.Abs(dx);
        long ay = Math.Abs(dy);
        if (ax == 0 && ay == 0)
        {
            return CompassDirection.North;
        }

        // tan 67.5° ≈ 2.414 ≈ 12 / 5: straight when one leg is more than 2.4 times the other.
        if (ax * 5 > ay * 12)
        {
            return dx > 0 ? CompassDirection.East : CompassDirection.West;
        }

        if (ay * 5 > ax * 12)
        {
            return dy > 0 ? CompassDirection.South : CompassDirection.North;
        }

        return dy < 0
            ? (dx > 0 ? CompassDirection.NorthEast : CompassDirection.NorthWest)
            : (dx > 0 ? CompassDirection.SouthEast : CompassDirection.SouthWest);
    }

    /// <summary>The direction from the settlement center to tile <paramref name="tile"/> (north without a center).</summary>
    public static CompassDirection DirectionFromCenter(Simulation sim, GameWorld world, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (Construction.GetTerritory(sim) is not { } territory || tile < 0)
        {
            return CompassDirection.North;
        }

        return DirectionOf((tile % world.Size) - territory.CenterX, (tile / world.Size) - territory.CenterY);
    }

    /// <summary>Ticks a party needs on the strategic layer between settlement <paramref name="settlement"/> and tile <paramref name="tile"/>: straight distance × <see cref="RaidBalanceDef.StrategicTicksPerTile"/>, slower in a slow season (<see cref="SeasonDef.TravelPermille"/>).</summary>
    public static long TravelTicks(Simulation sim, GameWorld world, int settlement, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord source) || tile < 0)
        {
            return 0;
        }

        long dx = source.X - (tile % world.Size);
        long dy = source.Y - (tile / world.Size);
        // Wave 3 (К15): a march in a slow season (winter) takes longer.
        return ISqrt((dx * dx) + (dy * dy)) * sim.Content.Raids.StrategicTicksPerTile * 1000 / Economy.Seasons.TravelPermille(sim);
    }

    /// <summary>Raid points of the fighters in <paramref name="composition"/> (unit power × count).</summary>
    public static int PointsOf(ContentCatalog content, IReadOnlyList<PartyUnitCount> composition)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(composition);
        long points = 0;
        foreach (PartyUnitCount entry in composition)
        {
            points += (long)content.Get<UnitDef>(entry.Unit).Power * entry.Count;
        }

        return (int)Math.Min(int.MaxValue, points);
    }

    /// <summary>Fighters in <paramref name="composition"/>.</summary>
    public static int CountOf(IReadOnlyList<PartyUnitCount> composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        return composition.Sum(c => c.Count);
    }

    /// <summary>
    /// The footprint tile of <paramref name="building"/> a walker of <paramref name="side"/> standing on (<paramref name="x"/>,
    /// <paramref name="y"/>) can walk up to (a neighbour in its component of the side's path search): the nearest by squared
    /// distance, ties to the lower index; -1 when the walker is off the grid or no tile can be approached. As
    /// <see cref="Jobs.JobSearch.ApproachTile"/>, but on the path search of the walker's side.
    /// </summary>
    public static int ApproachTile(ContentCatalog content, GameWorld world, PathSide side, Building building, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        Pathfinder pathfinder = world.PathfinderFor(side);
        PassabilityGrid grid = pathfinder.Grid;
        if (!grid.Contains(x, y))
        {
            return -1;
        }

        int component = pathfinder.Connectivity.GetComponent(grid.Index(x, y));
        if (component == ConnectivityMap.NoComponent)
        {
            return -1;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int ty = building.Y; ty < building.Y + height; ty++)
        {
            for (int tx = building.X; tx < building.X + width; tx++)
            {
                long dx = tx - x;
                long dy = ty - y;
                long distance = (dx * dx) + (dy * dy);
                if (distance < bestDistance && Jobs.JobSearch.CanApproach(pathfinder, component, tx, ty))
                {
                    best = (ty * world.Size) + tx;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    /// <summary>The integer square root (floor) of <paramref name="value"/> (0 for negative values).</summary>
    public static long ISqrt(long value)
    {
        if (value <= 0)
        {
            return 0;
        }

        // Newton's method on integers: falls monotonically to the floor of the root.
        long x = value;
        long y = (x / 2) + 1;
        while (y < x)
        {
            x = y;
            y = (x + (value / x)) / 2;
        }

        return x;
    }

    // Decides the party (see TryLaunch) with number `id`; nothing changes on failure. A raid of the formula's points on the ladder takes its step.
    private static bool TryPlan(Simulation sim, GameWorld world, int id, byte faction, PartyKind kind, int points, int source,
        out PartyRecord? party, out string? reason, bool ladder = false, bool lessonOnly = false)
    {
        party = null;
        ContentCatalog content = sim.Content;
        RaidBalanceDef raids = content.Raids;
        if (!FactionIds.IsAi(content, faction))
        {
            reason = "not an AI faction";
            return false;
        }

        if (Construction.GetTerritory(sim) is not { } territory)
        {
            reason = "the player has no settlement center";
            return false;
        }

        SettlementRecord origin;
        int sourceIndex = -1;
        if (source > 0)
        {
            if (!StrategicSettlements.TryGet(world, source, out origin))
            {
                reason = $"settlement {source} does not exist";
                return false;
            }

            // Step 3b, wave 3б.8: a stand has no level, crafts or character of its own; a party named after it (a retaliation for a burnt stand)
            // comes from its camp while the camp stands.
            if (origin.IsStand && StrategicSettlements.TryGet(world, origin.Owner, out SettlementRecord camp) && camp.State != SettlementState.Destroyed)
            {
                origin = camp;
            }
        }
        else if (!StrategicSettlements.TryGetNearest(world, faction, territory.CenterX, territory.CenterY, out origin,
            s => s.State == SettlementState.Strategic && !s.IsStand && s.Garrison >= RaidDecision.MinSourceGarrison(content, s)))
        {
            reason = "the faction has no settlement with a garrison to send";
            return false;
        }

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            sourceIndex = settlements[i].Id == origin.Id ? i : sourceIndex;
        }

        bool retaliation = kind == PartyKind.Retaliation;
        RaceDef race = FactionIds.RaceOf(content, faction);

        // Step 3b, wave 3б.7 (A2-26): a raid the camps decide climbs the ladder of threats with the town and its camp; a retaliation does not.
        int tier = ladder && kind == PartyKind.Raid && points <= 0 ? RaidTiers.TierFor(sim, origin.Level) : 0;

        // Step 4, wave 4.3 (A2-28): the first raid the camps decide is the lesson — its force and its step from the data.
        bool lesson = tier > 0 && source <= 0 && FirstRaidLesson.Plans(content, world);
        if (lessonOnly && !lesson)
        {
            reason = "not the first raid's lesson"; // AX66 (в): decided ahead only as the lesson; an ordinary raid waits for its anger
            return false;
        }

        RaidTierDef? step = RaidTiers.Of(content, tier); // the step the ladder gives: the ordinary raid is composed on it, the lesson or not
        if (lesson && RaidTiers.NumberOf(content, raids.FirstRaid.Tier) is > 0 and var lessonTier)
        {
            tier = lessonTier;
        }

        if (points <= 0)
        {
            int adapt = world.Factions.States.FirstOrDefault(s => s.Faction == faction) is { Faction: > 0 } state ? state.AdaptPermille : FactionState.NoAdaptation;
            points = RaidDecision.RaidPoints(content, race, origin, Construction.SettlementPopulation(sim), sim.Difficulty, adapt, retaliation);
        }

        // Step 3b (WLD-11): along the camp's war path, entering where it crosses into the land; else along the straight line, as before.
        int size = world.Size;
        long reach = territory.Radius + (long)raids.EntryMarginTiles;
        WarPath? path = WarPathRules.PathOf(sim, world, origin, territory, reach);

        // Step 3b, wave 3б.8 (A2-17): a raid the camps decide sets out from its camp's stand, pitched on the camp's war path by the first such raid;
        // the march, the trail and the search are the stand's, the points, the step, the units, the character and the garrison that pays the camp's.
        SettlementRecord from = origin;
        if (ladder && kind == PartyKind.Raid && source <= 0 && !origin.IsStand)
        {
            if (StrategicSettlements.TryGetStand(world, origin.Id, out SettlementRecord stand))
            {
                from = stand;
            }
            else if (StandRules.TryPitch(sim, world, origin, path, territory, out SettlementRecord pitched))
            {
                WarPathRules.OnRaid(sim, world, path!); // the clan walked its path to pitch the stand: the camp keeps it
                from = pitched;
            }

            path = from.Id == origin.Id ? path : WarPathRules.PathOf(sim, world, from, territory, reach);
        }

        int campTile = (from.Y * size) + from.X;
        List<int>? way = null;
        int entry = -1;
        if (path is not null && WarPathRules.TryCrossing(path.Nodes, size, territory, reach, out int crossing, out int inside))
        {
            entry = EntryAround(sim, world, territory, crossing % size, crossing / size, reach);
            way = entry < 0 ? null : WarPathRules.Outward(path.Nodes, inside, crossing, entry, campTile);
        }

        if (entry < 0)
        {
            path = null;
            entry = FindEntryTile(sim, world, from.X, from.Y);
        }

        if (entry < 0)
        {
            reason = "no tile to enter the map from reaches the settlement";
            return false;
        }

        // Step 4, wave 4.3: the ordinary raid is composed for the lesson too — the camp draws its dice and sets its strength aside as it always does
        // (the lesson changes neither the faction's random stream nor its garrison's growth); the lesson's own band goes out instead.
        List<PartyUnitCount> ordinary = Compose(sim, race, origin.Level, points, Siege.Assault.AssaultFronts.HasWholeGate(world, Building.PlayerSettlement), origin.Id,
            step?.MaxFighters ?? 0, step?.Engines ?? true);
        List<PartyUnitCount> composition = lesson && ordinary.Count > 0 ? FirstRaidLesson.Force(content) : ordinary;
        if (composition.Count == 0)
        {
            reason = $"no unit fits {points} points";
            return false;
        }

        // Iteration 2 (Б4, 03 §7.5): the camp's personality instead of a coin; its old habit names it in the warning.
        RaidHabit habit = RaidHabits.TryParse(Siege.Assault.AssaultCommander.PersonalityOf(sim, origin.Id).Habit, out RaidHabit named) ? named : RaidHabit.None;

        long decision = sim.Tick;
        long depart = decision + raids.GatherTicks;
        long travel = way is null ? TravelTicks(sim, world, from.Id, entry) : WarPathRules.MarchTicks(sim, way, size);
        long warning = Math.Max(raids.WarningTicks, CampaignRules.AwayWarnTicks(sim)); // wave 5b-2 (С19): longer while the campaign is out
        long arrive = Math.Max(depart + travel, depart + warning);
        long lastEnd = world.Factions.States.Count == 0 ? FactionTable.Never : world.Factions.States.Max(s => s.LastRaidEndTick);
        if (lastEnd != FactionTable.Never)
        {
            arrive = Math.Max(arrive, lastEnd + raids.MinArrivalGapTicks);
        }

        // Step 4, wave 4.3 (A2-28): the lesson is told a day ahead and comes at its hour; it waits at its camp and leaves in time to march there.
        if (lesson)
        {
            arrive = FirstRaidLesson.ArrivalAt(sim, Math.Max(arrive, decision + FirstRaidLesson.RumourTicks(sim)));
            depart = Math.Max(depart, arrive - Math.Max(travel, warning));
        }

        int spent = PointsOf(content, composition);
        if (!retaliation && sourceIndex >= 0)
        {
            int paid = lesson ? Math.Max(spent, PointsOf(content, ordinary)) : spent; // wave 4.3: the camp pays for the raid it would have sent
            settlements[sourceIndex] = origin with { Garrison = Math.Max(0, origin.Garrison - paid) };
        }

        // Step 3b (VIS-25): the fighters appear further out along the way they came (the straight line to the camp without a path).
        int approach = WarPathRules.ApproachOf(sim, world, way ?? [entry, campTile], entry);

        party = new PartyRecord(id, faction, kind, from.Id, Building.PlayerSettlement, spent, composition, PartyState.Gathering, decision, depart,
            arrive, arrive - warning, entry, 0, FactionTable.Never, habit, ApproachTile: approach, Tier: tier);
        if (path is not null)
        {
            WarPathRules.OnRaid(sim, world, path); // step 3b (WLD-11): the camp keeps its path, a little more worn
        }

        // Step 4, wave 4.3 (AX66 (в)): the lesson, decided a day ahead, waits at its stand; the stand's stay and the way there count from when it
        // sets out (SetOut), as for a raid that leaves soon after its decision.
        if (!lesson)
        {
            SetOut(sim, world, party, from, way);
        }

        CampWatch.OnRaidDecided(sim, world, party, origin.Id); // step 3b, wave 3б.13 (A2-24): a scout watching the place tells it at once
        reason = null;
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory,
            "{faction} decides a {kind} ({id}): {fighters} fighters, {points} points from settlement {source}, habit {habit}, step {tier}; arrives at tick {arrive} from the {direction}",
            LogField.Of("faction", FactionIds.NameOf(content, faction)), LogField.Of("kind", FactionNames.PartyKinds[(int)kind]), LogField.Of("id", id),
            LogField.Of("fighters", CountOf(composition)), LogField.Of("points", spent), LogField.Of("source", from.Id), LogField.Of("habit", RaidHabits.NameOf(habit)),
            LogField.Of("tier", RaidTiers.Of(content, tier)?.Id ?? "none"), LogField.Of("arrive", arrive), LogField.Of("direction", DirectionFromCenter(sim, world, entry).ToString()));
        return true;
    }

    // A raid sets out from `from`: the stand stays while its raids go out (step 3b, wave 3б.8), and the way there is laid on the world map (step 3b,
    // A2-01) along `way` (the war path's way from the town's end; null: the route from the camp).
    private static void SetOut(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord from, List<int>? way)
    {
        if (from.IsStand)
        {
            StandRules.OnRaid(sim, world, from.Id);
        }

        TrailRules.LayApproach(sim, world, party, from, way);
    }

    // Step 4, wave 4.3 (AX66 (в)): the first raid's lesson sets out — the way along its stand's war path to its entry, as its decision found it.
    private static void SetOutLesson(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (Construction.GetTerritory(sim) is not { } territory || !StrategicSettlements.TryGet(world, party.Source, out SettlementRecord from))
        {
            return;
        }

        int size = world.Size;
        long reach = territory.Radius + (long)sim.Content.Raids.EntryMarginTiles;
        List<int>? way = null;
        if (WarPathRules.PathOf(sim, world, from, territory, reach) is { } path && party.EntryTile >= 0
            && WarPathRules.TryCrossing(path.Nodes, size, territory, reach, out int crossing, out int inside))
        {
            way = WarPathRules.Outward(path.Nodes, inside, crossing, party.EntryTile, (from.Y * size) + from.X);
        }

        SetOut(sim, world, party, from, way);
    }

    /// <summary>
    /// The raid's units (iteration 2, Б6, wave 4a, Б16, 03_combat_design §8.2: by the plan, then by weight). First the plan buys the siege
    /// engines of the army that the source's level and technologies allow (<see cref="ArmyEntryDef.Technology"/>, <see cref="CampGrowth.Knows"/>
    /// for settlement <paramref name="source"/>; −1: by the level only), one of each kind, in army order, while its power fits: the ram
    /// (engine kind <c>ram</c>) when the target has a whole gate (<paramref name="wholeGate"/>), any other engine when a signal of its
    /// technology's weights holds in what the source's faction saw of the player's town (<see cref="CampGrowth.SignalHolds"/>: stone walls
    /// for the catapult, shooters on the wall for the mantlet). Then the infantry of the army allowed at the level, picked by weight among
    /// those that fit the points left (an engine never by weight). At most <paramref name="maxFighters"/> fighters (0: <see cref="RaidBalanceDef.MaxFighters"/>;
    /// the Great Horde passes its own cap, wave 4b). Without <paramref name="engines"/> (a step of the ladder of threats below the assault, step 3b,
    /// wave 3б.7, A2-26) the plan buys no engine, whatever the source knows.
    /// </summary>
    internal static List<PartyUnitCount> Compose(Simulation sim, RaceDef race, int level, int points, bool wholeGate, int source = -1, int maxFighters = 0,
        bool engines = true)
    {
        int most = maxFighters > 0 ? maxFighters : sim.Content.Raids.MaxFighters;
        ContentCatalog content = sim.Content;
        var allowed = new List<(DefId Unit, int Weight, int Power)>();
        var counts = new SortedDictionary<int, int>();
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        IntelRecord? intel = null;
        if (sim.World is { } world && StrategicSettlements.TryGet(world, source, out SettlementRecord origin))
        {
            world.Factions.Intel.TryGet(origin.Faction, Building.PlayerSettlement, out intel);
        }

        int left = points;
        int picked = 0;

        // Step 4, wave 4.4 (CUT-22, A3-01): the engines and the wolves wait for the player's era and readiness, known or not.
        int era = Construction.CurrentEra(sim).Order;
        int readiness = WarReadiness.Of(sim);
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.MinLevel > level + 1 || !content.TryGetId(entry.Unit, out DefId unit) || content.Get(unit) is not UnitDef { Power: > 0 } def
                || (entry.Technology is { } technology
                    && (!CampGrowth.Knows(sim, source, race, level, technology) || !WarReadiness.Allows(content, race, technology, era, readiness))))
            {
                continue;
            }

            if (def.Engine is not { } kind)
            {
                allowed.Add((unit, entry.Weight, def.Power));
            }
            else if (engines && def.Power <= left && !kinds.Contains(kind) && PlanWants(race, kind, entry.Technology, wholeGate, intel))
            {
                counts[unit.Value] = counts.GetValueOrDefault(unit.Value) + 1; // the plan's engine (03 §8.2)
                kinds.Add(kind);
                left -= def.Power;
                picked++;
            }
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Factions];
        while (picked < most)
        {
            int total = 0;
            foreach ((_, int weight, int power) in allowed)
            {
                total += power <= left ? weight : 0;
            }

            if (total == 0)
            {
                break;
            }

            int roll = rng.NextInt(total);
            foreach ((DefId unit, int weight, int power) in allowed)
            {
                if (power > left)
                {
                    continue;
                }

                if (roll < weight)
                {
                    counts[unit.Value] = counts.GetValueOrDefault(unit.Value) + 1;
                    left -= power;
                    picked++;
                    break;
                }

                roll -= weight;
            }
        }

        return [.. counts.Select(c => new PartyUnitCount(new DefId(c.Key), c.Value))];
    }

    // The plan wants an engine of this kind: the ram for a whole gate; another engine when a signal of its technology's weights holds in
    // what the faction saw of the town (wave 4a, Б16: the catapult for stone walls, the mantlet for archers on the wall).
    private static bool PlanWants(RaceDef race, string kind, string? technology, bool wholeGate, IntelRecord? intel)
    {
        if (string.Equals(kind, RamEngine, StringComparison.Ordinal))
        {
            return wholeGate;
        }

        foreach (TechOrderDef tech in race.TechOrderList)
        {
            if (string.Equals(tech.Id, technology, StringComparison.Ordinal) && (tech.Weights ?? []).Any(w => CampGrowth.SignalHolds(w.Signal, intel)))
            {
                return true;
            }
        }

        return false;
    }

    // The warning: an event with the direction, the arrival and the habit (its reason; the composition is the party's,
    // RaidAnnouncement), and the alarm goes on.
    private static void Warn(Simulation sim, GameWorld world, PartyRecord party)
    {
        CompassDirection direction = DirectionFromCenter(sim, world, party.EntryTile);
        FactionEventKind kind = party.Kind == PartyKind.Retaliation ? FactionEventKind.RetaliationWarning : FactionEventKind.RaidWarning;
        world.AddFactionEvent(sim.Tick, kind, party.Faction, party.Source, RaidHabits.NameOf(party.Habit), party.Id, CountOf(party.Composition), direction,
            party.ArriveTick, RaidTiers.IdOf(sim.Content, party.Tier)); // step 3b, wave 3б.7 (A2-26): the word names the step of the ladder
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind}: {faction} arrive from the {direction} at tick {tick}",
            LogField.Of("kind", kind.ToString()), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)),
            LogField.Of("direction", direction.ToString()), LogField.Of("tick", party.ArriveTick));
        Battle.BattleRules.OpenDefense(sim, party.Id); // iteration 2 (Б21): the theatre opens with the alarm, so the villagers work on (Q3 (б))
        AlarmRules.Raise(sim, AlarmReason.Raid);
        SearchRules.Open(sim, world, party); // step 3b (A2-03): the raid's investigation opens with the watchman's side
    }

    // The party arrives: its fighters appear around its approach tile (step 3b, VIS-25; else the entry tile), one per tile while the tiles last,
    // and walk in from there.
    private static PartyRecord Materialize(Simulation sim, GameWorld world, PartyRecord party)
    {
        int total = CountOf(party.Composition);
        List<int> tiles = SpawnTiles(world, ExitTileOf(party), total);
        int spawned = 0;
        foreach (PartyUnitCount entry in party.Composition)
        {
            for (int n = 0; n < entry.Count; n++)
            {
                EntityId fighter = CombatRules.Spawn(sim, entry.Unit, party.Faction, tiles[spawned % tiles.Count]);
                if (fighter == EntityId.None)
                {
                    continue;
                }

                world.PartyMembers.Add(fighter, new PartyMember(party.Id, PartyRole.Fighter));
                spawned++;
            }
        }

        int assault = party.Habit == RaidHabit.WeakWall ? world.SiegeHooks.WeakestWall(sim, party.Target, party.EntryTile) : -1;
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidArrived, party.Faction, party.Source, RaidHabits.NameOf(party.Habit), party.Id, spawned,
            DirectionFromCenter(sim, world, party.EntryTile), party.ArriveTick, RaidTiers.IdOf(sim.Content, party.Tier));
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "Raid {id} of {faction} arrives: {count} fighters at {x},{y}",
            LogField.Of("id", party.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, party.Faction)), LogField.Of("count", spawned),
            LogField.Of("x", party.EntryTile % world.Size), LogField.Of("y", party.EntryTile / world.Size));
        return party with { State = PartyState.Engaged, InitialCount = spawned, AssaultTile = assault };
    }

    // Passable tiles around the entry, ring by ring, row by row, connected to it in the AI factions' path search; at least the entry.
    private static List<int> SpawnTiles(GameWorld world, int entry, int count)
    {
        Pathfinder ai = world.PathfinderFor(PathSide.Ai);
        PassabilityGrid grid = ai.Grid;
        int ex = grid.XOf(entry);
        int ey = grid.YOf(entry);
        var tiles = new List<int>();
        for (int ring = 0; ring <= SpawnRings && tiles.Count < count; ring++)
        {
            for (int y = ey - ring; y <= ey + ring && tiles.Count < count; y++)
            {
                for (int x = ex - ring; x <= ex + ring && tiles.Count < count; x++)
                {
                    if (AgentMovement.Distance(x, y, ex, ey) == ring && grid.IsPassable(x, y) && ai.IsReachable(entry, grid.Index(x, y)))
                    {
                        tiles.Add(grid.Index(x, y));
                    }
                }
            }
        }

        if (tiles.Count == 0)
        {
            tiles.Add(entry);
        }

        return tiles;
    }

    // The survivors are home: their points go back to the garrison of the source (up to its level's most), and the camp
    // gathers might by what they carried home and whom they killed (wave 2, CampGrowth).
    private static void Return(Simulation sim, GameWorld world, PartyRecord party)
    {
        int points = PointsOf(sim.Content, party.Composition);
        WarPathRules.OnHome(sim, world, party.Source, CountOf(party.Composition)); // step 3b (WLD-11): the survivors wear their path
        LootRules.OnHome(sim, world, party); // step 3b, wave 3б.13 (A2-18): the loads lie at the source from now on

        // Step 3b, wave 3б.8 (A2-17): a stand's survivors stay at the stand up to its most; the rest walk on to its camp.
        (int home, int rest) = StandRules.TakeHome(sim, world, party.Source, points);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count && rest > 0; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.Id == home && s.State != SettlementState.Destroyed)
            {
                int most = StrategicSettlements.LevelOf(sim.Content, s).Garrison;
                settlements[i] = s with { Garrison = (int)Math.Min(Math.Max(most, s.Garrison), (long)s.Garrison + rest) };
            }
        }

        // Iteration 2 (Б21): a raid whose end a battle theatre booked has its might from the theatre's result already.
        if (!party.Booked)
        {
            CampGrowthDef growth = sim.Content.Raids.CampGrowth;
            long might = ((long)party.StacksTaken * growth.PerStolenStack) + ((long)party.ResidentsLost * growth.PerKilledResident);
            CampGrowth.Add(sim, world, party.Source, might, CampGrowthReason.Raid);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The survivors of raid {id} are home: {points} points back to settlement {source}",
            LogField.Of("id", party.Id), LogField.Of("points", points), LogField.Of("source", party.Source));
    }

    private static bool ReachesAny(Pathfinder pathfinder, int tile, IReadOnlyList<int> targets)
    {
        foreach (int target in targets)
        {
            if (pathfinder.IsReachable(tile, target))
            {
                return true;
            }
        }

        return false;
    }
}
