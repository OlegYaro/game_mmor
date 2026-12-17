using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The trail a raid leaves on the world map (concept rework step 3b, A2-01; <see cref="RaidTrailDef"/>, <see cref="RaidTrails"/>). A raid
/// lays two trails: the way there when it is decided (<see cref="LayApproach"/>, from <see cref="RaidParty"/>; the console's test raid lays
/// none) and the way back when its survivors walk home (<see cref="LayRetreat"/>, from <see cref="RaidTactics.Finish"/>). Either runs from the
/// raid's entry tile to its camp's center along the camp's war path (step 3b, WLD-11, <see cref="WarPathRules"/>), without one over the coarse
/// graph of the world travel (<see cref="TravelRoute"/>, the cells of <see cref="TravelBalanceDef.CellTiles"/>), or, when no route joins the two,
/// along the straight line a cell at a time; one mark per node, at
/// most <see cref="RaidTrailDef.MaxMarks"/> (a longer route thinned evenly, its ends kept), every <see cref="RaidTrailDef.HaltEveryMarks"/>-th a
/// halt.
/// </summary>
/// <remarks>
/// <para><b>The town stretch</b> (A2-12). When a raid turns to retreat its way back is begun with no mark (<see cref="BeginRetreat"/>); while its
/// fighters walk out, their tiles inside the territory (<see cref="RecordTown"/>) and the tiles where a carrier fell with his loot
/// (<see cref="RecordDrop"/>) are written into it, and it gets its marks beyond the town when the survivors walk home. A way back without marks is
/// never followed (<see cref="OfLastRaid"/>).</para>
/// <para><b>Strength.</b> <see cref="RaidTrailDef.BaseStrength"/> plus <see cref="RaidTrailDef.PerFighter"/> for every fighter that walked it
/// (the party on the way there, the survivors on the way back), at most <see cref="RaidTrailDef.MaxStrength"/>; the way back adds
/// <see cref="RaidTrailDef.RetreatBonus"/>, <see cref="RaidTrailDef.LootBonus"/> when the raiders carried loot off (its marks show packs) and
/// <see cref="RaidTrailDef.FledBonus"/> when the player broke the raid and some fled (its marks show blood). The clan's hand (step 3b, A2-15,
/// <see cref="SearchRules.PersonalityStrength"/>) adds the share of the camp's character to every mark of both ways, never below 0.</para>
/// <para><b>Cooling.</b> Counted when a mark is read, not every tick (<see cref="StrengthAt"/>): its strength times
/// <c>1000 − decay × whole days since the trail was laid</c>, in thousandths, never below 0; below <see cref="RaidTrailDef.ColdBelow"/> the trail
/// is cold (<see cref="IsCold"/>).</para>
/// <para><b>The last raid's trail</b> (<see cref="OfLastRaid"/>) is the newest trail of the last raid's camp whose party is over (gone, or walking
/// home): its way back, or its way there when none came back. A last raid with no trail kept (an older game, or more raids than trails since)
/// gets one laid from its record when somebody goes on its track (<see cref="LayFromRecord"/>), laid at the raid's end.</para>
/// </remarks>
public static class TrailRules
{
    private const int Permille = 1000;

