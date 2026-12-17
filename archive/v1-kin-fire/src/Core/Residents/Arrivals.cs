using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;
using Core.WorldGen;

namespace Core.Residents;

/// <summary>
/// The newcomers of one morning (<see cref="Arrivals.ComputeOdds"/>; step 2, wave 2.3a): three reasons — a free place, food and
/// quiet — and how many come when all three hold. The game and the console say it line by line.
/// </summary>
/// <param name="HasCenter">True when the settlement has a built center (campfire); without one nobody comes.</param>
/// <param name="Population">Residents now.</param>
/// <param name="Limit">Most residents the settlement may have now (<see cref="Construction.PopulationLimit"/>: the era's cap, at most the game's limit).</param>
/// <param name="FreePlaces">Free places in active houses minus homeless residents (never below 0).</param>
/// <param name="Room">
/// The place reason: newcomers the houses and the limit take, <paramref name="FreePlaces"/> but at most <paramref name="Limit"/> −
/// <paramref name="Population"/> (never below 0).
/// </param>
/// <param name="Food">Food units in the available storages (<see cref="FoodSupply.Stored"/>); the hero's backpack is the hero's own and does not count.</param>
/// <param name="Harvest">Food units a day the staffed fields and bakeries give now (<see cref="FoodSupply.HarvestPerDay"/>; the fields give 0 in a season without harvest).</param>
/// <param name="FoodHave">
/// The food reason's supply: <paramref name="Food"/> plus <see cref="EconomyBalanceDef.ArrivalFoodDays"/> days of <paramref name="Harvest"/>.
/// </param>
/// <param name="FoodNeeded">
/// Food units the residents eat in <see cref="EconomyBalanceDef.ArrivalFoodDays"/> days (soldiers eat more); 0 without residents or
/// when food is not asked.
/// </param>
/// <param name="Fed">The food reason: <paramref name="FoodHave"/> reaches <paramref name="FoodNeeded"/>.</param>
/// <param name="Feeds">
/// Newcomers <paramref name="FoodHave"/> feeds as long with the residents, at most the room and <see cref="Wanted"/>: so many come
/// (one at least while the residents are fed).
/// </param>
/// <param name="Quiet">The quiet reason: no raid on the map and none ended within <see cref="EconomyBalanceDef.ArrivalQuietDays"/> days.</param>
/// <param name="Group">Newcomers a morning brings by the settlement's size: <see cref="EconomyBalanceDef.ArrivalGroupSize"/> while it is young, else 1.</param>
/// <param name="EdictPeople">More newcomers a morning from the decrees that are on and the era's feast (<see cref="TalentEffects.ArrivalPeople"/>).</param>
/// <param name="TalentPeople">More newcomers a morning from the chief's talents (<see cref="TalentEffects.ArrivalPeople"/>).</param>
/// <param name="People">
/// Newcomers who come when the roll succeeds: the group with the decrees and talents, at most <paramref name="Room"/> and as many as
/// the food feeds (<paramref name="Feeds"/>, one at least); 0 without a center or when a reason fails.
/// </param>
/// <param name="ChancePermille">
/// The chance of the morning roll: <see cref="EconomyBalanceDef.ArrivalChancePermille"/> plus <paramref name="ProsperityChancePermille"/>
/// (at most 1000) while <paramref name="People"/> is above 0, else 0.
/// </param>
/// <param name="Prosperity">Step 3a, wave 3а.3 (A1-09): the town's prosperity now (<see cref="Economy.Prosperity"/>), the fourth, small reason.</param>
/// <param name="ProsperityChancePermille">
/// What the prosperity adds to the chance: <see cref="EconomyBalanceDef.ArrivalProsperityChancePermille"/> × prosperity / 1000 (rounded down;
/// counted whether or not anybody comes, so the game can say it).
/// </param>
public sealed record ArrivalOdds(
    bool HasCenter,
    int Population,
    int Limit,
    int FreePlaces,
    int Room,
    long Food,
    long Harvest,
    long FoodHave,
    long FoodNeeded,
    bool Fed,
    int Feeds,
    bool Quiet,
    int Group,
    int EdictPeople,
    int TalentPeople,
    int People,
    int ChancePermille,
    int Prosperity = 0,
    int ProsperityChancePermille = 0)
{
    /// <summary>Newcomers a successful morning would bring with enough places and food: the group plus the decrees and talents, at least 1.</summary>
    public int Wanted => Math.Max(1, Group + EdictPeople + TalentPeople);
}

