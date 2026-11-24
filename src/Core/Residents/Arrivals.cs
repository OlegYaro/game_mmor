using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;
using Core.WorldGen;

namespace Core.Residents;

/// <summary>
/// The odds of a newcomer on one morning (<see cref="Arrivals.ComputeOdds"/>), every term of the formula for the game
/// and the console. Points are percent; the chance is in permille.
/// </summary>
/// <param name="HasCenter">True when the settlement has a built center (campfire); without one nobody comes.</param>
/// <param name="Population">Residents now.</param>
/// <param name="FreePlaces">Free places in active houses minus homeless residents (never below 0).</param>
/// <param name="SlotPoints">Points for free places: <see cref="EconomyBalanceDef.ArrivalFreeSlotPoints"/> each, at most <see cref="EconomyBalanceDef.ArrivalMaxSlots"/> places.</param>
/// <param name="Food">Food units in the available storages (<see cref="FoodSupply.Stored"/>); the hero's backpack is the hero's own and does not count.</param>
/// <param name="FoodNeeded">Food units for <see cref="EconomyBalanceDef.ArrivalFoodDays"/> days for everyone including the newcomer.</param>
/// <param name="FoodPoints"><see cref="EconomyBalanceDef.ArrivalFoodPoints"/> when <paramref name="Food"/> reaches <paramref name="FoodNeeded"/>, else 0.</param>
/// <param name="NoRaidPoints"><see cref="EconomyBalanceDef.ArrivalNoRaidPoints"/> when there was no raid for <see cref="EconomyBalanceDef.ArrivalNoRaidDays"/> days.</param>
/// <param name="FamePoints">The chief's fame divided by <see cref="EconomyBalanceDef.ArrivalFamePointsDivisor"/>, plus the herald's talent (wave 5a).</param>
/// <param name="EraPoints">Points of the current era (<see cref="EconomyBalanceDef.ArrivalEraPoints"/>).</param>
/// <param name="ChancePermille">
/// The chance in permille: the points × 10, at most <see cref="EconomyBalanceDef.ArrivalChanceCapPermille"/>; 0 without a
/// built center, without free places, at <see cref="EconomyBalanceDef.MaxResidents"/>, or while <paramref name="Gate"/> is closed.
/// </param>
/// <param name="Harvest">Food units a day the staffed fields and bakeries give now (<see cref="FoodSupply.HarvestPerDay"/>, wave 3).</param>
/// <param name="NeedPerDay">Food units a day everyone including the newcomer eats (soldiers eat more, wave 3).</param>
/// <param name="Gate">Whether the food lets a newcomer come at all (wave 3, AL9; <see cref="ArrivalGate"/>).</param>
/// <param name="LuxuryPoints">Points of the luxury buildings that stand (<see cref="Luxury.ArrivalPoints"/>, wave 3).</param>
/// <param name="FeastPoints">Points of today's feasts, only in the main roll that holds them (wave 3).</param>
/// <param name="Feared">
/// True when the wanderers fear the settlement (wave 3, AO14): a raid ended within <see cref="EconomyBalanceDef.ArrivalFearDays"/>
/// days and not one soldier stands guard; the chance is then <see cref="EconomyBalanceDef.ArrivalFearPermille"/> of itself.
/// </param>
/// <param name="PlacePoints">Points of the places of power the player holds (wave 4, <see cref="Loot.LairSites.ArrivalPoints"/>).</param>
/// <param name="EdictPoints">Points of the decrees in force (wave 5b, <see cref="Heroes.EdictRules"/>).</param>
public sealed record ArrivalOdds(
    bool HasCenter,
    int Population,
    int FreePlaces,
    int SlotPoints,
    long Food,
    long FoodNeeded,
    int FoodPoints,
    int NoRaidPoints,
    int FamePoints,
    int EraPoints,
    int ChancePermille,
    long Harvest = 0,
    long NeedPerDay = 0,
    ArrivalGate Gate = ArrivalGate.Open,
    int LuxuryPoints = 0,
    int FeastPoints = 0,
    bool Feared = false,
    int PlacePoints = 0,
    int EdictPoints = 0)
{
    /// <summary>The sum of all points (percent) before the cap.</summary>
    public int Points => SlotPoints + FoodPoints + NoRaidPoints + FamePoints + EraPoints + LuxuryPoints + FeastPoints + PlacePoints + EdictPoints;
}