    /// <summary>
    /// The strength of a trail walked by <paramref name="fighters"/> fighters before the bonuses: <see cref="RaidTrailDef.BaseStrength"/> plus
    /// <see cref="RaidTrailDef.PerFighter"/> each, at most <see cref="RaidTrailDef.MaxStrength"/>.
    /// </summary>
    public static int StrengthOf(RaidTrailDef rules, int fighters)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return (int)Math.Min(rules.MaxStrength, rules.BaseStrength + ((long)rules.PerFighter * Math.Max(0, fighters)));
    }

    /// <summary>
    /// The strength of the way back of <paramref name="survivors"/> survivors: <see cref="StrengthOf"/> plus <see cref="RaidTrailDef.RetreatBonus"/>,
    /// <see cref="RaidTrailDef.LootBonus"/> with loot and <see cref="RaidTrailDef.FledBonus"/> for a broken raid some of which fled.
    /// </summary>
    public static int RetreatStrengthOf(RaidTrailDef rules, int survivors, bool loot, bool brokenWithFugitives)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return StrengthOf(rules, survivors) + rules.RetreatBonus + (loot ? rules.LootBonus : 0) + (brokenWithFugitives ? rules.FledBonus : 0);
    }

    /// <summary>
    /// The strength of <paramref name="mark"/> of <paramref name="trail"/> at <paramref name="tick"/> (see the class remarks): its strength times
    /// <c>1000 − <see cref="RaidTrailDef.DecayPermillePerDay"/> × whole days since the trail was laid</c>, in thousandths, never below 0.
    /// </summary>
    public static int StrengthAt(RaidTrailDef rules, RaidTrail trail, TrailMark mark, long tick, long ticksPerDay)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(trail);
        long days = Math.Max(0, tick - trail.LaidTick) / Math.Max(1, ticksPerDay);
        long left = Math.Max(0, Permille - (days * rules.DecayPermillePerDay));
        return (int)(mark.Strength * left / Permille);
    }

    /// <summary>True when <paramref name="mark"/> of <paramref name="trail"/> is cold at <paramref name="tick"/>: weaker than <see cref="RaidTrailDef.ColdBelow"/>.</summary>
    public static bool IsCold(RaidTrailDef rules, RaidTrail trail, TrailMark mark, long tick, long ticksPerDay) =>
        StrengthAt(rules, trail, mark, tick, ticksPerDay) < rules.ColdBelow;

    /// <summary>The trail of the last raid on the player (see the class remarks), or null without a last raid or a trail of it.</summary>
    public static RaidTrail? OfLastRaid(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Factions.LastRaid is not { } last)
        {
            return null;
        }

        RaidTrail? best = null;
        foreach (RaidTrail trail in world.Factions.Trails.All)
        {
            if (trail.Source == last.Source && trail.Leg != TrailLeg.Released && trail.Marks.Count > 0 && IsOver(world, trail.Party)
                && (best is null || trail.Id > best.Id))
            {
                best = trail;
            }
        }

        return best;
    }

    /// <summary>
    /// The tiles of a trail from <paramref name="from"/> to <paramref name="to"/>: the route of the world travel between them (see the class
    /// remarks), or the straight line a cell at a time; both ends included.
    /// </summary>
    public static List<int> RouteOf(Simulation sim, GameWorld world, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        int cell = Math.Max(1, sim.Content.Travel.CellTiles);
        if (TravelRoute.TryPlan(world, from, to, cell, out int[] route, out _) && route.Length > 0)
        {
            return [.. route];
        }

        int size = world.Size;
        (int ax, int ay, int bx, int by) = (from % size, from / size, to % size, to / size);
        int length = Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay));
        int steps = Math.Max(1, (length + cell - 1) / cell);
        var tiles = new List<int>(steps + 1);
        for (int step = 0; step <= steps; step++)
        {
            int x = ax + (int)((long)(bx - ax) * step / steps);
            int y = ay + (int)((long)(by - ay) * step / steps);
            int tile = (y * size) + x;
            if (tiles.Count == 0 || tiles[^1] != tile)
            {
                tiles.Add(tile);
            }
        }

        return tiles;
    }

    /// <summary>At most <paramref name="most"/> of <paramref name="tiles"/>, evenly spread, the first and the last kept (all of them when they fit).</summary>
    public static List<int> Thin(IReadOnlyList<int> tiles, int most)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (tiles.Count <= most || most < 2)
        {
            return most < 2 && tiles.Count > 0 ? [tiles[^1]] : [.. tiles];
        }

        var kept = new List<int>(most);
        for (int i = 0; i < most; i++)
        {
            kept.Add(tiles[(int)((long)i * (tiles.Count - 1) / (most - 1))]);
        }

        return kept;
    }

    /// <summary>
    /// Lays the way there of <paramref name="party"/>, decided now from <paramref name="origin"/> (see the class remarks): along
    /// <paramref name="way"/>, the way of the camp's war path from the town's end (step 3b, WLD-11, <see cref="WarPathRules.Outward"/>), or without
    /// one the route planned from the camp to the entry tile, its marks turned to run from the entry; nothing without trail data, a camp or an entry
    /// tile.
    /// </summary>
    internal static void LayApproach(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord origin, IReadOnlyList<int>? way = null)
    {
        if (sim.Content.Raids.Trail is not { } rules || party.EntryTile < 0 || origin.Id <= 0)
        {
            return;
        }

        List<int> route;
        if (way is null)
        {
            route = RouteOf(sim, world, CampTile(world, origin), party.EntryTile);
            route.Reverse();
        }
        else
        {
            route = [.. way];
        }

        Lay(sim, world, rules, party, origin.Id, TrailLeg.Approach, route, StrengthOf(rules, RaidParty.CountOf(party.Composition)), TrailMarkKind.Path);
    }

    /// <summary>
    /// Lays the way back of <paramref name="party"/>, whose survivors (its composition now) walk home (see the class remarks): the way from the
    /// entry tile to its camp (<see cref="WayBack"/>), stronger, with packs when it carried loot off and blood when <paramref name="repelled"/>,
    /// into the town stretch begun when it turned to retreat (<see cref="BeginRetreat"/>) when there is one; nothing without trail data, survivors
    /// or a camp of the table.
    /// </summary>
    internal static void LayRetreat(Simulation sim, GameWorld world, PartyRecord party, bool repelled)
    {
        int survivors = RaidParty.CountOf(party.Composition);
        if (sim.Content.Raids.Trail is not { } rules || survivors <= 0 || party.EntryTile < 0 || !StrategicSettlements.TryGet(world, party.Source, out SettlementRecord camp))
        {
            EndTown(world, party.Id);
            return;
        }

        bool loot = party.StacksTaken > 0;

        // Step 3b, wave 3б.11 (A2-19): a raid that carries a resident off leaves rags on its way back, and the way is the stronger for it.
        int cloth = !repelled && sim.Content.Raids.Abduction is { } abduction && AbductionRules.Carries(world, party.Id) ? abduction.ClothBonus : -1;
        TrailMarkKind kind = repelled ? TrailMarkKind.Blood : cloth >= 0 ? TrailMarkKind.Cloth : loot ? TrailMarkKind.Pack : TrailMarkKind.Path;
        int strength = RetreatStrengthOf(rules, survivors, loot, repelled) + Math.Max(0, cloth);
        if (Lay(sim, world, rules, party, camp.Id, TrailLeg.Retreat, WayBack(sim, world, camp, party.EntryTile), strength, kind) is { } trail)
        {
            // Step 3b, wave 3б.14 (A2-07): some of the survivors may split off on the way home.
            TrackFork.Split(sim, world, rules, trail, camp, survivors, loot, repelled, Math.Max(0, cloth));
        }
    }

    /// <summary>
    /// The way back from <paramref name="entry"/> to <paramref name="camp"/>, from the town's end: along the camp's war path
    /// (<see cref="WarPathRules.OutwardOf"/>), else the route of the world travel (<see cref="RouteOf"/>).
    /// </summary>
    public static List<int> WayBack(Simulation sim, GameWorld world, SettlementRecord camp, int entry)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return WarPathRules.OutwardOf(sim, world, camp.Id, entry) ?? RouteOf(sim, world, entry, CampTile(world, camp));
    }

    /// <summary>
    /// Step 3b (A2-12): <paramref name="party"/>, a raid on the player's town, turns to retreat: its way back is begun with no mark, to gather the
    /// town stretch while its fighters walk out (<see cref="RecordTown"/>, <see cref="RecordDrop"/>); nothing without a town stretch in the data, for
    /// the player's own raids, for a camp not in the table or when one is begun already.
    /// </summary>
    internal static void BeginRetreat(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (sim.Content.Raids.Trail is not { TownMaxTiles: > 0 } rules || party.Kind == PartyKind.Player || party.Target != Building.PlayerSettlement
            || !StrategicSettlements.TryGet(world, party.Source, out _) || world.Factions.Trails.TownStretchOf(party.Id) is not null)
        {
            return;
        }

        world.Factions.Trails.Add(new RaidTrail(0, party.Source, party.Faction, party.Id, TrailLeg.Retreat, sim.Tick, [], 0), rules.MaxTrails);
    }

    /// <summary>
    /// Step 3b (A2-12): every <see cref="RaidTrailDef.TownStepTicks"/> ticks, the tiles of the retreating <paramref name="members"/> of
    /// <paramref name="party"/> (in entity order) that stand inside the territory are written into its town stretch, each only when it lies
    /// <see cref="RaidTrailDef.TownSpacingTiles"/> or more from every tile written before, while the stretch has room.
    /// </summary>
    internal static void RecordTown(Simulation sim, GameWorld world, PartyRecord party, IReadOnlyList<EntityId> members)
    {
        if (sim.Content.Raids.Trail is not { TownMaxTiles: > 0, TownStepTicks: > 0 } rules || sim.Tick % rules.TownStepTicks != 0
            || world.Factions.Trails.TownStretchOf(party.Id) is not { } trail || trail.TownTileList.Count >= rules.TownMaxTiles
            || Construction.GetTerritory(sim) is not { } territory)
        {
            return;
        }

        int size = world.Size;
        List<int>? town = null;
        foreach (EntityId member in members)
        {
            if (!sim.Positions.TryGet(member, out Position p) || !territory.Contains(p.TileX, p.TileY))
            {
                continue;
            }

            IReadOnlyList<int> written = town ?? trail.TownTileList;
            if (written.Any(t => Math.Max(Math.Abs((t % size) - p.TileX), Math.Abs((t / size) - p.TileY)) < rules.TownSpacingTiles))
            {
                continue;
            }

            town ??= [.. trail.TownTileList];
            town.Add((p.TileY * size) + p.TileX);
            if (town.Count >= rules.TownMaxTiles)
            {
                break;
            }
        }

        if (town is not null)
        {
            world.Factions.Trails.Set(trail with { TownTiles = town });
        }
    }

    /// <summary>
    /// Step 3b (A2-12): a carrier of retreating party <paramref name="party"/> fell with his loot on (<paramref name="x"/>, <paramref name="y"/>):
    /// the tile goes into the town stretch when it lies inside the territory, is not there yet and the stretch has room.
    /// </summary>
    internal static void RecordDrop(Simulation sim, GameWorld world, int party, int x, int y)
    {
        if (sim.Content.Raids.Trail is not { TownMaxTiles: > 0 } rules || world.Factions.Trails.TownStretchOf(party) is not { } trail
            || trail.TownTileList.Count >= rules.TownMaxTiles || Construction.GetTerritory(sim) is not { } territory || !territory.Contains(x, y))
        {
            return;
        }

        int tile = (y * world.Size) + x;
        if (!trail.TownTileList.Contains(tile))
        {
            world.Factions.Trails.Set(trail with { TownTiles = [.. trail.TownTileList, tile] });
        }
    }

    /// <summary>
    /// Step 3b (A2-12): <paramref name="party"/> ended with nobody walking home: its way back keeps the town stretch (where they ran and fell) with no
    /// mark to follow, and a way back with neither is dropped.
    /// </summary>
    internal static void EndTown(GameWorld world, int party)
    {
        if (world.Factions.Trails.TownStretchOf(party) is { } trail && trail.TownTileList.Count == 0)
        {
            world.Factions.Trails.Remove(trail.Id);
        }
    }

    /// <summary>
    /// Lays the way back of the last raid from its record alone (see the class remarks): from its entry tile to its camp, laid at its end, as
    /// strong as its fled survivors make it (no loot is known); null without trail data, a last raid or its camp.
    /// </summary>
    internal static RaidTrail? LayFromRecord(Simulation sim, GameWorld world)
    {
        if (sim.Content.Raids.Trail is not { } rules || world.Factions.LastRaid is not { } last || !StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp))
        {
            return null;
        }

        int strength = WithHand(sim, camp.Id, RetreatStrengthOf(rules, last.Fled, loot: false, last.BrokenWithFugitives));
        List<TrailMark> marks = MarksOf(rules, WayBack(sim, world, camp, last.EntryTile), strength,
            last.BrokenWithFugitives ? TrailMarkKind.Blood : TrailMarkKind.Path);
        return world.Factions.Trails.Add(new RaidTrail(0, camp.Id, last.Faction, 0, TrailLeg.Retreat, Math.Min(sim.Tick, last.EndTick), marks, 0), rules.MaxTrails);
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-21): lays the way home of a captive of <paramref name="faction"/> from camp <paramref name="source"/>, set free now: from
    /// <paramref name="from"/> (the town's center) to <paramref name="to"/> (its camp, or the place it leads the scout astray to) over the route of the
    /// world travel (<see cref="RouteOf"/>), every mark of <see cref="CaptivesBalanceDef.ReleasedStrength"/> (no clan's hand: one walker, no raid), the
    /// last at <paramref name="to"/>; null without trail data.
    /// </summary>
    internal static RaidTrail? LayReleased(Simulation sim, GameWorld world, int source, byte faction, int from, int to)
    {
        if (sim.Content.Raids.Trail is not { } rules)
        {
            return null;
        }

        List<TrailMark> marks = MarksOf(rules, RouteOf(sim, world, from, to), sim.Content.Captives.ReleasedStrength, TrailMarkKind.Path);
        RaidTrail trail = world.Factions.Trails.Add(new RaidTrail(0, source, faction, 0, TrailLeg.Released, sim.Tick, marks, 0), rules.MaxTrails);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "A captive set free lays trail {trail} towards tile {to}: {marks} marks",
            LogField.Of("trail", trail.Id), LogField.Of("to", to), LogField.Of("marks", marks.Count));
        return trail;
    }

    // The trail's marks on `route` (from the town's end): thinned to the most, every HaltEveryMarks-th a halt, the rest of `kind`.
    internal static List<TrailMark> MarksOf(RaidTrailDef rules, List<int> route, int strength, TrailMarkKind kind)
    {
        List<int> tiles = Thin(route, rules.MaxMarks);
        var marks = new List<TrailMark>(tiles.Count);
        for (int i = 0; i < tiles.Count; i++)
        {
            bool halt = i > 0 && i < tiles.Count - 1 && i % Math.Max(1, rules.HaltEveryMarks) == 0;
            marks.Add(new TrailMark(tiles[i], halt ? TrailMarkKind.Halt : kind, strength));
        }

        return marks;
    }

    // Lays a trail of `party` (see the class remarks) and returns it, or null with no mark.
    private static RaidTrail? Lay(Simulation sim, GameWorld world, RaidTrailDef rules, PartyRecord party, int source, TrailLeg leg, List<int> route, int strength,
        TrailMarkKind kind)
    {
        strength = WithHand(sim, source, strength);
        List<TrailMark> marks = MarksOf(rules, route, strength, kind);
        if (marks.Count == 0)
        {
            EndTown(world, party.Id);
            return null;
        }

        // Step 3b (A2-12): a way back begun in the town gets its marks; else a new trail.
        RaidTrail trail;
        if (leg == TrailLeg.Retreat && world.Factions.Trails.TownStretchOf(party.Id) is { } begun)
        {
            trail = begun with { Source = source, LaidTick = sim.Tick, Marks = marks };
            world.Factions.Trails.Set(trail);
        }
        else
        {
            trail = world.Factions.Trails.Add(new RaidTrail(0, source, party.Faction, party.Id, leg, sim.Tick, marks, 0), rules.MaxTrails);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Raid {id} lays its trail {trail} ({leg}): {marks} marks of strength {strength}",
            LogField.Of("id", party.Id), LogField.Of("trail", trail.Id), LogField.Of("leg", RaidTrailNames.Legs[(int)leg]), LogField.Of("marks", marks.Count),
            LogField.Of("strength", strength));
        return trail;
    }

    // Step 3b (A2-15): the clan's hand — the character of camp `source` adds to (or takes from) the strength, never below 0.
    internal static int WithHand(Simulation sim, int source, int strength) => Math.Max(0, strength + SearchRules.PersonalityStrength(sim, source));

    // True when party `id` is over: no longer in the table, or walking home.
    private static bool IsOver(GameWorld world, int id)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Id == id)
            {
                return party.State == PartyState.Returning;
            }
        }

        return true;
    }

    private static int CampTile(GameWorld world, SettlementRecord camp) => (camp.Y * world.Size) + camp.X;
}