/// <summary>
/// Newcomers (FR-NPC-01; step 2, wave 2.3a: three reasons instead of nine terms and five gates): once a game day at
/// <see cref="EconomyBalanceDef.ArrivalHour"/> the settlement may attract wanderers. They come only when all three reasons hold: a
/// free place in a house (below the era's limit), food (the stock plus the harvest of <see cref="EconomyBalanceDef.ArrivalFoodDays"/>
/// days feeds the residents as long) and quiet (no raid for <see cref="EconomyBalanceDef.ArrivalQuietDays"/> days). Then one roll
/// of <see cref="EconomyBalanceDef.ArrivalChancePermille"/> (step 3a, wave 3а.3: plus a little for the town's prosperity,
/// <see cref="EconomyBalanceDef.ArrivalProsperityChancePermille"/>) from the <see cref="Determinism.RngStreamId.Events"/> stream brings
/// <see cref="ArrivalOdds.People"/> of them. They appear at the site of good people nearest to the center (or, when there is none they
/// can walk from, where the map edge nearest to the center meets reachable land) and walk to the center (<see cref="FindSpawnTile"/>).
/// </summary>
public static class Arrivals
{
    /// <summary>True when <see cref="Simulation.Tick"/> is the first tick of <see cref="EconomyBalanceDef.ArrivalHour"/> of its day.</summary>
    public static bool IsArrivalTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Tick == sim.Calendar.FirstTickOf(sim.Now.Day, sim.Content.Economy.ArrivalHour);
    }

    /// <summary>
    /// The tick of the next arrival roll (wave 1a, ONB-003: the top bar says "next wanderers tomorrow at 06:00"): the first tick of
    /// <see cref="EconomyBalanceDef.ArrivalHour"/> still ahead, today's or else tomorrow's. The roll happens at that tick with the
    /// odds of that moment (<see cref="ComputeOdds"/>).
    /// </summary>
    public static long NextArrivalTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int hour = sim.Content.Economy.ArrivalHour;
        long today = sim.Calendar.FirstTickOf(sim.Now.Day, hour);
        return sim.Tick < today ? today : sim.Calendar.FirstTickOf(sim.Now.Day + 1, hour);
    }

    /// <summary>
    /// Step 4, wave 4.7 (UX-40): why newcomers come or do not, as an ordered list read from <see cref="ComputeOdds"/> — the center
    /// (<c>arrivals.center</c>), a free place in a house (<c>arrivals.room</c>), the era's limit (<c>arrivals.limit</c>), food
    /// (<c>arrivals.food</c>, the numbers are the supply and the need of the coming days, clamped to int) and quiet (<c>arrivals.quiet</c>,
    /// a ◆ that passes by itself). Read only.
    /// </summary>
    public static IReadOnlyList<DiagnosisItem> Diagnose(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArrivalOdds odds = ComputeOdds(sim);
        static int Clamp(long value) => (int)Math.Clamp(value, 0, int.MaxValue);
        bool places = odds.FreePlaces > 0;
        bool underLimit = odds.Population < odds.Limit;
        return
        [
            new DiagnosisItem("arrivals.center", odds.HasCenter ? DiagnosisState.Ok : DiagnosisState.Fail, odds.HasCenter ? null : "hall"),
            new DiagnosisItem("arrivals.room", places ? DiagnosisState.Ok : DiagnosisState.Fail, places ? null : "houses", odds.FreePlaces, odds.Wanted),
            new DiagnosisItem("arrivals.limit", underLimit ? DiagnosisState.Ok : DiagnosisState.Fail, underLimit ? null : "era", odds.Population, odds.Limit),
            new DiagnosisItem("arrivals.food", odds.Fed ? DiagnosisState.Ok : DiagnosisState.Fail, odds.Fed ? null : "food", Clamp(odds.FoodHave), Clamp(odds.FoodNeeded)),
            new DiagnosisItem("arrivals.quiet", odds.Quiet ? DiagnosisState.Ok : DiagnosisState.Warn),
        ];
    }

    /// <summary>The newcomers of a morning right now: the three reasons with their numbers, how many come and the chance.</summary>
    public static ArrivalOdds ComputeOdds(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        GameWorld? world = sim.World;
        EntityId center = Construction.FindCenter(sim);
        bool hasCenter = center != EntityId.None && world!.Buildings.Get(center).State != BuildingState.Constructing;
        // Step 3b, wave 3б.11 (A2-19): a resident a raid carried off is no mouth and takes no place under the limit while he is away.
        int population = Construction.SettlementPopulation(sim) - (world is null ? 0 : Raids.AbductionRules.Count(world));
        int limit = Construction.PopulationLimit(sim);

        // The place: a free place in a house, below the era's limit (the limit is a ceiling like the houses, not a hidden gate).
        int freePlaces = world is null ? 0 : Math.Max(0, Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world));
        int room = Math.Max(0, Math.Min(freePlaces, limit - population));

        // How many a morning brings: a young settlement draws whole families; the decrees and the chief's talents call more.
        int group = population < economy.ArrivalGroupBelowResidents ? economy.ArrivalGroupSize : 1;
        // Step 4 wave 4.1 (AX29 (а)): a decree with arrivalEveryDays calls its people only every few mornings.
        int edictAll = Heroes.ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPeople);
        int talentPeople = Heroes.ChiefRules.Effect(sim, TalentEffects.ArrivalPeople) - edictAll;
        int edictPeople = edictAll - Heroes.ChiefRules.RestingEdictArrivals(sim);
        int wanted = Math.Max(1, group + edictPeople + talentPeople);

        // The food: the stock plus the harvest of the coming days feeds the residents (soldiers eat more) for those days; then as
        // many newcomers come as it feeds too, but one at least (an empty camp eats nothing: its first wanderer comes to the fire).
        int days = economy.ArrivalFoodDays;
        long food = FoodSupply.Stored(sim);
        long harvest = FoodSupply.HarvestPerDay(sim);
        long foodHave = food + (harvest * days);
        int eaters = world is null ? 0 : FoodSupply.Eaters(world);
        int soldiers = FoodSupply.Soldiers(sim);
        long foodNeeded = FoodSupply.NeedOf(sim, eaters, soldiers) * days;
        bool fed = foodHave >= foodNeeded;
        int cap = Math.Min(room, wanted);
        int feeds = 0;
        while (feeds < cap && foodHave >= FoodSupply.NeedOf(sim, eaters + feeds + 1, soldiers) * days)
        {
            feeds++;
        }

        // The quiet: no raid on the map now and none for ArrivalQuietDays days (M4, slice C3; 0 days: none on the map now).
        bool quiet = Raids.RaidDecision.RaidFreeFor(sim, economy.ArrivalQuietDays);

        // Step 3a, wave 3а.3 (A1-09): the town's prosperity makes the morning a little likelier (a small fourth reason, never a gate).
        // Read only when the data asks for it: prosperity walks every house.
        int prosperity = economy.ArrivalProsperityChancePermille > 0 && world is not null ? Economy.Prosperity.Of(sim) : 0;
        int bonus = (int)((long)economy.ArrivalProsperityChancePermille * prosperity / Economy.Prosperity.Max);
        int people = hasCenter && fed && quiet && cap > 0 ? Math.Max(1, feeds) : 0;
        int chance = people > 0 ? Math.Min(1000, economy.ArrivalChancePermille + bonus) : 0;
        return new ArrivalOdds(hasCenter, population, limit, freePlaces, room, food, harvest, foodHave, foodNeeded, fed, feeds, quiet, group,
            edictPeople, talentPeople, people, chance, prosperity, bonus);
    }

    /// <summary>
    /// Passable tiles on the ring right around the settlement center's footprint, in tile index order: where residents
    /// gather. Empty without a center.
    /// </summary>
    public static IReadOnlyList<int> MeetingTiles(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None)
        {
            return [];
        }

        GameWorld world = sim.World!;
        Building building = world.Buildings.Get(center);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        var tiles = new List<int>();
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                if (ring && grid.IsPassable(x, y))
                {
                    tiles.Add(grid.Index(x, y));
                }
            }
        }

        return tiles;
    }

    /// <summary>
    /// The <see cref="MeetingTiles"/> a walker on tile index <paramref name="from"/> can get to, in tile index order: a ring tile shut in
    /// between the center and the buildings next to it is no post of the defenders and no objective of a raid. All the meeting tiles when it
    /// can get to none of them or <paramref name="from"/> is off the map or impassable (the caller's path search then decides, as before).
    /// </summary>
    public static IReadOnlyList<int> MeetingTilesReachableFrom(Simulation sim, int from)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<int> tiles = MeetingTiles(sim);
        Pathfinder pathfinder = sim.World!.Pathfinder;
        if (!pathfinder.Grid.IsPassable(from))
        {
            return tiles;
        }

        var reachable = new List<int>(tiles.Count);
        foreach (int tile in tiles)
        {
            if (pathfinder.IsReachable(from, tile))
            {
                reachable.Add(tile);
            }
        }

        return reachable.Count > 0 ? reachable : tiles;
    }

    /// <summary>
    /// Where a newcomer appears: a passable tile from which one of <paramref name="meeting"/> can be reached. At the site
    /// of good people nearest to the center (sites by squared distance, ties by their order in the map; within a site the
    /// tile nearest to its centre, ring by ring, row by row). Without such a site: the point of the map edge nearest to
    /// the center, or, when that is not reachable land (the map has an ocean border), the first reachable tile on the
    /// straight line from it to the center. -1 without meeting tiles.
    /// </summary>
    public static int FindSpawnTile(Simulation sim, IReadOnlyList<int> meeting)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(meeting);
        if (sim.World is not { } world || meeting.Count == 0)
        {
            return -1;
        }

        Pathfinder pathfinder = world.Pathfinder;
        PassabilityGrid grid = pathfinder.Grid;
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, center), center.Rotation);
        int cx = center.X + ((width - 1) / 2);
        int cy = center.Y + ((height - 1) / 2);
        int radius = sim.Content.WorldGen.Settlements.SiteSize / 2;
        foreach (SettlementSite site in GoodSitesByDistance(world.Map, cx, cy))
        {
            for (int ring = 0; ring <= radius; ring++)
            {
                for (int y = site.Y - ring; y <= site.Y + ring; y++)
                {
                    for (int x = site.X - ring; x <= site.X + ring; x++)
                    {
                        if (AgentMovement.Distance(x, y, site.X, site.Y) == ring && grid.IsPassable(x, y) && ReachesAny(pathfinder, grid.Index(x, y), meeting))
                        {
                            return grid.Index(x, y);
                        }
                    }
                }
            }
        }

        // No site to come from: the map edge nearest to the center (the foot of the perpendicular on the nearest side;
        // ties top, left, right, bottom), then straight towards the center until the first tile that reaches it: on a
        // map with an ocean border that is where the coast meets the line.
        int last = grid.Size - 1;
        (int ex, int ey) = (cx, 0);
        int nearest = cy;
        foreach ((int x, int y, int distance) in new[] { (0, cy, cx), (last, cy, last - cx), (cx, last, last - cy) })
        {
            if (distance < nearest)
            {
                (ex, ey, nearest) = (x, y, distance);
            }
        }

        int steps = AgentMovement.Distance(ex, ey, cx, cy);
        for (int step = 0; step <= steps; step++)
        {
            int x = ex + (int)((long)(cx - ex) * step / Math.Max(1, steps));
            int y = ey + (int)((long)(cy - ey) * step / Math.Max(1, steps));
            if (grid.IsPassable(x, y) && ReachesAny(pathfinder, grid.Index(x, y), meeting))
            {
                return grid.Index(x, y);
            }
        }

        return -1;
    }

    /// <summary>The tile of <paramref name="meeting"/> nearest to <paramref name="from"/> that can be reached from it (squared distance, ties by order); -1 when none.</summary>
    public static int NearestMeetingTile(GameWorld world, int from, IReadOnlyList<int> meeting)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(meeting);
        PassabilityGrid grid = world.Pathfinder.Grid;
        int best = -1;
        long bestDistance = long.MaxValue;
        if (!grid.ContainsIndex(from))
        {
            return best;
        }

        foreach (int tile in meeting)
        {
            long dx = grid.XOf(tile) - grid.XOf(from);
            long dy = grid.YOf(tile) - grid.YOf(from);
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance && world.Pathfinder.IsReachable(from, tile))
            {
                best = tile;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static List<SettlementSite> GoodSitesByDistance(WorldMap map, int cx, int cy)
    {
        var sites = new List<(SettlementSite Site, long Distance, int Order)>();
        for (int i = 0; i < map.SettlementSites.Count; i++)
        {
            SettlementSite site = map.SettlementSites[i];
            if (!WorldNames.IsEvil(site.Faction))
            {
                long dx = site.X - cx;
                long dy = site.Y - cy;
                sites.Add((site, (dx * dx) + (dy * dy), i));
            }
        }

        // Full key (distance, then map order), so the unstable sort cannot reorder equal entries.
        sites.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Order.CompareTo(b.Order));
        return sites.ConvertAll(s => s.Site);
    }

    private static bool ReachesAny(Pathfinder pathfinder, int tile, IReadOnlyList<int> meeting)
    {
        foreach (int target in meeting)
        {
            if (pathfinder.IsReachable(tile, target))
            {
                return true;
            }
        }

        return false;
    }
}