/// <summary>
/// Whether the food and warmth let a newcomer come (wave 3, AL9: the harvest, not the stock, decides once the settlement is
/// past the camp, so a village living on berries stops growing instead of starving). Append only.
/// </summary>
public enum ArrivalGate : byte
{
    /// <summary>Below <see cref="EconomyBalanceDef.ArrivalHarvestFromPopulation"/>: the stock only gives points, as before.</summary>
    Open = 0,

    /// <summary>The harvest of the staffed fields and bakeries feeds everyone with the newcomer.</summary>
    Harvest = 1,

    /// <summary>The harvest is short of everyone's need with the newcomer: nobody comes until more farmers or fields work.</summary>
    NoHarvest = 2,

    /// <summary>In a season without harvest the stock lasts everyone with the newcomer to the season's end.</summary>
    WinterStock = 3,

    /// <summary>In a season without harvest the stock does not last to the season's end: nobody comes.</summary>
    WinterShort = 4,

    /// <summary>The houses have no firewood (<see cref="Seasons.IsCold"/>): nobody comes to a cold village.</summary>
    Cold = 5,

    /// <summary>
    /// Wave 5a (К9, SIM-015): the settlement has as many residents as its era allows (<see cref="EraDef.PopulationCap"/>): nobody
    /// comes until the center of the next era stands.
    /// </summary>
    EraCap = 6,
}

/// <summary>
/// Newcomers (FR-NPC-01, gdd-issues E2 recalculated for P-08 and P-10): once a game day at
/// <see cref="EconomyBalanceDef.ArrivalHour"/> the settlement may attract one wanderer, and at a good chance a second one at
/// <see cref="EconomyBalanceDef.ArrivalExtraHour"/> (wave 1b, К9). The odds come from free house
/// places, food for everyone, days without raids, the hero's fame and the era; the roll uses the
/// <see cref="Determinism.RngStreamId.Events"/> stream. The newcomer appears at the site of good people nearest to the
/// center (or, when there is none it can walk from, where the map edge nearest to the center meets reachable land) and
/// walks to the center (<see cref="FindSpawnTile"/>).
/// </summary>
public static class Arrivals
{
    /// <summary>
    /// Points (percent) to permille: the chance is points / 100, expressed in thousandths. A unit conversion, not a
    /// balance number.
    /// </summary>
    private const int PermillePerPoint = 10;

