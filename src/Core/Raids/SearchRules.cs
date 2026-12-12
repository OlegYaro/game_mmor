using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Fog;
using Core.Logging;
using Core.Siege.Assault;
using Core.Sim;
using Core.WorldGen;

namespace Core.Raids;

/// <summary>
/// The circle of the search (concept rework step 3b, A2-03, WLD-05, A2-15; <see cref="SearchDef"/>, <see cref="Investigation"/>,
/// <see cref="Investigations"/>): «found» is no longer a flag. Every raid on the player opens an investigation of the places its camp may stand
/// at, and every clue crosses some of them out.
/// </summary>
/// <remarks>
/// <para><b>The places</b> (<see cref="CandidatesOf"/>): the generator's settlement sites of the raid's race (<see cref="WorldMap.SettlementSites"/>;
/// on a map of 2048 about twelve, three of them with a camp) and the camps of its faction standing off them, at most
/// <see cref="Investigations.MostCandidates"/>. A site with no camp is an abandoned one (<see cref="AbandonedSites"/>, WLD-05): an honest place to
/// cross out, no false mark of a camp.</para>
/// <para><b>The clues.</b> At the warning (<see cref="Open"/>, from <see cref="RaidParty"/>) the watchman names the side: a sector from the town's
/// center towards the raid's entry, of half <see cref="SearchDef.DirectionCosPermille"/>. When the raid ends (<see cref="OnRaidEnd"/>) the watchmen
/// read where the first marks of its trail lead (<see cref="SearchDef.TrailMarks"/>, <see cref="SearchDef.TrailCosPermille"/>); a scout who loses the
/// trail (<see cref="OnTrailLost"/>) says where (<see cref="SearchDef.LostSectorCosPermille"/>); the trophies of a broken raid show the clan's brand
/// (<see cref="OnTrophies"/>, A2-15): with its camp on the map only that camp is left, else the name is remembered. Every tick
/// (<see cref="Tick"/>, wired after the scouts) the places whose center the fog no longer hides — a scout, the hero, the town's growth — are crossed
/// out: nothing there (<see cref="ClueKind.SiteEmpty"/>) or another clan's camp (<see cref="ClueKind.SiteOther"/>).</para>
/// <para><b>No clue lies</b> (A2-08, false trails, is out): a sector is widened as far as the raid's own camp needs (<see cref="HoldingCos"/>), so
/// the camp is never crossed out. A sector clue after the first that crosses nothing out is not kept.</para>
/// <para><b>The levels</b> (<see cref="LevelOf"/>): 0 nothing; 1 the side; 2 the area (at most <see cref="SearchDef.AreaMax"/> places left, on a map
/// of 512 with its one site at once); 3 the camp is found (<see cref="Scouting.IsFound"/>, unchanged: its center explored); 4 the player has intel
/// of it. Once found the investigation closes (<see cref="OnFound"/>: the scout at the camp, the hunters' word, or any fog over its center): the clue
/// that seals it crosses out every other place, and the event <see cref="FactionEventKind.InvestigationClosed"/> gives its summary. A camp destroyed
/// before closes it too. At most <see cref="SearchDef.MaxOpen"/> are kept: a new raid drops the oldest.</para>
/// <para>Integers only: the sectors compare the scalar product of «center → place» and the clue's direction against the cosine in thousandths,
/// squared; no roll.</para>
/// </remarks>
public static partial class SearchRules
{
    /// <summary>Closing reason: the camp's center was explored (a scout at the camp, the hero, the fog).</summary>
    public const string ClosedFound = "found";

    /// <summary>Closing reason: the hunters brought word of the camp.</summary>
    public const string ClosedHunters = "hunters";

    /// <summary>Closing reason: the camp was known already when its raid was warned of.</summary>
    public const string ClosedKnown = "known";

    /// <summary>Closing reason: the camp is gone (destroyed) before it was found.</summary>
    public const string ClosedGone = "gone";

    /// <summary>Closing reason: a newer raid's investigation pushed it out while it was still open.</summary>
    public const string ClosedSuperseded = "superseded";

    private const int Permille = 1000;

    /// <summary>The key of the generator's settlement site <paramref name="index"/> (<see cref="WorldMap.SettlementSites"/>).</summary>
    public static int KeyOfSite(int index) => index;

    /// <summary>The key of camp <paramref name="settlement"/> standing off the generator's sites (a camp put into the table, later a raid's stand).</summary>
    public static int KeyOfSettlement(int settlement) => -settlement;