    /// <summary>
    /// True when <see cref="Simulation.Tick"/> is the first tick of an arrival hour of its day: <see cref="EconomyBalanceDef.ArrivalHour"/>
    /// every day, and <see cref="EconomyBalanceDef.ArrivalExtraHour"/> (wave 1b, К9: up to two wanderers a day), where the roll
    /// happens only at a good chance (<see cref="IsExtraRollOpen"/>).
    /// </summary>
    public static bool IsArrivalTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        return sim.Tick == sim.Calendar.FirstTickOf(sim.Now.Day, economy.ArrivalHour) || IsExtraArrivalTick(sim);
    }

    /// <summary>True when <see cref="Simulation.Tick"/> is the first tick of <see cref="EconomyBalanceDef.ArrivalExtraHour"/> (never when it is -1).</summary>
    public static bool IsExtraArrivalTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int extra = sim.Content.Economy.ArrivalExtraHour;
        return extra >= 0 && sim.Tick == sim.Calendar.FirstTickOf(sim.Now.Day, extra);
    }

    /// <summary>
    /// True when the second roll of the day may happen at <paramref name="odds"/>: the chance is at least
    /// <see cref="EconomyBalanceDef.ArrivalExtraMinPermille"/>, the stored food lasts
    /// <see cref="EconomyBalanceDef.ArrivalExtraFoodDays"/> days for everyone including the newcomer (no second mouth for a
    /// settlement living from hand to mouth) and the settlement is still young (fewer residents than <see cref="EconomyBalanceDef.ArrivalExtraMaxResidents"/>).
    /// </summary>
    public static bool IsExtraRollOpen(Simulation sim, ArrivalOdds odds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(odds);
        EconomyBalanceDef economy = sim.Content.Economy;
        return odds.ChancePermille > 0 && odds.ChancePermille >= economy.ArrivalExtraMinPermille && odds.Population < economy.ArrivalExtraMaxResidents
            && odds.Food * economy.ArrivalFoodDays >= odds.FoodNeeded * economy.ArrivalExtraFoodDays;
    }

    /// <summary>
    /// The tick of the next arrival roll (wave 1a, ONB-003: the top bar says "next wanderer tomorrow at 06:00"): the first tick of
    /// <see cref="EconomyBalanceDef.ArrivalHour"/> or, while the odds now are good enough for it (<see cref="IsExtraRollOpen"/>),
    /// of <see cref="EconomyBalanceDef.ArrivalExtraHour"/> that is still ahead (today, else tomorrow). The roll happens at that
    /// tick with the odds of that moment (<see cref="ComputeOdds"/>).
    /// </summary>
    public static long NextArrivalTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        long next = NextOf(sim, economy.ArrivalHour);
        if (economy.ArrivalExtraHour >= 0 && (IsExtraRollOpen(sim, ComputeOdds(sim)) || Luxury.FeastDue(sim, sim.Calendar.At(NextOf(sim, economy.ArrivalExtraHour)).Day)))
        {
            next = Math.Min(next, NextOf(sim, economy.ArrivalExtraHour));
        }

        return next;
    }

    // The first tick of `hour` today when it is still ahead, else tomorrow's.
    private static long NextOf(Simulation sim, int hour)
    {
        long today = sim.Calendar.FirstTickOf(sim.Now.Day, hour);
        return sim.Tick < today ? today : sim.Calendar.FirstTickOf(sim.Now.Day + 1, hour);
    }

    /// <summary>The odds of a newcomer right now, with every term of the formula.</summary>
    public static ArrivalOdds ComputeOdds(Simulation sim) => ComputeOdds(sim, 0);

    /// <summary>
    /// The chance of a second roll that only a feast opened (wave 3, К13: a weak pull): the feasts' points × 10 ‰, never above the
    /// day's chance.
    /// </summary>
    public static int FeastChancePermille(int feastPoints) => Math.Max(0, feastPoints) * PermillePerPoint;

    /// <summary>
    /// The odds as <see cref="ComputeOdds(Simulation)"/>, with <paramref name="feastPoints"/> of the feasts the main roll holds
    /// today (<see cref="Luxury.HoldFeasts"/>).
    /// </summary>
    public static ArrivalOdds ComputeOdds(Simulation sim, int feastPoints)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        GameWorld? world = sim.World;
        EntityId center = Construction.FindCenter(sim);
        bool hasCenter = center != EntityId.None && world!.Buildings.Get(center).State != BuildingState.Constructing;
        int population = Construction.SettlementPopulation(sim);
        int freePlaces = world is null ? 0 : Math.Max(0, Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world));
        int slotPoints = economy.ArrivalFreeSlotPoints * Math.Min(freePlaces, economy.ArrivalMaxSlots);
        long food = FoodSupply.Stored(sim);
        int eaters = world is null ? 0 : FoodSupply.Eaters(world);
        long needPerDay = FoodSupply.NeedOf(sim, eaters + 1, FoodSupply.Soldiers(sim));
        long harvest = FoodSupply.HarvestPerDay(sim);
        // Wave 4b (Г4): the tavern's veterans take no place under the era's cap.
        ArrivalGate gate = Construction.EraPopulation(sim) >= Construction.PopulationLimit(sim) && population < economy.MaxResidents
            ? ArrivalGate.EraCap
            : GateOf(sim, population, food, needPerDay, harvest);
        long foodNeeded = gate is ArrivalGate.WinterStock or ArrivalGate.WinterShort
            ? needPerDay * Seasons.DaysLeft(sim)
            : (long)economy.FoodPerResidentPerDay * (population + 1) * economy.ArrivalFoodDays;
        int foodPoints = gate is ArrivalGate.Harvest or ArrivalGate.WinterStock || (gate == ArrivalGate.Open && food >= foodNeeded) ? economy.ArrivalFoodPoints : 0;
        int luxuryPoints = Luxury.ArrivalPoints(sim);

        // Wave 4 (Q9): a held place of power such as a sacred grove draws wanderers.
        int placePoints = Loot.LairSites.ArrivalPoints(sim);

        // M4 (slice C3): no raid on the map now and none for ArrivalNoRaidDays days.
        int noRaidPoints = Raids.RaidDecision.RaidFreeFor(sim, economy.ArrivalNoRaidDays) ? economy.ArrivalNoRaidPoints : 0;
        // Wave 5a: the chief's fame draws wanderers (word of the deeds), and the herald's talent calls them.
        // Wave 5b: a decree (the feast, the call of the wanderers) calls them too; shown as its own term.
        int edictPoints = Heroes.ChiefRules.EdictEffect(sim, TalentEffects.ArrivalPoints);
        int famePoints = (Heroes.ChiefRules.Fame(sim) / economy.ArrivalFamePointsDivisor) + Heroes.ChiefRules.Effect(sim, TalentEffects.ArrivalPoints) - edictPoints;
        int eraOrder = Construction.CurrentEra(sim).Order;
        int eraPoints = economy.ArrivalEraPoints[Math.Min(eraOrder, economy.ArrivalEraPoints.Count) - 1];
        int points = slotPoints + foodPoints + noRaidPoints + famePoints + eraPoints + luxuryPoints + feastPoints + placePoints + edictPoints;
        bool fed = gate is ArrivalGate.Open or ArrivalGate.Harvest or ArrivalGate.WinterStock;
        bool possible = hasCenter && freePlaces > 0 && population < economy.MaxResidents && fed;
        int chance = possible ? Math.Min(points * PermillePerPoint, economy.ArrivalChanceCapPermille) : 0;

        // Wave 3 (AO14): word of a raid that met no soldier keeps the wanderers away for a while.
        bool feared = economy.ArrivalFearDays > 0 && population >= economy.ArrivalHarvestFromPopulation && FoodSupply.Soldiers(sim) == 0
            && Raids.RaidDecision.RaidEndedWithin(sim, economy.ArrivalFearDays);
        if (feared)
        {
            chance = (int)((long)chance * economy.ArrivalFearPermille / 1000);
        }

        return new ArrivalOdds(hasCenter, population, freePlaces, slotPoints, food, foodNeeded, foodPoints, noRaidPoints, famePoints, eraPoints, chance,
            harvest, needPerDay, gate, luxuryPoints, feastPoints, feared, placePoints, edictPoints);
    }

    // Wave 3 (AL9): the cold closes the door; past the camp the harvest (or, without one, the stock to the season's end) decides.
    private static ArrivalGate GateOf(Simulation sim, int population, long food, long needPerDay, long harvest)
    {
        if (Seasons.IsCold(sim))
        {
            return ArrivalGate.Cold;
        }

        int from = sim.Content.Economy.ArrivalHarvestFromPopulation;
        if (from == 0 || population < from)
        {
            return ArrivalGate.Open;
        }

        if (!Seasons.FieldsGrow(sim))
        {
            return food >= needPerDay * Seasons.DaysLeft(sim) ? ArrivalGate.WinterStock : ArrivalGate.WinterShort;
        }

        return harvest >= needPerDay ? ArrivalGate.Harvest : ArrivalGate.NoHarvest;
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