    /// <summary>The strict order of the keys: the sites by index first, then the camps off them by number.</summary>
    public static int CompareKeys(int a, int b) => (a >= 0, b >= 0) switch
    {
        (true, true) => a.CompareTo(b),
        (true, false) => -1,
        (false, true) => 1,
        _ => (-(long)a).CompareTo(-(long)b),
    };

    /// <summary>The tile of the place <paramref name="key"/>: its site's, or its camp's; false when it is neither.</summary>
    public static bool TryTileOf(GameWorld world, int key, out (int X, int Y) at)
    {
        ArgumentNullException.ThrowIfNull(world);
        IReadOnlyList<SettlementSite> sites = world.Map.SettlementSites;
        if (key >= 0 && key < sites.Count)
        {
            at = (sites[key].X, sites[key].Y);
            return true;
        }

        if (key < 0 && StrategicSettlements.TryGet(world, -key, out SettlementRecord camp))
        {
            at = (camp.X, camp.Y);
            return true;
        }

        at = (-1, -1);
        return false;
    }

    /// <summary>The bits of <paramref name="count"/> places (all 64 for 64 or more).</summary>
    public static ulong MaskOf(int count) => count >= Investigations.MostCandidates ? ulong.MaxValue : (1UL << Math.Max(0, count)) - 1;

    /// <summary>The settlement standing on (<paramref name="x"/>, <paramref name="y"/>), destroyed or not, or 0.</summary>
    public static int SettlementAt(GameWorld world, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (SettlementRecord s in StrategicSettlements.All(world))
        {
            if (s.X == x && s.Y == y)
            {
                return s.Id;
            }
        }

        return 0;
    }

    /// <summary>
    /// WLD-05: the generator's sites of the evil races with no settlement of the table on them, by index — abandoned camps, not camps. Read only
    /// (the map's marks, the places of the search).
    /// </summary>
    public static IReadOnlyList<int> AbandonedSites(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        IReadOnlyList<SettlementSite> sites = world.Map.SettlementSites;
        var abandoned = new List<int>();
        for (int i = 0; i < sites.Count; i++)
        {
            if (WorldNames.IsEvil(sites[i].Faction) && SettlementAt(world, sites[i].X, sites[i].Y) == 0)
            {
                abandoned.Add(i);
            }
        }

        return abandoned;
    }

    /// <summary>The key of the place where camp <paramref name="camp"/> stands: its site's when it stands on one, else its own.</summary>
    public static int KeyOf(GameWorld world, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(world);
        IReadOnlyList<SettlementSite> sites = world.Map.SettlementSites;
        for (int i = 0; i < sites.Count; i++)
        {
            if (sites[i].X == camp.X && sites[i].Y == camp.Y)
            {
                return KeyOfSite(i);
            }
        }

        return KeyOfSettlement(camp.Id);
    }

    /// <summary>
    /// The places a raid of <paramref name="faction"/> from <paramref name="source"/> may have come from, in their strict order (see the class
    /// remarks): the sites of its race and its camps off them that are not destroyed, the source's place always among them; beyond
    /// <see cref="Investigations.MostCandidates"/> the ones nearest the town's center are kept.
    /// </summary>
    public static List<int> CandidatesOf(Simulation sim, GameWorld world, byte faction, SettlementRecord source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        RaceDef race = FactionIds.RaceOf(sim.Content, faction);
        IReadOnlyList<SettlementSite> sites = world.Map.SettlementSites;
        var keys = new List<int>();
        for (int i = 0; i < sites.Count; i++)
        {
            if (WorldNames.Factions.Contains(sites[i].Faction) && string.Equals(WorldNames.ToName(sites[i].Faction), race.Id, StringComparison.Ordinal))
            {
                keys.Add(KeyOfSite(i));
            }
        }

        foreach (SettlementRecord s in StrategicSettlements.All(world))
        {
            // Step 3b, wave 3б.8 (A2-17, WLD-05): a left stand stays a place of the search — an abandoned stand.
            if (s.Faction == faction && (s.State != SettlementState.Destroyed || s.IsStand) && KeyOf(world, s) < 0)
            {
                keys.Add(KeyOfSettlement(s.Id));
            }
        }

        int own = KeyOf(world, source);
        if (!keys.Contains(own))
        {
            keys.Add(own);
        }

        if (keys.Count > Investigations.MostCandidates)
        {
            (int cx, int cy) = CenterOf(sim, world);
            keys = [.. keys.OrderBy(k => k == own ? -1L : DistanceSquared(world, k, cx, cy)).ThenBy(k => k, Comparer<int>.Create(CompareKeys))
                .Take(Investigations.MostCandidates)];
        }

        keys.Sort(CompareKeys);
        return keys;
    }

    /// <summary>
    /// True when the place at (<paramref name="px"/>, <paramref name="py"/>) from the town's center lies in the sector along
    /// (<paramref name="dx"/>, <paramref name="dy"/>) whose half is the cosine <paramref name="cosPermille"/> in thousandths: the cosine of their
    /// angle is at least it. The center itself, and a sector without a direction, hold everything.
    /// </summary>
    public static bool InSector(long px, long py, long dx, long dy, int cosPermille)
    {
        if ((px == 0 && py == 0) || (dx == 0 && dy == 0))
        {
            return true;
        }

        long dot = (px * dx) + (py * dy);
        Int128 lengths = (Int128)((px * px) + (py * py)) * ((dx * dx) + (dy * dy)) * ((long)cosPermille * cosPermille);
        Int128 scaled = (Int128)dot * dot * ((long)Permille * Permille);
        return cosPermille <= 0 ? dot >= 0 || scaled <= lengths : dot > 0 && scaled >= lengths;
    }

    /// <summary>
    /// The half of a sector along (<paramref name="dx"/>, <paramref name="dy"/>) that holds the place at (<paramref name="px"/>, <paramref name="py"/>):
    /// <paramref name="cosPermille"/> when it does, else the largest cosine in thousandths (down to −1000, the whole circle) that does.
    /// </summary>
    public static int HoldingCos(long px, long py, long dx, long dy, int cosPermille)
    {
        if (InSector(px, py, dx, dy, cosPermille))
        {
            return cosPermille;
        }

        int holds = -Permille;
        int fails = cosPermille;
        while (fails - holds > 1)
        {
            int middle = holds + ((fails - holds) / 2);
            if (InSector(px, py, dx, dy, middle))
            {
                holds = middle;
            }
            else
            {
                fails = middle;
            }
        }

        return holds;
    }

    /// <summary>
    /// True when <paramref name="clue"/> leaves the place <paramref name="key"/> standing (see <see cref="ClueKind"/>): a sector holds it, its
    /// distance from (<paramref name="cx"/>, <paramref name="cy"/>) lies in the band, its biome is the clue's, it is the branded camp's place (or
    /// the brand only names the clan). The crossings of the fog (<see cref="ClueKind.SiteEmpty"/>, <see cref="ClueKind.SiteOther"/>) name their
    /// places one by one, so here they hold everything. A place off the map holds nothing.
    /// </summary>
    public static bool Holds(GameWorld world, Clue clue, int key, int cx, int cy)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(clue);
        if (!TryTileOf(world, key, out (int X, int Y) at))
        {
            return false;
        }

        long px = at.X - cx;
        long py = at.Y - cy;
        switch (clue.Kind)
        {
            case ClueKind.Direction or ClueKind.TrailDirection or ClueKind.LostSector:
                return InSector(px, py, clue.A, clue.B, clue.C);
            case ClueKind.Bearing:
                // Wave 3б.15 (A2-39): the sector is taken from the tower or the chief, not from the town's center.
                return clue.Origin >= 0 && InSector(at.X - (clue.Origin % world.Size), at.Y - (clue.Origin / world.Size), clue.A, clue.B, clue.C);
            case ClueKind.Distance:
                long distance = RaidParty.ISqrt((px * px) + (py * py));
                return Math.Abs(distance - clue.A) * Permille <= (long)Math.Max(0, clue.A) * clue.B;
            case ClueKind.Biome:
                return (int)world.Map.Terrain.GetBiome(at.X, at.Y) == clue.A;
            case ClueKind.Brand:
                return clue.C == 0 || (key < 0 ? -key : SettlementAt(world, at.X, at.Y)) == clue.A;
            default:
                return true;
        }
    }

    /// <summary>
    /// The level of <paramref name="investigation"/> now (see the class remarks): 4 for its camp found with the player's intel of it, 3 for it
    /// found, 2 with at most <see cref="SearchDef.AreaMax"/> places left, 1 once a sector names the side, else 0.
    /// </summary>
    public static byte LevelOf(GameWorld world, Investigation investigation, SearchDef rules)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(rules);
        if (StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp) && Scouting.IsFound(world, camp))
        {
            return world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _) ? Investigation.Scouted : Investigation.Found;
        }

        if (investigation.AliveCount <= rules.AreaMax)
        {
            return Investigation.Area;
        }

        return investigation.Clues.Any(c => IsSector(c.Kind)) ? Investigation.Side : Investigation.Nothing;
    }

    /// <summary>True for the clues that name a side: the watchman's, the trail's, where the trail was lost, and (wave 3б.15) a bearing on smoke.</summary>
    public static bool IsSector(ClueKind kind) => kind is ClueKind.Direction or ClueKind.TrailDirection or ClueKind.LostSector or ClueKind.Bearing;

    /// <summary>
    /// A2-15: what the character of camp <paramref name="source"/> (<see cref="AssaultCommander.PersonalityOf"/>) adds to the strength of its raids'
    /// trails (<see cref="SearchDef.PersonalityStrength"/>); 0 without the search's data.
    /// </summary>
    public static int PersonalityStrength(Simulation sim, int source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Campaign.Scouting?.Search is { } rules && sim.Content.Assault.Personalities.Count > 0
            ? rules.StrengthOf(AssaultCommander.PersonalityOf(sim, source).Id)
            : 0;
    }

    /// <summary>
    /// The warning of <paramref name="party"/>, a raid on the player (see the class remarks): its investigation opens with the watchman's side,
    /// the oldest one beyond <see cref="SearchDef.MaxOpen"/> dropped, and what the fog shows already is crossed out at once. Nothing without the
    /// search's data, for the player's own parties or a camp not in the table.
    /// </summary>
    internal static void Open(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (sim.Content.Campaign.Scouting?.Search is not { } rules || party.Kind == PartyKind.Player || party.Target != Building.PlayerSettlement
            || !StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
        {
            return;
        }

        Investigations state = world.Investigations;
        MakeRoom(sim, world, rules);
        List<int> candidates = CandidatesOf(sim, world, party.Faction, source);
        Investigation opened = state.Add(new Investigation(0, source.Id, party.Faction, party.Id, sim.Tick, candidates, MaskOf(candidates.Count), [],
            Investigation.Nothing, FactionTable.Never));
        if (party.EntryTile >= 0)
        {
            (int cx, int cy) = CenterOf(sim, world);
            AddSector(sim, world, opened.Id, ClueKind.Direction, ClueFrom.Watchman, (party.EntryTile % world.Size) - cx, (party.EntryTile / world.Size) - cy,
                rules.DirectionCosPermille, keepEmpty: true);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Investigation {id} opens for raid {party}: {count} places",
            LogField.Of("id", opened.Id), LogField.Of("party", party.Id), LogField.Of("count", candidates.Count));
        Update(sim, world, opened.Id, sim.Tick);
    }

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17, P-314): stand <paramref name="stand"/> was plundered or burnt, and the map in it is brought home as a trophy. It joins
    /// the newest open investigation of the stand's camp — one is opened for the camp when none is, with the places a raid of the camp would have — and
    /// leaves at most <see cref="SearchDef.AreaMax"/> places: the camp's own and the nearest to it (then in the keys' order), so the investigation is at
    /// the level of the area. Nothing without the search's data, or when the camp is gone or found already.
    /// </summary>
    internal static void OnStandTaken(Simulation sim, GameWorld world, SettlementRecord stand)
    {
        if (sim.Content.Campaign.Scouting?.Search is not { } rules || !StrategicSettlements.TryGet(world, stand.Owner, out SettlementRecord camp)
            || camp.State == SettlementState.Destroyed || Scouting.IsFound(world, camp))
        {
            return;
        }

        if (world.Investigations.All.LastOrDefault(i => i.IsOpen && i.Source == camp.Id) is not { } investigation)
        {
            MakeRoom(sim, world, rules);
            List<int> places = CandidatesOf(sim, world, camp.Faction, camp);
            investigation = world.Investigations.Add(new Investigation(0, camp.Id, camp.Faction, 0, sim.Tick, places, MaskOf(places.Count), [],
                Investigation.Nothing, FactionTable.Never));
            sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Investigation {id} opens for camp {camp} with the map of stand {stand}: {count} places",
                LogField.Of("id", investigation.Id), LogField.Of("camp", camp.Id), LogField.Of("stand", stand.Id), LogField.Of("count", places.Count));
            Update(sim, world, investigation.Id, -1);
            world.Investigations.TryGet(investigation.Id, out investigation);
        }

        ulong own = SourceBit(world, investigation);
        var left = new List<(long Distance, int Key, int Index)>();
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            int key = investigation.Candidates[i];
            if (investigation.IsAlive(i) && (1UL << i) != own)
            {
                left.Add((TryTileOf(world, key, out (int X, int Y) at) ? (((long)at.X - camp.X) * (at.X - camp.X)) + (((long)at.Y - camp.Y) * (at.Y - camp.Y)) : long.MaxValue,
                    key, i));
            }
        }

        left.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : CompareKeys(a.Key, b.Key));
        int keep = Math.Max(0, rules.AreaMax - (own != 0 ? 1 : 0));
        ulong excluded = 0;
        for (int k = keep; k < left.Count; k++)
        {
            excluded |= 1UL << left[k].Index;
        }

        AddClue(sim, world, investigation.Id, new Clue(ClueKind.StandMap, ClueFrom.Trophy, sim.Tick, System.Numerics.BitOperations.PopCount(excluded), stand.Id, 0, excluded),
            keepEmpty: true);
    }

    /// <summary>
    /// <paramref name="party"/> ended (from <see cref="RaidTactics.Finish"/>): the watchmen read where the first marks of its trail lead — its way
    /// back, or its way there when nobody walked home (see the class remarks).
    /// </summary>
    internal static void OnRaidEnd(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (sim.Content.Campaign.Scouting?.Search is not { } rules || OpenOfParty(world, party.Id) is not { } investigation)
        {
            return;
        }

        RaidTrail? trail = world.Factions.Trails.All.LastOrDefault(t => t.Party == party.Id && t.Leg == TrailLeg.Retreat && t.Marks.Count > 0)
            ?? world.Factions.Trails.All.LastOrDefault(t => t.Party == party.Id && t.Leg == TrailLeg.Approach && t.Marks.Count > 0);
        if (trail is null)
        {
            return;
        }

        int tile = trail.Marks[Math.Min(rules.TrailMarks, trail.LastMark)].Tile;
        (int cx, int cy) = CenterOf(sim, world);
        AddSector(sim, world, investigation.Id, ClueKind.TrailDirection, ClueFrom.Watchman, (tile % world.Size) - cx, (tile / world.Size) - cy,
            rules.TrailCosPermille, keepEmpty: false);
    }

    /// <summary>
    /// A2-15: broken raid <paramref name="party"/> left <paramref name="trophies"/> trophies (from <see cref="RaidTactics.Finish"/>): their brand
    /// names the clan; with its camp on the map (<see cref="Scouting.IsKnownCamp"/>) only that camp is left, else the name is remembered.
    /// </summary>
    internal static void OnTrophies(Simulation sim, GameWorld world, PartyRecord party, int trophies)
    {
        if (trophies <= 0 || sim.Content.Campaign.Scouting?.Search is null || OpenOfParty(world, party.Id) is not { } investigation)
        {
            return;
        }

        bool known = Scouting.IsKnownCamp(sim, investigation.Source);
        ulong excluded = known ? investigation.Alive & ~SourceBit(world, investigation) : 0;
        AddClue(sim, world, investigation.Id, new Clue(ClueKind.Brand, ClueFrom.Trophy, sim.Tick, investigation.Source, 0, known ? 1 : 0, excluded), keepEmpty: true);
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-20): a captive of camp <paramref name="source"/> answered (<see cref="Interrogation"/>): its clan's brand (as on the
    /// trophies), the distance it named — <paramref name="distance"/> tiles within <paramref name="band"/> thousandths — and, when it told one,
    /// the biome of the camp (<paramref name="biome"/>, −1: none) join the newest open investigation of the camp. The words of a captive of a cunning
    /// clan (<paramref name="unverified"/>) are kept as «the captive's words» and cross nothing out (they may be a lie); the others are true and do.
    /// Nothing without the search's data or an open investigation of the camp.
    /// </summary>
    internal static void OnCaptiveAnswer(Simulation sim, GameWorld world, int source, int distance, int band, int biome, bool unverified)
    {
        if (sim.Content.Campaign.Scouting?.Search is null || world.Investigations.All.LastOrDefault(i => i.IsOpen && i.Source == source) is not { } investigation)
        {
            return;
        }

        bool known = Scouting.IsKnownCamp(sim, source);
        ulong excluded = known ? investigation.Alive & ~SourceBit(world, investigation) : 0;
        AddClue(sim, world, investigation.Id, new Clue(ClueKind.Brand, ClueFrom.Captive, sim.Tick, source, 0, known ? 1 : 0, excluded), keepEmpty: true);
        int mark = unverified ? 1 : 0;
        AddWords(sim, world, investigation.Id, new Clue(ClueKind.Distance, ClueFrom.Captive, sim.Tick, distance, band, mark, 0), unverified);
        if (biome >= 0)
        {
            AddWords(sim, world, investigation.Id, new Clue(ClueKind.Biome, ClueFrom.Captive, sim.Tick, biome, 0, mark, 0), unverified);
        }
    }

    /// <summary>True for a clue that is a captive's word not taken as checked (wave 3б.6: <see cref="Clue.C"/> 1 on a distance or a biome of a captive).</summary>
    public static bool IsUnverified(Clue clue)
    {
        ArgumentNullException.ThrowIfNull(clue);
        return clue.From == ClueFrom.Captive && clue.Kind is ClueKind.Distance or ClueKind.Biome && clue.C != 0;
    }

    /// <summary>
    /// A scout of <paramref name="trip"/> lost the trail (from <see cref="TrackReading"/>): the sector towards where he stands (the last mark he
    /// read) goes to the investigation of the trail's raid (or, for a trail laid from the record, the newest open one of its camp).
    /// </summary>
    internal static void OnTrailLost(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        if (sim.Content.Campaign.Scouting?.Search is not { } rules || trip.Tile < 0 || !world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail))
        {
            return;
        }

        Investigation? investigation = (trail.Party > 0 ? OpenOfParty(world, trail.Party) : null)
            ?? world.Investigations.All.LastOrDefault(i => i.IsOpen && i.Source == trail.Source);
        if (investigation is null)
        {
            return;
        }

        (int cx, int cy) = CenterOf(sim, world);
        AddSector(sim, world, investigation.Id, ClueKind.LostSector, ClueFrom.Scout, (trip.Tile % world.Size) - cx, (trip.Tile / world.Size) - cy,
            rules.LostSectorCosPermille, keepEmpty: false);
    }

    /// <summary>
    /// Camp <paramref name="settlement"/> was found (the scout at it, or the hunters' word): every open investigation of it is sealed by
    /// <paramref name="from"/> and closes.
    /// </summary>
    internal static void OnFound(Simulation sim, GameWorld world, int settlement, ClueFrom from)
    {
        if (sim.Content.Campaign.Scouting?.Search is null)
        {
            return;
        }

        foreach (Investigation investigation in world.Investigations.All.ToArray())
        {
            if (investigation.IsOpen && investigation.Source == settlement)
            {
                Seal(sim, world, investigation.Id, from, from == ClueFrom.Hunters ? ClosedHunters : ClosedFound);
            }
        }
    }

    /// <summary>
    /// The search's part of every tick (wired from <see cref="Scouting.Tick"/> after the scouts): every open investigation crosses out the places
    /// the fog no longer hides, closes when its camp is found or gone, and gets its level; a closed one may still rise to 4. Nothing while none
    /// was opened.
    /// </summary>
    internal static void Tick(Simulation sim, GameWorld world)
    {
        if (world.Investigations.IsDefault || sim.Content.Campaign.Scouting?.Search is not { } rules)
        {
            return;
        }

        foreach (Investigation investigation in world.Investigations.All.ToArray())
        {
            Update(sim, world, investigation.Id, -1);
        }

        // Step 3b, wave 3б.15 (A2-39): once a game hour the towers and the chief take bearings on the smoke of the camps still sought.
        if (rules.Smoke is { } smoke && sim.Tick % Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay) == 0 && world.Investigations.All.Any(i => i.IsOpen))
        {
            Bearings(sim, world, smoke, WatchPointsOf(sim));
        }
    }

    // See Tick; `openedNow` is the tick it opened when called from Open (a camp found already is «known»), else -1.
    private static void Update(Simulation sim, GameWorld world, int id, long openedNow)
    {
        SearchDef rules = sim.Content.Campaign.Scouting!.Search!;
        if (!world.Investigations.TryGet(id, out Investigation investigation))
        {
            return;
        }

        if (!investigation.IsOpen)
        {
            if (investigation.Level >= Investigation.Scouted)
            {
                return;
            }

            byte risen = Math.Max(investigation.Level, LevelOf(world, investigation, rules));
            if (risen != investigation.Level)
            {
                world.Investigations.Set(investigation with { Level = risen });
            }

            return;
        }

        if (!StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            Close(sim, world, investigation with { Level = LevelOf(world, investigation, rules) }, ClosedGone);
            return;
        }

        if (Scouting.IsFound(world, camp))
        {
            Seal(sim, world, id, ClueFrom.Scout, openedNow == sim.Tick ? ClosedKnown : ClosedFound);
            return;
        }

        CrossOutSeen(sim, world, investigation);
        if (world.Investigations.TryGet(id, out Investigation now) && LevelOf(world, now, rules) is var level && level != now.Level)
        {
            world.Investigations.Set(now with { Level = level });
        }
    }

    // The places whose center the fog shows now, but the camp's own: an empty site (none stands there, or only the ruins of a destroyed camp), or
    // another clan's camp (one clue for each, if any).
    private static void CrossOutSeen(Simulation sim, GameWorld world, Investigation investigation)
    {
        ulong source = SourceBit(world, investigation);
        ulong empty = 0;
        ulong other = 0;
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            ulong bit = 1UL << i;
            int key = investigation.Candidates[i];
            if ((investigation.Alive & bit) == 0 || bit == source || !TryTileOf(world, key, out (int X, int Y) at) || world.Fog.GetState(at.X, at.Y) == FogState.Unknown)
            {
                continue;
            }

            int standing = key < 0 ? -key : SettlementAt(world, at.X, at.Y);
            if (standing != 0 && StrategicSettlements.TryGet(world, standing, out SettlementRecord there) && there.State != SettlementState.Destroyed)
            {
                other |= bit;
            }
            else
            {
                empty |= bit;
            }
        }

        if (empty != 0)
        {
            AddClue(sim, world, investigation.Id, new Clue(ClueKind.SiteEmpty, ClueFrom.Scout, sim.Tick, System.Numerics.BitOperations.PopCount(empty), 0, 0, empty), keepEmpty: false);
        }

        if (other != 0)
        {
            AddClue(sim, world, investigation.Id, new Clue(ClueKind.SiteOther, ClueFrom.Scout, sim.Tick, System.Numerics.BitOperations.PopCount(other), 0, 0, other), keepEmpty: false);
        }
    }

    // The camp is found: the clue of `from` crosses out every other place left (none when none is), and the investigation closes.
    private static void Seal(Simulation sim, GameWorld world, int id, ClueFrom from, string reason)
    {
        if (!world.Investigations.TryGet(id, out Investigation investigation))
        {
            return;
        }

        ulong excluded = investigation.Alive & ~SourceBit(world, investigation);
        AddClue(sim, world, id, new Clue(ClueKind.Brand, from, sim.Tick, investigation.Source, 0, 1, excluded), keepEmpty: false);
        world.Investigations.TryGet(id, out investigation);
        Close(sim, world, investigation with { Level = LevelOf(world, investigation, sim.Content.Campaign.Scouting!.Search!) }, reason);
    }

    // The investigation closes now with its summary (the camp named once it is found).
    private static void Close(Simulation sim, GameWorld world, Investigation investigation, string reason)
    {
        Investigation closed = investigation with { ClosedTick = sim.Tick };
        world.Investigations.Set(closed);
        world.AddFactionEvent(sim.Tick, FactionEventKind.InvestigationClosed, closed.Faction, closed.Level >= Investigation.Found ? closed.Source : 0, reason, closed.Id,
            closed.Level, CompassDirection.North, closed.OpenedTick);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Investigation {id} closes ({reason}) at level {level} with {clues} clues and {left} places left",
            LogField.Of("id", closed.Id), LogField.Of("reason", reason), LogField.Of("level", closed.Level), LogField.Of("clues", closed.Clues.Count),
            LogField.Of("left", closed.AliveCount));
    }

    // A sector clue along (dx, dy) of half `cosPermille`, widened to hold the camp's own place (no clue lies).
    private static void AddSector(Simulation sim, GameWorld world, int id, ClueKind kind, ClueFrom from, long dx, long dy, int cosPermille, bool keepEmpty)
    {
        if (!world.Investigations.TryGet(id, out Investigation investigation) || (dx == 0 && dy == 0))
        {
            return;
        }

        (int cx, int cy) = CenterOf(sim, world);
        int cos = cosPermille;
        if (StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp))
        {
            cos = HoldingCos(camp.X - cx, camp.Y - cy, dx, dy, cosPermille);
        }

        var clue = new Clue(kind, from, sim.Tick, (int)dx, (int)dy, cos, 0);
        ulong excluded = 0;
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            if (investigation.IsAlive(i) && !Holds(world, clue, investigation.Candidates[i], cx, cy))
            {
                excluded |= 1UL << i;
            }
        }

        AddClue(sim, world, id, clue with { Excluded = excluded & ~SourceBit(world, investigation) }, keepEmpty);
    }

    // A captive's word joins the investigation, kept even when it crosses nothing out: a true one crosses out the places it does not hold (never
    // the camp's own), an unverified one none.
    private static void AddWords(Simulation sim, GameWorld world, int id, Clue clue, bool unverified)
    {
        if (!world.Investigations.TryGet(id, out Investigation investigation))
        {
            return;
        }

        (int cx, int cy) = CenterOf(sim, world);
        ulong excluded = 0;
        for (int i = 0; i < investigation.Candidates.Count && !unverified; i++)
        {
            if (investigation.IsAlive(i) && !Holds(world, clue, investigation.Candidates[i], cx, cy))
            {
                excluded |= 1UL << i;
            }
        }

        AddClue(sim, world, id, clue with { Excluded = excluded & ~SourceBit(world, investigation) }, keepEmpty: true);
    }

    // The clue joins the investigation (one that crosses nothing out only with `keepEmpty`): the places it crosses out are gone, the level is
    // counted, and the event tells it.
    private static void AddClue(Simulation sim, GameWorld world, int id, Clue clue, bool keepEmpty)
    {
        if (!world.Investigations.TryGet(id, out Investigation investigation) || (clue.Excluded == 0 && !keepEmpty))
        {
            return;
        }

        Investigation added = investigation with { Clues = [.. investigation.Clues, clue], Alive = investigation.Alive & ~clue.Excluded };
        added = added with { Level = LevelOf(world, added, sim.Content.Campaign.Scouting!.Search!) };
        world.Investigations.Set(added);
        CompassDirection direction = IsSector(clue.Kind) ? RaidParty.DirectionOf(clue.A, clue.B) : CompassDirection.North;
        world.AddFactionEvent(sim.Tick, FactionEventKind.ClueFound, added.Faction, 0, InvestigationNames.Kinds[(int)clue.Kind], added.Id, added.Level, direction, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Investigation {id}: clue {kind} from {from} crosses out {count} places, {left} left",
            LogField.Of("id", id), LogField.Of("kind", InvestigationNames.Kinds[(int)clue.Kind]), LogField.Of("from", InvestigationNames.Sources[(int)clue.From]),
            LogField.Of("count", System.Numerics.BitOperations.PopCount(clue.Excluded)), LogField.Of("left", added.AliveCount));
    }

    // Before an investigation opens, the oldest are dropped until fewer than SearchDef.MaxOpen are kept (an open one dropped is told as superseded).
    private static void MakeRoom(Simulation sim, GameWorld world, SearchDef rules)
    {
        Investigations state = world.Investigations;
        while (state.All.Count >= rules.MaxOpen && state.DropOldest() is { } dropped)
        {
            if (dropped.IsOpen)
            {
                world.AddFactionEvent(sim.Tick, FactionEventKind.InvestigationClosed, dropped.Faction, 0, ClosedSuperseded, dropped.Id, dropped.Level,
                    CompassDirection.North, dropped.OpenedTick);
            }
        }
    }

    // The newest open investigation of party `party`, or null.
    private static Investigation? OpenOfParty(GameWorld world, int party) => world.Investigations.All.LastOrDefault(i => i.IsOpen && i.Party == party);

    // The bit of the camp's own place among the candidates (0 when it is none of them).
    private static ulong SourceBit(GameWorld world, Investigation investigation)
    {
        if (!StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp))
        {
            return 0;
        }

        int at = -1;
        int own = KeyOf(world, camp);
        for (int i = 0; i < investigation.Candidates.Count && at < 0; i++)
        {
            at = investigation.Candidates[i] == own ? i : -1;
        }

        return at < 0 ? 0 : 1UL << at;
    }

    /// <summary>The town's center (the map's start without a town): the point every sector and distance of the search is measured from.</summary>
    internal static (int X, int Y) CenterOf(Simulation sim, GameWorld world) =>
        Construction.GetTerritory(sim) is { } territory ? (territory.CenterX, territory.CenterY) : (world.Map.Start.X, world.Map.Start.Y);

    private static long DistanceSquared(GameWorld world, int key, int cx, int cy) =>
        TryTileOf(world, key, out (int X, int Y) at) ? (((long)at.X - cx) * (at.X - cx)) + (((long)at.Y - cy) * (at.Y - cy)) : long.MaxValue;
}
